using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using System.Windows.Input;

namespace Soundpad.Models;

public class SoundItem : INotifyPropertyChanged
{
    private string _name = string.Empty;
    private string _filePath = string.Empty;
    private string _category = "General";
    private float _volume = 1.0f;
    private uint _hotkeyModifiers;
    private int _hotkeyVirtualKey;
    private string _durationText = "--:--";
    private bool _isPlaying;

    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public string Name
    {
        get => _name;
        set { if (_name != value) { _name = value; OnPropertyChanged(); } }
    }

    public string FilePath
    {
        get => _filePath;
        set
        {
            if (_filePath != value)
            {
                _filePath = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(FileExists));
            }
        }
    }

    public string Category
    {
        get => _category;
        set { if (_category != value) { _category = string.IsNullOrWhiteSpace(value) ? Services.Loc.Instance["DefaultCategory"] : value.Trim(); OnPropertyChanged(); } }
    }

    /// <summary>Per-clip volume multiplier (0.0 to 2.0).</summary>
    public float Volume
    {
        get => _volume;
        set
        {
            var clamped = Math.Clamp(value, 0f, 2f);
            if (Math.Abs(_volume - clamped) > 0.001f)
            {
                _volume = clamped;
                OnPropertyChanged();
                OnPropertyChanged(nameof(VolumePercent));
            }
        }
    }

    [JsonIgnore]
    public int VolumePercent
    {
        get => (int)Math.Round(_volume * 100);
        set => Volume = value / 100f;
    }

    /// <summary>Win32 MOD_* bitmask (MOD_ALT=1, MOD_CONTROL=2, MOD_SHIFT=4, MOD_WIN=8).</summary>
    public uint HotkeyModifiers
    {
        get => _hotkeyModifiers;
        set
        {
            if (_hotkeyModifiers != value)
            {
                _hotkeyModifiers = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HotkeyDisplay));
                OnPropertyChanged(nameof(HasHotkey));
            }
        }
    }

    /// <summary>Win32 Virtual-Key code (0 = none).</summary>
    public int HotkeyVirtualKey
    {
        get => _hotkeyVirtualKey;
        set
        {
            if (_hotkeyVirtualKey != value)
            {
                _hotkeyVirtualKey = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HotkeyDisplay));
                OnPropertyChanged(nameof(HasHotkey));
            }
        }
    }

    public string DurationText
    {
        get => _durationText;
        set { if (_durationText != value) { _durationText = value; OnPropertyChanged(); } }
    }

    [JsonIgnore]
    public bool IsPlaying
    {
        get => _isPlaying;
        set { if (_isPlaying != value) { _isPlaying = value; OnPropertyChanged(); } }
    }

    [JsonIgnore]
    public bool FileExists => !string.IsNullOrWhiteSpace(_filePath) && File.Exists(_filePath);

    [JsonIgnore]
    public bool HasHotkey => _hotkeyVirtualKey != 0;

    [JsonIgnore]
    public string HotkeyDisplay => FormatHotkey(_hotkeyModifiers, _hotkeyVirtualKey);

    public void RefreshLocalizedProperties()
    {
        OnPropertyChanged(nameof(HotkeyDisplay));
    }

    public static string FormatHotkey(uint modifiers, int virtualKey)
    {
        if (virtualKey == 0) return Services.Loc.Instance["HotkeyNone"];

        var parts = new System.Collections.Generic.List<string>(4);
        if ((modifiers & 0x0002) != 0) parts.Add("Ctrl");
        if ((modifiers & 0x0001) != 0) parts.Add("Alt");
        if ((modifiers & 0x0004) != 0) parts.Add("Shift");
        if ((modifiers & 0x0008) != 0) parts.Add("Win");

        var key = KeyInterop.KeyFromVirtualKey(virtualKey);
        parts.Add(FormatKeyName(key));
        return string.Join(" + ", parts);
    }

    private static string FormatKeyName(Key key) => key switch
    {
        >= Key.D0 and <= Key.D9 => ((int)(key - Key.D0)).ToString(),
        >= Key.NumPad0 and <= Key.NumPad9 => $"Num{key - Key.NumPad0}",
        Key.Multiply => "Num*",
        Key.Add => "Num+",
        Key.Subtract => "Num-",
        Key.Divide => "Num/",
        Key.Decimal => "Num.",
        Key.OemTilde => "`",
        Key.OemMinus => "-",
        Key.OemPlus => "=",
        Key.OemOpenBrackets => "[",
        Key.OemCloseBrackets => "]",
        Key.Space => "Space",
        _ => key.ToString()
    };

    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
