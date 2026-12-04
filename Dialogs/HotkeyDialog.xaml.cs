using System.Windows;
using System.Windows.Input;
using Soundpad.Models;

namespace Soundpad.Dialogs;

public partial class HotkeyDialog : Window
{
    public uint SelectedModifiers { get; private set; }
    public int SelectedVirtualKey { get; private set; }

    public HotkeyDialog(string title, uint currentModifiers, int currentVirtualKey)
    {
        InitializeComponent();
        Title = title;
        SelectedModifiers = currentModifiers;
        SelectedVirtualKey = currentVirtualKey;
        UpdatePreview();
    }

    private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        e.Handled = true;

        Key key = e.Key == Key.System ? e.SystemKey : e.Key;

        // Ignore lone modifier keys
        if (key is Key.LeftCtrl or Key.RightCtrl
            or Key.LeftAlt or Key.RightAlt
            or Key.LeftShift or Key.RightShift
            or Key.LWin or Key.RWin)
        {
            return;
        }

        if (key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None)
        {
            DialogResult = false;
            return;
        }

        uint mods = 0;
        var m = Keyboard.Modifiers;
        if (m.HasFlag(ModifierKeys.Alt)) mods |= 0x0001;
        if (m.HasFlag(ModifierKeys.Control)) mods |= 0x0002;
        if (m.HasFlag(ModifierKeys.Shift)) mods |= 0x0004;
        if (m.HasFlag(ModifierKeys.Windows)) mods |= 0x0008;

        int vk = KeyInterop.VirtualKeyFromKey(key);
        if (vk == 0) return;

        SelectedModifiers = mods;
        SelectedVirtualKey = vk;
        UpdatePreview();
    }

    private void UpdatePreview()
    {
        HotkeyPreviewText.Text = SelectedVirtualKey == 0
            ? Services.Loc.Instance["HotkeyWait"]
            : SoundItem.FormatHotkey(SelectedModifiers, SelectedVirtualKey);
    }

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        SelectedModifiers = 0;
        SelectedVirtualKey = 0;
        DialogResult = true;
    }

    private void Save_Click(object sender, RoutedEventArgs e) => DialogResult = true;
    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
