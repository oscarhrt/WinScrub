using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using WinScrub.Gui.Services;
using WinScrub.Gui.ViewModels;

namespace WinScrub.Gui.Pages;

/// <summary>
/// About page: version, copyright, license, links and manual update check.
/// </summary>
public partial class AboutPage : UserControl
{
    private const string RepoUrl = "https://github.com/oscarhrt/WinScrub";
    private const string PrivacyUrl = "https://github.com/oscarhrt/WinScrub/blob/main/docs/privacy.md";

    private readonly GuiAppServices services;
    private readonly AboutViewModel viewModel;

    public AboutPage(GuiAppServices services)
    {
        InitializeComponent();
        this.services = services;
        viewModel = new AboutViewModel(services);
        viewModel.CheckCompleted += OnCheckCompleted;
        DataContext = viewModel;
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        ApplyTexts();
    }

    /// <summary>
    /// Re-applies localized captions after a language change.
    /// </summary>
    public void RefreshTexts()
    {
        ApplyTexts();
    }

    private void ApplyTexts()
    {
        PageTitleText.Text = UiStringsBridge.Get("About.Title");
        SubtitleText.Text = UiStringsBridge.Get("About.Subtitle");
        VersionText.Text = viewModel.VersionText;
        CopyrightText.Text = UiStringsBridge.Get("About.Copyright");
        LicenseHeader.Text = UiStringsBridge.Get("About.LicenseHeader");
        LicenseText.Text = UiStringsBridge.Get("About.LicenseText");
        LinksHeader.Text = UiStringsBridge.Get("About.LinksHeader");
        RepoButton.Content = UiStringsBridge.Get("About.Repository");
        PrivacyButton.Content = UiStringsBridge.Get("About.Privacy");
        CheckUpdatesButton.Content = UiStringsBridge.Get("About.CheckUpdates");
        UpdateStatusText.Text = viewModel.UpdateStatusText;
    }

    private void OnCheckCompleted(UpdateCheckOutcome outcome)
    {
        UpdateStatusText.Text = viewModel.UpdateStatusText;
        if (outcome.Succeeded && outcome.UpdateAvailable && !string.IsNullOrEmpty(outcome.ReleaseUrl))
        {
            var dialog = new ConfirmWindow(
                UiStringsBridge.Get("Update.Title"),
                UiStringsBridge.Get("Update.Heading"),
                UiStringsBridge.Format("Update.Body", outcome.LatestVersion ?? "", viewModel.VersionText),
                UiStringsBridge.Get("Update.OpenButton"))
            {
                Owner = Window.GetWindow(this),
            };
            if (dialog.ShowDialog() == true)
            {
                OpenUrl(outcome.ReleaseUrl!);
            }
        }
    }

    private void OnCheckUpdates(object sender, RoutedEventArgs e)
    {
        viewModel.CheckForUpdates(manual: true);
        UpdateStatusText.Text = viewModel.UpdateStatusText;
    }

    private void OnOpenRepo(object sender, RoutedEventArgs e)
    {
        OpenUrl(RepoUrl);
    }

    private void OnOpenPrivacy(object sender, RoutedEventArgs e)
    {
        OpenUrl(PrivacyUrl);
    }

    private static void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch
        {
            // Shell may be unavailable; ignore.
        }
    }
}
