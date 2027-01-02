using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using WinScrub.Core.Cleaning;
using WinScrub.Core.Scanning;
using WinScrub.Gui.Helpers;
using WinScrub.Gui.Services;
using WinScrub.Gui.ViewModels;

namespace WinScrub.Gui.Pages;

/// <summary>
/// Cleaner page: drives, item list, selection helpers, scan/clean actions and the
/// confirm/restore-point/summary dialogs around the flow.
/// </summary>
public partial class CleanerPage : UserControl, ICleanerDialogs
{
    private readonly GuiAppServices services;
    private readonly Func<WinScrub.Core.Platform.IPlatform> platformFactory;
    private readonly CleanerViewModel viewModel;
    private readonly CleaningFlow flow;

    public CleanerPage(GuiAppServices services, Func<WinScrub.Core.Platform.IPlatform> platformFactory)
    {
        InitializeComponent();
        this.services = services;
        this.platformFactory = platformFactory;
        viewModel = new CleanerViewModel(services, platformFactory);
        viewModel.PageTitle = UiStringsBridge.Get("Cleaner.Title");
        viewModel.Subtitle = UiStringsBridge.Get("Cleaner.Subtitle");
        viewModel.ItemsHeader = UiStringsBridge.Get("Cleaner.ItemsHeader");
        viewModel.DrivesHeader = UiStringsBridge.Get("Cleaner.DrivesHeader");
        viewModel.SelectSafeText = UiStringsBridge.Get("Cleaner.SelectSafeButton");
        viewModel.SelectAllText = UiStringsBridge.Get("Cleaner.SelectAllButton");
        viewModel.ClearText = UiStringsBridge.Get("Cleaner.ClearSelectionButton");
        viewModel.ScanText = UiStringsBridge.Get("Cleaner.ScanButton");
        viewModel.CleanText = UiStringsBridge.Get("Cleaner.CleanButtonUnscanned");
        viewModel.OneClickText = UiStringsBridge.Get("Cleaner.OneClickLabel");
        viewModel.CancelText = UiStringsBridge.Get("Cleaner.CancelButton");
        flow = new CleaningFlow(services, platformFactory, this, viewModel);
        DataContext = viewModel;
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            viewModel.Reset();
        }
        catch (Exception ex)
        {
            // Diagnostic hook for the automated smoke test: a thrown Reset() leaves
            // the page blank, so persist the exception for the harness to read.
            System.IO.File.WriteAllText(
                Environment.ExpandEnvironmentVariables("%TEMP%\\winscrub-cleaner-reset-error.txt"),
                ex.ToString());
            throw;
        }
    }

    /// <summary>
    /// Re-applies localized captions after a language change.
    /// </summary>
    public void RefreshTexts()
    {
        viewModel.PageTitle = UiStringsBridge.Get("Cleaner.Title");
        viewModel.Subtitle = UiStringsBridge.Get("Cleaner.Subtitle");
        viewModel.ItemsHeader = UiStringsBridge.Get("Cleaner.ItemsHeader");
        viewModel.DrivesHeader = UiStringsBridge.Get("Cleaner.DrivesHeader");
        viewModel.SelectSafeText = UiStringsBridge.Get("Cleaner.SelectSafeButton");
        viewModel.SelectAllText = UiStringsBridge.Get("Cleaner.SelectAllButton");
        viewModel.ClearText = UiStringsBridge.Get("Cleaner.ClearSelectionButton");
        viewModel.ScanText = UiStringsBridge.Get("Cleaner.ScanButton");
        viewModel.OneClickText = UiStringsBridge.Get("Cleaner.OneClickLabel");
        viewModel.CancelText = UiStringsBridge.Get("Cleaner.CancelButton");
        viewModel.Reset();
    }

    private void OnSelectSafe(object sender, RoutedEventArgs e)
    {
        viewModel.SelectSafe();
        viewModel.UpdateSelectedTotal();
    }

    private void OnSelectAll(object sender, RoutedEventArgs e)
    {
        viewModel.SelectAll();
        viewModel.UpdateSelectedTotal();
    }

    private void OnClear(object sender, RoutedEventArgs e)
    {
        viewModel.ClearSelection();
        viewModel.UpdateSelectedTotal();
    }

    private void OnScan(object sender, RoutedEventArgs e)
    {
        viewModel.IsOneClick = false;
        flow.Start(scanThenClean: false);
    }

    private void OnClean(object sender, RoutedEventArgs e)
    {
        flow.CleanNow();
    }

    private void OnOneClick(object sender, RoutedEventArgs e)
    {
        flow.Start(scanThenClean: true);
    }

    private void OnCancel(object sender, RoutedEventArgs e)
    {
        viewModel.CancelOperations();
    }

    /// <summary>
    /// Standard confirm dialog listing the selected categories, drives and size,
    /// with an extra risk confirmation when advanced items are included.
    /// </summary>
    public bool ConfirmClean(IReadOnlyList<CleanItemRow> selectedItems, string[] drives, long estimatedBytes)
    {
        var categories = string.Join("\n", selectedItems.Select(i => "- " + i.Title));
        var driveList = string.Join(", ", drives);
        var size = UiStringsBridge.Bytes(estimatedBytes);
        var body = UiStringsBridge.Format("Cleaner.Clean.ConfirmBody", categories, driveList, size);
        if (!ShowQuestion(UiStringsBridge.Get("Cleaner.Clean.ConfirmTitle"), UiStringsBridge.Format("Cleaner.Clean.ConfirmHeading", selectedItems.Count, driveList), body, UiStringsBridge.Get("Cleaner.Clean.ConfirmButton")))
        {
            return false;
        }

        var risky = selectedItems.Where(i => i.IsRisky).ToList();
        if (risky.Count > 0)
        {
            var lines = string.Join("\n", risky.Select(i => UiStringsBridge.Format(
                "Cleaner.Clean.RiskLine", i.Title, i.RiskText, i.Description)));
            var riskBody = UiStringsBridge.Format("Cleaner.Clean.RiskBody", lines);
            if (!ShowQuestion(UiStringsBridge.Get("Cleaner.Clean.RiskTitle"), UiStringsBridge.Get("Cleaner.Clean.RiskHeading"), riskBody, UiStringsBridge.Get("Cleaner.Clean.ContinueButton")))
            {
                return false;
            }
        }

        return true;
    }

    public bool ConfirmContinueWithoutRestorePoint(string message)
    {
        var body = UiStringsBridge.Format("Cleaner.Clean.RestoreFailedBody", message ?? "");
        return ShowQuestion(
            UiStringsBridge.Get("Cleaner.Clean.RestoreFailedTitle"),
            UiStringsBridge.Get("Cleaner.Clean.RestoreFailedHeading"),
            body,
            UiStringsBridge.Get("Cleaner.Clean.RestoreFailedButton"));
    }

    public bool ShowSummary(CleanResult result, IReadOnlyList<CleanItemRow> rows, bool isOneClick, string[] drives)
    {
        var summary = new SummaryWindow(result, isOneClick, drives) { Owner = Window.GetWindow(this) };
        summary.ShowDialog();
        return true;
    }

    private static bool ShowQuestion(string title, string heading, string body, string confirmText)
    {
        var dialog = new ConfirmWindow(title, heading, body, confirmText) { Owner = Window.GetWindow(App.CurrentMainWindow) };
        return dialog.ShowDialog() == true;
    }
}
