using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using WinScrub.Core.Storage;
using WinScrub.Gui.Helpers;

namespace WinScrub.Gui.Services;

/// <summary>
/// One run row on the history page.
/// </summary>
public sealed class HistoryRunRow : ObservableObject
{
    public HistoryRunRow(CleanHistoryRecord record)
    {
        Record = record;
    }

    public CleanHistoryRecord Record { get; }

    public string RunId => Record.RunId;

    public string TimestampText => FormatTimestamp(Record.TimestampUtc);

    public string ModeText
    {
        get
        {
            if (string.Equals(Record.Mode, "oneClick", StringComparison.OrdinalIgnoreCase))
            {
                return UiStringsBridge.Get("Common.Mode.OneClick");
            }

            return UiStringsBridge.Get("Common.Mode.Standard");
        }
    }

    public string BytesText => UiStringsBridge.Bytes(Record.Bytes);

    public string FilesText => Record.Files.ToString("N0");

    public string RunLine => UiStringsBridge.Format("History.RunLine", TimestampText, ModeText, BytesText, FilesText);

    public RestorePointHistory RestorePoint => Record.RestorePoint;

    public static string FormatTimestamp(string timestampUtc)
    {
        if (DateTimeOffset.TryParse(timestampUtc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var value))
        {
            return value.LocalDateTime.ToString("yyyy/MM/dd HH:mm", CultureInfo.InvariantCulture);
        }

        return timestampUtc;
    }

    public void RefreshText()
    {
        Raise(nameof(TimestampText));
        Raise(nameof(ModeText));
        Raise(nameof(BytesText));
        Raise(nameof(FilesText));
        Raise(nameof(RunLine));
    }
}

/// <summary>
/// One item line inside a run detail.
/// </summary>
public sealed class HistoryItemRow
{
    public HistoryItemRow(CleanHistoryItem item)
    {
        Item = item;
    }

    public CleanHistoryItem Item { get; }

    public string Title => string.IsNullOrWhiteSpace(Item.Title) ? Item.Id : Item.Title;

    public string BytesText => UiStringsBridge.Bytes(Item.Bytes);

    public string Line => UiStringsBridge.Format(
        "History.ItemLine", Title, BytesText, Item.FilesCleaned.ToString("N0"), Item.FilesSkipped.ToString("N0"), Item.FilesFailed.ToString("N0"));
}

/// <summary>
/// One file line inside a run detail.
/// </summary>
public sealed class HistoryFileRow
{
    public HistoryFileRow(CleanHistoryFile file)
    {
        File = file;
    }

    public CleanHistoryFile File { get; }

    public string Path => File.Path;

    public string BytesText => UiStringsBridge.Bytes(File.Bytes);

    public string StatusText
    {
        get
        {
            switch ((File.Status ?? "").ToLowerInvariant())
            {
                case "deleted": return UiStringsBridge.Get("History.Status.Deleted");
                case "skipped": return UiStringsBridge.Get("History.Status.Skipped");
                case "failed": return UiStringsBridge.Get("History.Status.Failed");
                default: return File.Status ?? "";
            }
        }
    }

    public string Reason => File.Reason ?? "";
}

/// <summary>
/// View state for the history page: run list, search filter, selected run detail.
/// </summary>
public sealed class HistoryViewModel : ObservableObject
{
    private IReadOnlyList<HistoryRunRow> runs;
    private IReadOnlyList<HistoryRunRow> filteredRuns;
    private HistoryRunRow? selectedRun;
    private IReadOnlyList<HistoryItemRow> detailItems;
    private IReadOnlyList<HistoryFileRow> detailFiles;
    private HistoryFileRow? selectedFile;
    private string searchText = "";
    private string detailHeading = "";
    private string detailTotals = "";

    public HistoryViewModel()
    {
        runs = new List<HistoryRunRow>();
        filteredRuns = new List<HistoryRunRow>();
        detailItems = new List<HistoryItemRow>();
        detailFiles = new List<HistoryFileRow>();
    }

