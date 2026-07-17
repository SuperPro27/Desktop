using System.Windows;
using DesktopBeautifier.Services;

namespace DesktopBeautifier.Views;

public partial class RenameFenceWindow : Window, IInitialDialogFocusTarget
{
    public RenameFenceWindow(string title)
    {
        InitializeComponent();
        TitleBox.Text = title;
    }

    public string FenceTitle => TitleBox.Text.Trim();

    public void ApplyInitialFocus(bool selectAllText)
    {
        TitleBox.Focus();
        if (selectAllText)
        {
            TitleBox.SelectAll();
        }
    }

    private void OnConfirmClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(FenceTitle))
        {
            return;
        }

        DialogResult = true;
    }
}
