using System.Windows;
using WinScrub.Gui.Services;

namespace WinScrub.Gui.Pages;

/// <summary>
/// Simple modal confirm dialog with heading, body and one confirm + cancel button.
/// </summary>
public partial class ConfirmWindow : Window
{
    public ConfirmWindow()
    {
        InitializeComponent();
    }

    public ConfirmWindow(string title, string heading, string body, string confirmText)
        : this()
    {
        Title = title;
        HeadingText.Text = heading;
        BodyText.Text = body;
        ConfirmButton.Content = confirmText;
        CancelButton.Content = UiStringsBridge.Get("Common.Cancel");
    }

    private void OnConfirm(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
    }

    private void OnCancel(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}
