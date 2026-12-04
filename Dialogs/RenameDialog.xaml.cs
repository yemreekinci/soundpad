using System.Windows;
using Soundpad.Services;

namespace Soundpad.Dialogs;

public partial class RenameDialog : Window
{
    public string SoundName => NameBox.Text.Trim();
    public string Category => string.IsNullOrWhiteSpace(CategoryBox.Text)
        ? Loc.Instance["DefaultCategory"]
        : CategoryBox.Text.Trim();

    public RenameDialog(string currentName, string currentCategory)
    {
        InitializeComponent();
        NameBox.Text = currentName;
        CategoryBox.Text = currentCategory;
        Loaded += (_, _) =>
        {
            NameBox.Focus();
            NameBox.SelectAll();
        };
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(NameBox.Text)) return;
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
