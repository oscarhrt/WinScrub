using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using WinScrub.Core.Storage;
using WinScrub.Gui.Services;
using WinScrub.Gui.ViewModels;

namespace WinScrub.Gui.Pages;

/// <summary>
/// History page: run list with search, run detail (items and per-file grid) and
/// JSON/CSV export of the selected run.
/// </summary>
public partial class HistoryPage : UserControl
{
    private readonly GuiAppServices services;
    private readonly HistoryViewModel viewModel;

    public HistoryPage(GuiAppServices services)
    {
        InitializeComponent();
        this.services = services;
        viewModel = new HistoryViewModel();
        DataContext = viewModel;
        RunsList.ItemsSource = viewModel.FilteredRuns;
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        viewModel.Reload(services.HistoryStore);
        RunsList.ItemsSource = viewModel.FilteredRuns;
        ApplyTexts();

        // Show the newest run's detail straight away instead of an empty pane.
        if (RunsList.Items.Count > 0 && RunsList.SelectedIndex < 0)
        {
            RunsList.SelectedIndex = 0;
        }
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
        PageTitleText.Text = UiStringsBridge.Get("History.Title");
        SubtitleText.Text = UiStringsBridge.Get("History.Subtitle");
        SearchLabel.Text = UiStringsBridge.Get("History.SearchLabel");
        SearchBox.Tag = UiStringsBridge.Get("History.SearchPlaceholder");
        ItemsHeader.Text = UiStringsBridge.Get("History.Detail.ItemsHeader");
        FilesHeader.Text = UiStringsBridge.Get("History.Detail.FilesHeader");
        ExportJsonButton.Content = UiStringsBridge.Get("History.ExportJsonTitle");
        ExportCsvButton.Content = UiStringsBridge.Get("History.ExportCsvTitle");
        PathColumn.Header = UiStringsBridge.Get("Common.Column.Path");
        SizeColumn.Header = UiStringsBridge.Get("Common.Column.Size");
        StatusColumn.Header = UiStringsBridge.Get("Common.Column.Status");
        ReasonColumn.Header = UiStringsBridge.Get("Common.Column.Reason");
    }

    private void OnSearchChanged(object sender, TextChangedEventArgs e)
    {
        viewModel.SearchText = SearchBox.Text;
        RunsList.ItemsSource = viewModel.FilteredRuns;
    }

    private void OnRunSelected(object sender, SelectionChangedEventArgs e)
    {
        viewModel.SelectedRun = RunsList.SelectedItem as HistoryRunRow;
        DetailHeadingText.Text = viewModel.DetailHeading;
        DetailTotalsText.Text = viewModel.DetailTotals;
        ItemsList.ItemsSource = viewModel.DetailItems;
        FilesGrid.ItemsSource = viewModel.DetailFiles;
    }

    private void OnExportJson(object sender, RoutedEventArgs e)
    {
        Export("json", UiStringsBridge.Get("History.ExportJsonTitle"), UiStringsBridge.Get("History.ExportFilterJson"),
            r => services.HistoryStore.ExportJson(r));
    }

    private void OnExportCsv(object sender, RoutedEventArgs e)
    {
        Export("csv", UiStringsBridge.Get("History.ExportCsvTitle"), UiStringsBridge.Get("History.ExportFilterCsv"),
            r => services.HistoryStore.ExportCsv(r));
    }

    private void Export(string extension, string title, string filter, Func<CleanHistoryRecord, string> build)
    {
        var row = viewModel.SelectedRun;
        if (row is null)
        {
            return;
        }

        var dialog = new SaveFileDialog
        {
            Title = title,
            Filter = filter,
            FileName = "winscrub-history-" + row.RunId.Substring(0, Math.Min(8, row.RunId.Length)) + "." + extension,
        };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            File.WriteAllText(dialog.FileName, build(row.Record), System.Text.Encoding.UTF8);
            MessageBox.Show(
                Window.GetWindow(this),
                UiStringsBridge.Format("History.Exported", dialog.FileName),
                "WinScrub",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                Window.GetWindow(this),
                UiStringsBridge.Format("History.ExportFailed", ex.Message),
                "WinScrub",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }
}
