using System.Windows;

namespace DesktopBeautifier.Views;

public partial class RenameFenceWindow : Window
{
    public RenameFenceWindow(string title)
    {
        InitializeComponent();
        TitleBox.Text = title;
        TitleBox.SelectAll();
        TitleBox.Focus();
    }

    public string FenceTitle => TitleBox.Text.Trim();

    private void OnConfirmClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(FenceTitle))
        {
            return;
        }

        DialogResult = true;
    }
}
