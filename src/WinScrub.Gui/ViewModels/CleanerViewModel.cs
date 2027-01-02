using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using WinScrub.Core.Cleaning;
using WinScrub.Core.Manifest;
using WinScrub.Core.Platform;
using WinScrub.Core.Scanning;
using WinScrub.Core.Storage;
using WinScrub.Gui.Helpers;

namespace WinScrub.Gui.Services;

/// <summary>
/// Shared view state and operations for the cleaner page: scan and clean flows,
/// selection helpers and progress reporting.
/// </summary>
public sealed class CleanerViewModel : ObservableObject
{
    private readonly GuiAppServices services;
    private readonly Func<IPlatform> platformFactory;
    private CancellationTokenSource? scanCts;
    private CancellationTokenSource? cleanCts;
    private bool isBusy;
    private string statusText;
    private string selectedTotalText = "";
    private string scanSummaryText = "";
    private bool isOneClick;
    private string pageTitle = "";
    private string subtitle = "";
    private string itemsHeader = "";
    private string drivesHeader = "";
    private string selectSafeText = "";
    private string selectAllText = "";
    private string clearText = "";
    private string scanText = "";
    private string cleanText = "";
    private string oneClickText = "";
    private string cancelText = "";
    private IReadOnlyList<DriveRow> drives;
    private IReadOnlyList<CleanItemRow> items;
    private int progressGeneration;
    private bool isProgressVisible;
    private bool isProgressIndeterminate;
    private double progressValue;
    private string progressText = "";
    private string progressPercentText = "";

    public CleanerViewModel(GuiAppServices services, Func<IPlatform> platformFactory)
    {
        this.services = services;
        this.platformFactory = platformFactory;
        statusText = UiStringsOf("Cleaner.Status.Idle");
        drives = new List<DriveRow>();
        items = new List<CleanItemRow>();
    }

    public IReadOnlyList<DriveRow> Drives
    {
        get => drives;
        private set => SetProperty(ref drives, value);
    }

    public IReadOnlyList<CleanItemRow> Items
    {
        get => items;
        private set => SetProperty(ref items, value);
    }

    public bool IsBusy
    {
        get => isBusy;
        private set
        {
            if (SetProperty(ref isBusy, value))
            {
                Raise(nameof(CanStart));
            }
        }
    }

    public bool CanStart => !IsBusy;

    /// <summary>
    /// Cancellation token for the current clean operation. Returns <see cref="CancellationToken.None"/>
    /// when no clean is in progress.
    /// </summary>
    public CancellationToken CleanCancellationToken => cleanCts?.Token ?? CancellationToken.None;

    public string StatusText
    {
        get => statusText;
        set => SetProperty(ref statusText, value);
    }

    public string SelectedTotalText
    {
        get => selectedTotalText;
        private set => SetProperty(ref selectedTotalText, value);
    }

    public string ScanSummaryText
    {
        get => scanSummaryText;
        private set => SetProperty(ref scanSummaryText, value);
    }

    public bool IsOneClick
    {
        get => isOneClick;
        set => SetProperty(ref isOneClick, value);
    }

    public string PageTitle { get => pageTitle; set => SetProperty(ref pageTitle, value); }
    public string Subtitle { get => subtitle; set => SetProperty(ref subtitle, value); }
    public string ItemsHeader { get => itemsHeader; set => SetProperty(ref itemsHeader, value); }
    public string DrivesHeader { get => drivesHeader; set => SetProperty(ref drivesHeader, value); }
    public string SelectSafeText { get => selectSafeText; set => SetProperty(ref selectSafeText, value); }
    public string SelectAllText { get => selectAllText; set => SetProperty(ref selectAllText, value); }
    public string ClearText { get => clearText; set => SetProperty(ref clearText, value); }
    public string ScanText { get => scanText; set => SetProperty(ref scanText, value); }
    public string CleanText { get => cleanText; set => SetProperty(ref cleanText, value); }
    public string OneClickText { get => oneClickText; set => SetProperty(ref oneClickText, value); }
    public string CancelText { get => cancelText; set => SetProperty(ref cancelText, value); }

    public bool IsProgressVisible
    {
        get => isProgressVisible;
        private set => SetProperty(ref isProgressVisible, value);
    }

    public bool IsProgressIndeterminate
    {
        get => isProgressIndeterminate;
        private set => SetProperty(ref isProgressIndeterminate, value);
    }

    public double ProgressValue
    {
        get => progressValue;
        private set => SetProperty(ref progressValue, value);
    }

    public string ProgressText
    {
        get => progressText;
        private set => SetProperty(ref progressText, value);
    }

