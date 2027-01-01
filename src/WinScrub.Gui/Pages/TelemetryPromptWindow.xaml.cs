using System.Windows;
using WinScrub.Gui.Services;

namespace WinScrub.Gui.Pages;

/// <summary>
/// First-run telemetry consent dialog. The user either enables telemetry explicitly
/// (checkbox + enable button) or declines; both paths close the dialog.
/// </summary>
public partial class TelemetryPromptWindow : Window
{
    public TelemetryPromptWindow()
    {
        InitializeComponent();
        Title = UiStringsBridge.Get("TelemetryPrompt.Title");
        HeadingText.Text = UiStringsBridge.Get("TelemetryPrompt.Heading");
        BodyText.Text = UiStringsBridge.Get("TelemetryPrompt.Body");
        EnableCheck.Content = UiStringsBridge.Get("TelemetryPrompt.Checkbox");
        EnableButton.Content = UiStringsBridge.Get("TelemetryPrompt.Enable");
        NoThanksButton.Content = UiStringsBridge.Get("TelemetryPrompt.NoThanks");
    }

    /// <summary>
    /// Whether the user consented to telemetry.
    /// </summary>
    public bool EnableTelemetry { get; private set; }

    private void OnEnable(object sender, RoutedEventArgs e)
    {
        EnableTelemetry = EnableCheck.IsChecked == true;
        DialogResult = true;
        Close();
    }

    private void OnNoThanks(object sender, RoutedEventArgs e)
    {
        EnableTelemetry = false;
        DialogResult = false;
        Close();
    }
}
