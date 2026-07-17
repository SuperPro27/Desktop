using System.Windows;
using DesktopBeautifier.Services;

namespace DesktopBeautifier.Views;

public partial class RenameItemWindow : Window, IInitialDialogFocusTarget
{
    public RenameItemWindow(string name)
    {
        InitializeComponent();
        NameBox.Text = name;
    }

    public string ItemName => NameBox.Text.Trim();

    public void ApplyInitialFocus(bool selectAllText)
    {
        NameBox.Focus();
        if (selectAllText)
        {
            NameBox.SelectAll();
        }
    }

    private void OnConfirmClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(ItemName))
        {
            return;
        }

        DialogResult = true;
    }
}
