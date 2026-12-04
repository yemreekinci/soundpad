using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;
using Soundpad.Dialogs;
using Soundpad.Models;
using Soundpad.Services;
using Forms = System.Windows.Forms;

namespace Soundpad;

public partial class MainWindow : Window
{
    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp3", ".wav", ".ogg", ".flac", ".m4a", ".aac", ".wma", ".aiff"
    };

    private readonly AudioEngine _audio = new();
    private readonly GlobalHotkeyManager _hotkeys = new();
    private readonly ObservableCollection<SoundItem> _sounds = new();
    private readonly ICollectionView _soundsView;
    private readonly DispatcherTimer _memoryTimer;
    private readonly DispatcherTimer _micMeterTimer;

    private AppConfig _config = new();
    private bool _isLoadingUi = true;
    private bool _isExiting;
    private bool _trayHintShown;
    private Forms.NotifyIcon? _trayIcon;
    private Icon? _generatedIcon;

    public MainWindow()
    {
        InitializeComponent();

        _soundsView = CollectionViewSource.GetDefaultView(_sounds);
        _soundsView.Filter = FilterSoundItem;
        SoundListBox.ItemsSource = _soundsView;

        _audio.SoundPlayingStateChanged += OnSoundPlayingStateChanged;
        _audio.StatusChanged += msg => Dispatcher.BeginInvoke(() => SetStatus(msg));

        _memoryTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _memoryTimer.Tick += (_, _) => UpdateMemoryReadout();

        _micMeterTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) };
        _micMeterTimer.Tick += (_, _) => UpdateMicMeter();

        Loaded += MainWindow_Loaded;
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        _config = ConfigService.Load();

        // Apply saved language (defaults to English "en")
        Loc.Instance.Language = string.IsNullOrWhiteSpace(_config.Language) ? "en" : _config.Language;

        foreach (var item in _config.Sounds)
        {
            _sounds.Add(item);
        }

        _hotkeys.Attach(this);
        SetupTrayIcon();

        _isLoadingUi = true;
        SelectLanguageCombo(Loc.Instance.Language);
        PopulateDevices();
        ApplyConfigToUi();
        RefreshCategories();
        _isLoadingUi = false;

        ApplyAudioConfiguration();
        SaveConfig();
        RebuildGlobalHotkeys();
        UpdateEmptyStateAndCount();
        UpdateMemoryReadout();
        _memoryTimer.Start();
        _micMeterTimer.Start();

        if (string.IsNullOrEmpty(_config.VirtualOutputDeviceId))
        {
            SetStatus(Loc.Instance["ReadyNoOutput"]);
        }
        else
        {
            SetStatus(Loc.Instance.Format("ReadyCount", _sounds.Count));
        }
    }

    private void SelectLanguageCombo(string langCode)
    {
        foreach (var obj in LanguageCombo.Items)
        {
            if (obj is ComboBoxItem item && string.Equals(item.Tag as string, langCode, StringComparison.OrdinalIgnoreCase))
            {
                LanguageCombo.SelectedItem = item;
                return;
            }
        }
        LanguageCombo.SelectedIndex = 0;
    }

    private void SetupTrayIcon()
    {
        _generatedIcon = LoadAppIcon();
        _trayIcon = new Forms.NotifyIcon
        {
            Icon = _generatedIcon,
            Text = "Soundpad",
            Visible = true
        };

        RebuildTrayMenu();
        _trayIcon.DoubleClick += (_, _) => RestoreFromTray();
    }

    private void RebuildTrayMenu()
    {
        if (_trayIcon == null) return;
        var oldMenu = _trayIcon.ContextMenuStrip;
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add(Loc.Instance["TrayShow"], null, (_, _) => RestoreFromTray());
        menu.Items.Add(Loc.Instance["TrayStopAll"], null, (_, _) => _audio.StopAll());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(Loc.Instance["TrayExit"], null, (_, _) => ExitApplication());
        _trayIcon.ContextMenuStrip = menu;
        oldMenu?.Dispose();
    }

    [DllImport("kernel32.dll")]
    private static extern bool SetProcessWorkingSetSize(IntPtr proc, IntPtr min, IntPtr max);

    private static Icon LoadAppIcon()
    {
        try
        {
            var info = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/app.ico"));
            if (info != null)
            {
                using var stream = info.Stream;
                return new Icon(stream);
            }
        }
        catch { }

        return (Icon)SystemIcons.Application.Clone();
    }

    private void RestoreFromTray()
    {
        Dispatcher.Invoke(() =>
        {
            Show();
            WindowState = WindowState.Normal;
            Activate();
        });
    }

    private void ExitApplication()
    {
        _isExiting = true;
        Dispatcher.Invoke(Close);
    }

    private void PopulateDevices()
    {
        var outputs = AudioEngine.GetOutputDevices();
        var inputs = AudioEngine.GetInputDevices();

        VirtualOutputCombo.ItemsSource = outputs;
        MonitorOutputCombo.ItemsSource = outputs;
        MicInputCombo.ItemsSource = inputs;

        // Smart auto-selection for VB-Cable (handles both English "CABLE Input" and Turkish "Hoparlör (VB-Audio Virtual Cable)")
        if (string.IsNullOrEmpty(_config.VirtualOutputDeviceId))
        {
            var vbCable = outputs.FirstOrDefault(d =>
                    d.Name.Contains("VB-Audio Virtual Cable", StringComparison.OrdinalIgnoreCase)
                    && !d.Name.Contains("16 Ch", StringComparison.OrdinalIgnoreCase))
                ?? outputs.FirstOrDefault(d =>
                    d.Name.Contains("CABLE Input", StringComparison.OrdinalIgnoreCase));

            if (vbCable != null)
            {
                _config.VirtualOutputDeviceId = vbCable.Id;
                _config.EnableMicPassthrough = true;
            }
        }

        // Smart auto-selection for Monitor (avoid picking VB-Cable as headphones)
        if (string.IsNullOrEmpty(_config.MonitorOutputDeviceId))
        {
            var defOut = outputs.FirstOrDefault(d => d.IsDefault && !d.Name.Contains("VB-Audio", StringComparison.OrdinalIgnoreCase))
                         ?? outputs.FirstOrDefault(d => !string.IsNullOrEmpty(d.Id) && !d.Name.Contains("VB-Audio", StringComparison.OrdinalIgnoreCase));
            if (defOut != null) _config.MonitorOutputDeviceId = defOut.Id;
        }

        // Smart auto-selection for Microphone (avoid CABLE Output feedback loop and Steam Streaming)
        bool currentMicInvalid = string.IsNullOrEmpty(_config.MicrophoneDeviceId)
            || inputs.Any(d => string.Equals(d.Id, _config.MicrophoneDeviceId, StringComparison.OrdinalIgnoreCase)
                && (d.Name.Contains("Steam Streaming", StringComparison.OrdinalIgnoreCase)
                    || d.Name.Contains("VB-Audio", StringComparison.OrdinalIgnoreCase)
                    || d.Name.Contains("CABLE Output", StringComparison.OrdinalIgnoreCase)));

        if (currentMicInvalid)
        {
            var preferredMic = inputs.FirstOrDefault(d =>
                    d.IsDefault
                    && !d.Name.Contains("VB-Audio", StringComparison.OrdinalIgnoreCase)
                    && !d.Name.Contains("CABLE Output", StringComparison.OrdinalIgnoreCase)
                    && !d.Name.Contains("Steam Streaming", StringComparison.OrdinalIgnoreCase))
                ?? inputs.FirstOrDefault(d =>
                    !string.IsNullOrEmpty(d.Id)
                    && d.Name.Contains("Sonar - Microphone", StringComparison.OrdinalIgnoreCase))
                ?? inputs.FirstOrDefault(d =>
                    !string.IsNullOrEmpty(d.Id)
                    && !d.Name.Contains("VB-Audio", StringComparison.OrdinalIgnoreCase)
                    && !d.Name.Contains("CABLE Output", StringComparison.OrdinalIgnoreCase)
                    && !d.Name.Contains("Steam Streaming", StringComparison.OrdinalIgnoreCase));

            if (preferredMic != null) _config.MicrophoneDeviceId = preferredMic.Id;
        }

        SelectDeviceById(VirtualOutputCombo, _config.VirtualOutputDeviceId);
        SelectDeviceById(MonitorOutputCombo, _config.MonitorOutputDeviceId);
        SelectDeviceById(MicInputCombo, _config.MicrophoneDeviceId);
    }

    private static void SelectDeviceById(System.Windows.Controls.ComboBox combo, string? deviceId)
    {
        if (combo.ItemsSource is IEnumerable<AudioDeviceInfo> devices)
        {
            var match = devices.FirstOrDefault(d => string.Equals(d.Id, deviceId ?? string.Empty, StringComparison.OrdinalIgnoreCase));
            combo.SelectedItem = match ?? devices.FirstOrDefault();
        }
    }

    private void ApplyConfigToUi()
    {
        MonitorCheck.IsChecked = _config.EnableMonitor;
        MicPassthroughCheck.IsChecked = _config.EnableMicPassthrough;
        OverlapCheck.IsChecked = _config.OverlapSounds;
        MinimizeToTrayCheck.IsChecked = _config.MinimizeToTray;

        DiscordVolumeSlider.Value = Math.Round(_config.DiscordVolume * 100);
        MonitorVolumeSlider.Value = Math.Round(_config.MonitorVolume * 100);
        MicVolumeSlider.Value = Math.Round(_config.MicVolume * 100);

        UpdateVolumeLabels();
        UpdateStopHotkeyButtonText();
    }

    private void UpdateVolumeLabels()
    {
        DiscordVolumeText.Text = $"{(int)DiscordVolumeSlider.Value}%";
        MonitorVolumeText.Text = $"{(int)MonitorVolumeSlider.Value}%";
        MicVolumeText.Text = $"{(int)MicVolumeSlider.Value}%";
    }

    private void ApplyAudioConfiguration()
    {
        _audio.DiscordVolume = (float)(DiscordVolumeSlider.Value / 100.0);
        _audio.MonitorVolume = (float)(MonitorVolumeSlider.Value / 100.0);
        _audio.MicVolume = (float)(MicVolumeSlider.Value / 100.0);
        _audio.OverlapSounds = OverlapCheck.IsChecked == true;

        var virtualId = (VirtualOutputCombo.SelectedItem as AudioDeviceInfo)?.Id;
        var monitorId = (MonitorOutputCombo.SelectedItem as AudioDeviceInfo)?.Id;
        var micId = (MicInputCombo.SelectedItem as AudioDeviceInfo)?.Id;

        _config.VirtualOutputDeviceId = virtualId;
        _config.MonitorOutputDeviceId = monitorId;
        _config.MicrophoneDeviceId = micId;
        _config.EnableMonitor = MonitorCheck.IsChecked == true;
        _config.EnableMicPassthrough = MicPassthroughCheck.IsChecked == true;
        _config.OverlapSounds = _audio.OverlapSounds;
        _config.MinimizeToTray = MinimizeToTrayCheck.IsChecked == true;
        _config.DiscordVolume = _audio.DiscordVolume;
        _config.MonitorVolume = _audio.MonitorVolume;
        _config.MicVolume = _audio.MicVolume;

        _audio.ConfigureDevices(
            virtualId,
            monitorId,
            micId,
            _config.EnableMonitor,
            _config.EnableMicPassthrough);
    }

    private void RebuildGlobalHotkeys()
    {
        _hotkeys.UnregisterAll();

        if (_config.StopAllVirtualKey != 0)
        {
            _hotkeys.Register(_config.StopAllModifiers, _config.StopAllVirtualKey, () => _audio.StopAll());
        }

        int failed = 0;
        foreach (var sound in _sounds)
        {
            if (sound.HotkeyVirtualKey != 0)
            {
                var captured = sound;
                if (!_hotkeys.Register(captured.HotkeyModifiers, captured.HotkeyVirtualKey, () => TriggerSound(captured)))
                {
                    failed++;
                }
            }
        }

        if (failed > 0)
        {
            SetStatus(Loc.Instance.Format("HotkeyConflictWarning", failed));
        }
    }

    private void TriggerSound(SoundItem item)
    {
        if (item.IsPlaying && !_audio.OverlapSounds)
        {
            _audio.StopSound(item.Id);
        }
        else
        {
            _audio.PlaySound(item);
        }
    }

    private void OnSoundPlayingStateChanged(string soundId, bool isPlaying)
    {
        Dispatcher.BeginInvoke(() =>
        {
            var sound = _sounds.FirstOrDefault(s => s.Id == soundId);
            if (sound != null)
            {
                sound.IsPlaying = isPlaying;
            }
        });
    }

    private void SaveConfig()
    {
        _config.Language = Loc.Instance.Language;
        _config.Sounds = _sounds.ToList();
        ConfigService.Save(_config);
    }

    private void RefreshCategories()
    {
        var allLabel = Loc.Instance["AllCategories"];
        var current = CategoryFilterCombo.SelectedItem as string ?? allLabel;
        var categories = new List<string> { allLabel };
        categories.AddRange(_sounds
            .Select(s => s.Category)
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(c => c, StringComparer.OrdinalIgnoreCase));

        CategoryFilterCombo.ItemsSource = categories;
        CategoryFilterCombo.SelectedItem = categories.Contains(current) ? current : allLabel;
    }

    private bool FilterSoundItem(object obj)
    {
        if (obj is not SoundItem item) return false;

        var allLabel = Loc.Instance["AllCategories"];
        var selectedCategory = CategoryFilterCombo.SelectedItem as string;
        if (!string.IsNullOrEmpty(selectedCategory)
            && !selectedCategory.Equals(allLabel, StringComparison.OrdinalIgnoreCase)
            && !item.Category.Equals(selectedCategory, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var query = SearchBox.Text?.Trim();
        if (!string.IsNullOrEmpty(query))
        {
            return item.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                || item.Category.Contains(query, StringComparison.OrdinalIgnoreCase)
                || item.HotkeyDisplay.Contains(query, StringComparison.OrdinalIgnoreCase);
        }

        return true;
    }

    private void UpdateEmptyStateAndCount()
    {
        int visibleCount = _soundsView.Cast<object>().Count();
        SoundCountText.Text = visibleCount == _sounds.Count
            ? Loc.Instance.Format("CountSingle", _sounds.Count)
            : Loc.Instance.Format("CountFiltered", visibleCount, _sounds.Count);

        EmptyStatePanel.Visibility = _sounds.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateStopHotkeyButtonText()
    {
        var keyText = SoundItem.FormatHotkey(_config.StopAllModifiers, _config.StopAllVirtualKey);
        StopHotkeyButton.Content = Loc.Instance.Format("StopHotkeyFormat", keyText);
    }

    private void UpdateMicMeter()
    {
        if (!IsVisible) return;
        float peak = _audio.IsMicActive ? _audio.MicPeakLevel : 0f;
        double visual = Math.Clamp(Math.Sqrt(peak) * 1.15, 0, 1);
        MicLevelBar.Width = Math.Round(visual * 86);
    }

    private void UpdateMemoryReadout()
    {
        try
        {
            using var proc = Process.GetCurrentProcess();
            double mb = proc.WorkingSet64 / (1024.0 * 1024.0);
            MemoryText.Text = $"RAM: {mb:0} MB";
        }
        catch { }
    }

    private void SetStatus(string text) => StatusText.Text = text;

    private static void TrimWorkingSet()
    {
        try
        {
            GC.Collect(2, GCCollectionMode.Optimized, false);
            using var proc = Process.GetCurrentProcess();
            SetProcessWorkingSetSize(proc.Handle, (IntPtr)(-1), (IntPtr)(-1));
        }
        catch { }
    }

    // --- UI EVENT HANDLERS ---

    private void LanguageCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isLoadingUi) return;
        if (LanguageCombo.SelectedItem is ComboBoxItem item && item.Tag is string lang)
        {
            Loc.Instance.Language = lang;
            _config.Language = lang;

            _isLoadingUi = true;
            PopulateDevices();
            RefreshCategories();
            _isLoadingUi = false;

            foreach (var s in _sounds) s.RefreshLocalizedProperties();
            RebuildTrayMenu();
            UpdateStopHotkeyButtonText();
            UpdateEmptyStateAndCount();
            SetStatus(Loc.Instance.Format("ReadyCount", _sounds.Count));
            SaveConfig();
        }
    }

    private void AddSounds_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = Loc.Instance["FileDialogTitle"],
            Multiselect = true,
            Filter = Loc.Instance["FileDialogFilter"]
        };

        if (dialog.ShowDialog(this) == true)
        {
            ImportPaths(dialog.FileNames);
        }
    }

    private void ImportPaths(IEnumerable<string> paths)
    {
        int added = 0;

        foreach (var rawPath in paths)
        {
            if (Directory.Exists(rawPath))
            {
                var folderCategory = new DirectoryInfo(rawPath).Name;
                foreach (var file in Directory.EnumerateFiles(rawPath, "*.*", SearchOption.AllDirectories))
                {
                    if (AddSingleFile(file, folderCategory)) added++;
                }
            }
            else if (File.Exists(rawPath))
            {
                if (AddSingleFile(rawPath, Loc.Instance["DefaultCategory"])) added++;
            }
        }

        if (added > 0)
        {
            RefreshCategories();
            _soundsView.Refresh();
            UpdateEmptyStateAndCount();
            SaveConfig();
            SetStatus(Loc.Instance.Format("AddedSounds", added));
        }
    }

    private bool AddSingleFile(string filePath, string category)
    {
        var ext = Path.GetExtension(filePath);
        if (!SupportedExtensions.Contains(ext)) return false;

        if (_sounds.Any(s => string.Equals(s.FilePath, filePath, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        var item = new SoundItem
        {
            Name = Path.GetFileNameWithoutExtension(filePath),
            FilePath = filePath,
            Category = category,
            DurationText = AudioEngine.GetAudioDurationText(filePath)
        };

        _sounds.Add(item);
        return true;
    }

    private void Window_DragOver(object sender, System.Windows.DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop)
            ? System.Windows.DragDropEffects.Copy
            : System.Windows.DragDropEffects.None;
        e.Handled = true;
    }

    private void Window_Drop(object sender, System.Windows.DragEventArgs e)
    {
        if (e.Data.GetData(System.Windows.DataFormats.FileDrop) is string[] files)
        {
            ImportPaths(files);
        }
    }

    private void PlayToggle_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is SoundItem item)
        {
            TriggerSound(item);
        }
    }

    private void StopAll_Click(object sender, RoutedEventArgs e) => _audio.StopAll();

    private void AssignHotkey_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not SoundItem item) return;

        _hotkeys.SetSuspended(true);
        try
        {
            var title = Loc.Instance.Format("HotkeyDialogTitle", item.Name);
            var dlg = new HotkeyDialog(title, item.HotkeyModifiers, item.HotkeyVirtualKey)
            {
                Owner = this
            };

            if (dlg.ShowDialog() == true)
            {
                if (dlg.SelectedVirtualKey != 0)
                {
                    foreach (var other in _sounds.Where(s => s.Id != item.Id
                        && s.HotkeyModifiers == dlg.SelectedModifiers
                        && s.HotkeyVirtualKey == dlg.SelectedVirtualKey))
                    {
                        other.HotkeyModifiers = 0;
                        other.HotkeyVirtualKey = 0;
                    }
                }

                item.HotkeyModifiers = dlg.SelectedModifiers;
                item.HotkeyVirtualKey = dlg.SelectedVirtualKey;
                RebuildGlobalHotkeys();
                SaveConfig();
                SetStatus(Loc.Instance.Format("HotkeyUpdated", item.Name, item.HotkeyDisplay));
            }
        }
        finally
        {
            _hotkeys.SetSuspended(false);
        }
    }

    private void EditStopHotkey_Click(object sender, RoutedEventArgs e)
    {
        _hotkeys.SetSuspended(true);
        try
        {
            var dlg = new HotkeyDialog(Loc.Instance["StopHotkeyDialogTitle"], _config.StopAllModifiers, _config.StopAllVirtualKey)
            {
                Owner = this
            };

            if (dlg.ShowDialog() == true)
            {
                _config.StopAllModifiers = dlg.SelectedModifiers;
                _config.StopAllVirtualKey = dlg.SelectedVirtualKey;
                UpdateStopHotkeyButtonText();
                RebuildGlobalHotkeys();
                SaveConfig();
            }
        }
        finally
        {
            _hotkeys.SetSuspended(false);
        }
    }

    private void EditSound_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not SoundItem item) return;

        var dlg = new RenameDialog(item.Name, item.Category) { Owner = this };
        if (dlg.ShowDialog() == true)
        {
            item.Name = dlg.SoundName;
            item.Category = dlg.Category;
            RefreshCategories();
            _soundsView.Refresh();
            SaveConfig();
        }
    }

    private void DeleteSound_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not SoundItem item) return;

        _audio.StopSound(item.Id);
        _sounds.Remove(item);
        RefreshCategories();
        UpdateEmptyStateAndCount();
        RebuildGlobalHotkeys();
        SaveConfig();
        SetStatus(Loc.Instance.Format("DeletedSound", item.Name));
    }

    private void ItemVolume_Released(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        SaveConfig();
    }

    private void DeviceSelection_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_isLoadingUi) return;
        ApplyAudioConfiguration();
        SaveConfig();
    }

    private void DeviceToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_isLoadingUi) return;
        ApplyAudioConfiguration();
        SaveConfig();
    }

    private void Option_Changed(object sender, RoutedEventArgs e)
    {
        if (_isLoadingUi) return;
        _audio.OverlapSounds = OverlapCheck.IsChecked == true;
        _config.OverlapSounds = _audio.OverlapSounds;
        _config.MinimizeToTray = MinimizeToTrayCheck.IsChecked == true;
        SaveConfig();
    }

    private void VolumeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isLoadingUi) return;
        UpdateVolumeLabels();
        _audio.DiscordVolume = (float)(DiscordVolumeSlider.Value / 100.0);
        _audio.MonitorVolume = (float)(MonitorVolumeSlider.Value / 100.0);
        _audio.MicVolume = (float)(MicVolumeSlider.Value / 100.0);

        _config.DiscordVolume = _audio.DiscordVolume;
        _config.MonitorVolume = _audio.MonitorVolume;
        _config.MicVolume = _audio.MicVolume;
    }

    private void RefreshDevices_Click(object sender, RoutedEventArgs e)
    {
        _isLoadingUi = true;
        PopulateDevices();
        _isLoadingUi = false;
        ApplyAudioConfiguration();
        SetStatus(Loc.Instance["DevicesRefreshed"]);
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        _soundsView.Refresh();
        UpdateEmptyStateAndCount();
    }

    private void CategoryFilter_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_isLoadingUi) return;
        _soundsView.Refresh();
        UpdateEmptyStateAndCount();
    }

    private void SetupGuide_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SetupGuideDialog { Owner = this };
        dlg.ShowDialog();
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (!_isExiting && MinimizeToTrayCheck.IsChecked == true)
        {
            e.Cancel = true;
            Hide();
            TrimWorkingSet();
            if (!_trayHintShown && _trayIcon != null)
            {
                _trayHintShown = true;
                _trayIcon.ShowBalloonTip(2500,
                    Loc.Instance["TrayBalloonTitle"],
                    Loc.Instance["TrayBalloonText"],
                    Forms.ToolTipIcon.Info);
            }
            return;
        }

        SaveConfig();
        _memoryTimer.Stop();
        _micMeterTimer.Stop();
        _hotkeys.Dispose();
        _audio.Dispose();

        if (_trayIcon != null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _trayIcon = null;
        }
        _generatedIcon?.Dispose();
    }
}