    public IReadOnlyList<HistoryRunRow> FilteredRuns
    {
        get => filteredRuns;
        private set => SetProperty(ref filteredRuns, value);
    }

    public HistoryRunRow? SelectedRun
    {
        get => selectedRun;
        set
        {
            if (SetProperty(ref selectedRun, value))
            {
                UpdateDetail();
            }
        }
    }

    public IReadOnlyList<HistoryItemRow> DetailItems
    {
        get => detailItems;
        private set => SetProperty(ref detailItems, value);
    }

    public IReadOnlyList<HistoryFileRow> DetailFiles
    {
        get => detailFiles;
        private set => SetProperty(ref detailFiles, value);
    }

    public HistoryFileRow? SelectedFile
    {
        get => selectedFile;
        set => SetProperty(ref selectedFile, value);
    }

    public string SearchText
    {
        get => searchText;
        set
        {
            if (SetProperty(ref searchText, value))
            {
                ApplyFilter();
            }
        }
    }

    public string DetailHeading
    {
        get => detailHeading;
        private set => SetProperty(ref detailHeading, value);
    }

    public string DetailTotals
    {
        get => detailTotals;
        private set => SetProperty(ref detailTotals, value);
    }

    /// <summary>
    /// Reloads all runs from the store and re-applies the filter.
    /// </summary>
    public void Reload(HistoryStore store)
    {
        var records = store.ReadAll();
        var rows = new List<HistoryRunRow>();
        foreach (var record in records)
        {
            rows.Add(new HistoryRunRow(record));
        }

        rows.Sort((a, b) => string.Compare(b.Record.TimestampUtc, a.Record.TimestampUtc, StringComparison.Ordinal));
        runs = rows;
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        var needle = SearchText?.Trim() ?? "";
        List<HistoryRunRow> result;
        if (needle.Length == 0)
        {
            result = new List<HistoryRunRow>(runs);
        }
        else
        {
            result = new List<HistoryRunRow>();
            foreach (var row in runs)
            {
                if (Matches(row, needle))
                {
                    result.Add(row);
                }
            }
        }

        FilteredRuns = result;
    }

    private static bool Matches(HistoryRunRow row, string needle)
    {
        if (row.RunLine.Contains(needle, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        foreach (var item in row.Record.Items)
        {
            if ((item.Title ?? "").Contains(needle, StringComparison.OrdinalIgnoreCase)
                || (item.Id ?? "").Contains(needle, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        foreach (var file in row.Record.FileEntries)
        {
            if ((file.Path ?? "").Contains(needle, StringComparison.OrdinalIgnoreCase)
                || (file.Reason ?? "").Contains(needle, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private void UpdateDetail()
    {
        var run = SelectedRun;
        if (run is null)
        {
            DetailHeading = "";
            DetailTotals = "";
            DetailItems = new List<HistoryItemRow>();
            DetailFiles = new List<HistoryFileRow>();
            return;
        }

        var record = run.Record;
        DetailHeading = UiStringsBridge.Format("History.Detail.Heading", run.TimestampText);
        DetailTotals = UiStringsBridge.Format("History.Detail.Totals",
            UiStringsBridge.Bytes(record.Bytes), record.Files.ToString("N0"),
            record.Succeeded.ToString("N0"), record.Skipped.ToString("N0"), record.Failed.ToString("N0"));

        var items = new List<HistoryItemRow>();
        foreach (var item in record.Items)
        {
            items.Add(new HistoryItemRow(item));
        }

        DetailItems = items;

        var files = new List<HistoryFileRow>();
        foreach (var file in record.FileEntries)
        {
            files.Add(new HistoryFileRow(file));
        }

        DetailFiles = files;
    }

    public void RefreshTexts()
    {
        foreach (var row in runs)
        {
            row.RefreshText();
        }

        ApplyFilter();
        UpdateDetail();
    }
}
