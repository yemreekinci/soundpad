using System.Windows;

namespace Soundpad.Dialogs;

public partial class SetupGuideDialog : Window
{
    public SetupGuideDialog()
    {
        InitializeComponent();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