    public string ProgressPercentText
    {
        get => progressPercentText;
        private set => SetProperty(ref progressPercentText, value);
    }

    private static string UiStringsOf(string key)
    {
        return UiStringsBridge.Get(key);
    }

    public string TitleOf(string itemId)
    {
        var item = services.Manifest.FindItem(itemId);
        if (item is null)
        {
            return itemId;
        }

        return UiStringsBridge.TryGet(item.TitleKey) ?? itemId;
    }

    /// <summary>
    /// Rebuilds the drive and item rows, honouring the manifest and current settings.
    /// Called on page load and after language changes.
    /// </summary>
    public void Reset()
    {
        foreach (var oldRow in Items)
        {
            oldRow.PropertyChanged -= OnItemRowPropertyChanged;
        }

        var rows = new List<DriveRow>();
        var platform = platformFactory();
        foreach (var letter in DriveLetters.All)
        {
            var drive = platform.GetDrive(letter);
            if (drive is not null && drive.TotalBytes > 0)
            {
                rows.Add(new DriveRow(new DriveScanInfo(drive.Letter, drive.TotalBytes, drive.FreeBytes, true, drive.VolumeLabel)));
            }
        }

        Drives = rows;

        var itemRows = new List<CleanItemRow>();
        foreach (var item in services.Manifest.Items)
        {
            var row = new CleanItemRow(item);
            row.PropertyChanged += OnItemRowPropertyChanged;
            itemRows.Add(row);
        }

        Items = itemRows;

        foreach (var row in Items)
        {
            row.IsSelected = row.Item.DefaultSelected;
        }

        HideProgress();
        StatusText = UiStringsOf("Cleaner.Status.Idle");
        ScanSummaryText = "";
        UpdateSelectedTotal();
    }

    public string[] SelectedDrives()
    {
        return Drives.Where(d => d.IsSelected).Select(d => d.Letter).ToArray();
    }

    public string[] SelectedItemIds()
    {
        return Items.Where(i => i.IsSelected).Select(i => i.Id).ToArray();
    }

    public void SelectSafe()
    {
        foreach (var row in Items)
        {
            row.IsSelected = !row.RequiresAdmin && row.Item.Risk == CleanupRisk.Safe;
        }
    }

    public void SelectAll()
    {
        foreach (var row in Items)
        {
            row.IsSelected = true;
        }
    }

    public void ClearSelection()
    {
        foreach (var row in Items)
        {
            row.IsSelected = false;
        }
    }

    public void UpdateSelectedTotal()
    {
        var selected = Items.Where(i => i.IsSelected).ToList();
        if (selected.Count > 0 && selected.Any(i => i.Scan is null))
        {
            // Nothing has been scanned for at least one selected row yet, so any number
            // would be an incomplete estimate. Showing "0 B" here is what issue #1
            // reported; use an explicit not-scanned-yet caption instead.
            SelectedTotalText = UiStringsBridge.Get("Cleaner.SelectedTotalUnscanned");
            CleanText = UiStringsBridge.Get("Cleaner.CleanButtonUnscanned");
            return;
        }

        var total = selected.Where(i => i.Scan is { Status: ScanItemStatus.Completed })
            .Sum(i => i.Scan!.ReclaimableBytes);
        SelectedTotalText = UiStringsBridge.Format("Cleaner.SelectedTotal", UiStringsBridge.Bytes(total));
        CleanText = UiStringsBridge.Format("Cleaner.CleanButton", UiStringsBridge.Bytes(total));
    }

