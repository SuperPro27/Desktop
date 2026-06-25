using System.Windows;

namespace DesktopBeautifier.Views;

public partial class RenameItemWindow : Window
{
    public RenameItemWindow(string name)
    {
        InitializeComponent();
        NameBox.Text = name;
        NameBox.SelectAll();
        NameBox.Focus();
    }

    public string ItemName => NameBox.Text.Trim();

    private void OnConfirmClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(ItemName))
        {
            return;
        }

        DialogResult = true;
    }
}