    private void OnItemRowPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CleanItemRow.IsSelected))
        {
            UpdateSelectedTotal();
        }
    }

    /// <summary>
    /// Runs the scan for the current selection. Returns false when the selection is
    /// invalid (no drives or no items); the status line explains why.
    /// </summary>
    public bool Scan(IPlatform platform)
    {
        var drives = SelectedDrives();
        var itemIds = SelectedItemIds();
        if (drives.Length == 0)
        {
            StatusText = UiStringsOf("Cleaner.Status.NoDrives");
            return false;
        }

        if (itemIds.Length == 0)
        {
            StatusText = UiStringsOf("Cleaner.Status.NoItems");
            return false;
        }

        CancelOperations();
        scanCts = new CancellationTokenSource();
        var token = scanCts.Token;
        var initialScanText = UiStringsBridge.Format("Cleaner.Status.Scanning", 1, itemIds.Length, TitleOf(itemIds[0]));
        var generation = BeginProgress(initialScanText, indeterminate: true);
        StatusText = initialScanText;

        var scanner = new CleanupScanner(services.Manifest, platform);
        var capturedDrives = drives;
        var capturedItems = itemIds;
        var progress = new Progress<ScanProgress>(p =>
        {
            // ScanProgress.ItemIndex is 1-based; completed items are already done, the
            // one being scanned is still in progress.
            var completed = p.Completed ? p.ItemIndex : p.ItemIndex - 1;
            var percent = p.ItemCount > 0 ? completed * 100.0 / p.ItemCount : 0;
            var text = UiStringsBridge.Format("Cleaner.Status.Scanning", p.ItemIndex, p.ItemCount, TitleOf(p.ItemId));
            ReportProgress(generation, text, percent);
            StatusText = text;
        });

        var request = new ScanRequest(capturedDrives, capturedItems, services.Settings.CustomCleanupFolders);

        // ScanAsync/ CleanAsync already run their work on a thread-pool thread, so we
        // await them on the UI thread: the continuations must return to the dispatcher
        // to touch bound properties (a Task.Run here would resume on a pool thread).
        _ = RunScanAsync(scanner, request, progress, token, generation);
        return true;
    }

    private async Task RunScanAsync(CleanupScanner scanner, ScanRequest request, IProgress<ScanProgress> progress, CancellationToken token, int generation)
    {
        ScanResult? result = null;
        try
        {
            result = await scanner.ScanAsync(request, progress, token);
            ApplyScan(result);
        }
        catch (OperationCanceledException)
        {
            StatusText = UiStringsOf("Cleaner.Status.Cancelled");
        }
        catch (Exception ex)
        {
            StatusText = UiStringsBridge.Format("Cleaner.Status.Failed", ex.Message);
        }
        finally
        {
            EndProgress(generation);
        }

        // Raised after EndProgress so a one-click continuation starts its clean into a
        // progress panel this scan is finished with.
        if (result is not null)
        {
            ScanCompleted?.Invoke(result);
        }
    }

    public event Action<ScanResult>? ScanCompleted;

    private void ApplyScan(ScanResult result)
    {
        foreach (var row in Items)
        {
            var match = result.Items.FirstOrDefault(i => string.Equals(i.ItemId, row.Id, StringComparison.Ordinal));
            row.Scan = match;
        }

        ScanSummaryText = UiStringsBridge.Format("Cleaner.ScanSummary", UiStringsBridge.Bytes(result.TotalReclaimableBytes), result.TotalFileCount.ToString("N0"));
        StatusText = UiStringsBridge.Format("Cleaner.Status.ScanDone", UiStringsBridge.Bytes(result.TotalReclaimableBytes), result.TotalFileCount.ToString("N0"));
        UpdateSelectedTotal();
    }

    /// <summary>
    /// Runs the clean for the current selection. Restore point, confirmation and history
    /// are handled by the page; this only runs the deletion.
    /// </summary>
    public bool Clean(IPlatform platform)
    {
        var drives = SelectedDrives();
        var itemIds = SelectedItemIds();
        if (drives.Length == 0)
        {
            StatusText = UiStringsOf("Cleaner.Status.NoDrives");
            return false;
        }

        if (itemIds.Length == 0)
        {
            StatusText = UiStringsOf("Cleaner.Status.NoItems");
            return false;
        }

        CancelOperations();
        cleanCts = new CancellationTokenSource();
        var token = cleanCts.Token;
        var initialCleanText = UiStringsBridge.Format("Cleaner.Status.Cleaning", 1, itemIds.Length, TitleOf(itemIds[0]));
        var generation = BeginProgress(initialCleanText, indeterminate: true);
        StatusText = initialCleanText;

        var cleaner = new CleanupCleaner(services.Manifest, platform);
        var capturedDrives = drives;
        var capturedItems = itemIds;
        var progress = new Progress<CleanProgress>(p =>
        {
            // CleanProgress.ItemIndex is 1-based.
            var completed = p.Completed ? p.ItemIndex : p.ItemIndex - 1;
            var percent = p.ItemCount > 0 ? completed * 100.0 / p.ItemCount : 0;
            var text = UiStringsBridge.Format("Cleaner.Status.Cleaning", p.ItemIndex, p.ItemCount, TitleOf(p.ItemId));
            ReportProgress(generation, text, percent);
            StatusText = text;
        });

        var request = new CleanRequest(capturedDrives, capturedItems, services.Settings.CustomCleanupFolders);

        // Same UI-thread continuation rule as RunScanAsync: CleanAsync already offloads
        // the deletion work, so awaiting it directly keeps ApplyClean on the dispatcher.
        _ = RunCleanAsync(cleaner, request, progress, token, generation);
        return true;
    }

    private async Task RunCleanAsync(CleanupCleaner cleaner, CleanRequest request, IProgress<CleanProgress> progress, CancellationToken token, int generation)
    {
        try
        {
            var result = await cleaner.CleanAsync(request, progress, token);
            ApplyClean(result);
        }
        catch (OperationCanceledException)
        {
            StatusText = UiStringsOf("Cleaner.Status.CleanCancelled");
        }
        catch (Exception ex)
        {
            StatusText = UiStringsBridge.Format("Cleaner.Status.Failed", ex.Message);
        }
        finally
        {
            EndProgress(generation);
        }
    }

    public event Action<CleanResult>? CleanCompleted;

    public void ApplyClean(CleanResult result)
    {
        foreach (var row in Items)
        {
            var match = result.Items.FirstOrDefault(i => string.Equals(i.ItemId, row.Id, StringComparison.Ordinal));
            row.Clean = match;
            if (match is not null && row.Scan is not null && row.Scan.Status == ScanItemStatus.Completed)
            {
                row.Scan = new ScanItemResult(row.Id, Math.Max(0, row.Scan.ReclaimableBytes - match.BytesCleaned), Math.Max(0, row.Scan.FileCount - match.FilesCleaned), row.Scan.Status, row.Scan.Notes);
            }
        }

        ScanSummaryText = UiStringsBridge.Format("Cleaner.ScanSummary", UiStringsBridge.Bytes(result.TotalBytesCleaned), result.TotalFilesCleaned.ToString("N0"));
        StatusText = UiStringsBridge.Format("Cleaner.Status.CleanDone", UiStringsBridge.Bytes(result.TotalBytesCleaned), result.TotalFilesCleaned.ToString("N0"));
        UpdateSelectedTotal();
        CleanCompleted?.Invoke(result);
    }

    /// <summary>
    /// Starts a progress session and returns its generation token. Reports from an
    /// older generation are ignored, so a stale scan/clean callback can never overwrite
    /// the progress of the operation that replaced it.
    /// </summary>
    public int BeginProgress(string text, bool indeterminate)
    {
        progressGeneration++;
        IsBusy = true;
        IsProgressIndeterminate = indeterminate;
        ProgressValue = 0;
        ProgressText = text;
        ProgressPercentText = indeterminate ? "" : "0%";
        IsProgressVisible = true;
        return progressGeneration;
    }

    /// <summary>
    /// Updates the progress session identified by <paramref name="generation"/>.
    /// </summary>
    public void ReportProgress(int generation, string text, double value, bool indeterminate = false)
    {
        if (generation != progressGeneration)
        {
            return;
        }

        var clamped = Math.Max(0, Math.Min(100, value));
        IsProgressIndeterminate = indeterminate;
        ProgressValue = clamped;
        ProgressText = text;
        ProgressPercentText = indeterminate
            ? ""
            : Math.Round(clamped).ToString(CultureInfo.InvariantCulture) + "%";
    }

    /// <summary>
    /// Ends the progress session identified by <paramref name="generation"/>; a stale
    /// session never hides the progress of a newer operation.
    /// </summary>
    public void EndProgress(int generation)
    {
        if (generation != progressGeneration)
        {
            return;
        }

        HideProgress();
        IsBusy = false;
    }

    private void HideProgress()
    {
        progressGeneration++;
        IsProgressVisible = false;
        IsProgressIndeterminate = false;
        ProgressValue = 0;
        ProgressText = "";
        ProgressPercentText = "";
    }

    public void CancelOperations()
    {
        scanCts?.Cancel();
        cleanCts?.Cancel();
    }

    /// <summary>
    /// Re-applies localized text after a language change; the app restarts anyway, but
    /// texts can refresh while pages are visible.
    /// </summary>
    public void RefreshTexts()
    {
        foreach (var row in Items)
        {
            row.RefreshText();
        }

        foreach (var drive in Drives)
        {
            drive.OnPropertyChanged(nameof(DriveRow.CapacityText));
            drive.OnPropertyChanged(nameof(DriveRow.DisplayText));
            drive.OnPropertyChanged(nameof(DriveRow.DriveName));
        }

        StatusText = UiStringsOf("Cleaner.Status.Idle");
        CancelText = UiStringsOf("Cleaner.CancelButton");
        UpdateSelectedTotal();
    }
}

/// <summary>
/// Drive letters considered for the drive list.
/// </summary>
public static class DriveLetters
{
    public static readonly string[] All =
    {
        "A", "B", "C", "D", "E", "F", "G", "H", "I", "J", "K", "L", "M",
        "N", "O", "P", "Q", "R", "S", "T", "U", "V", "W", "X", "Y", "Z",
    };
}
