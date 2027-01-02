using System;
using System.Collections.Generic;
using System.Globalization;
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
/// Dialogs the cleaner page shows around a cleaning run; implemented by the window
/// layer so the view model stays testable.
/// </summary>
public interface ICleanerDialogs
{
    /// <summary>
    /// Asks the user to confirm cleaning the given items. Returns true when confirmed.
    /// </summary>
    bool ConfirmClean(IReadOnlyList<CleanItemRow> selectedItems, string[] drives, long estimatedBytes);

    /// <summary>
    /// Asks whether to continue after a restore-point failure. Returns true to continue.
    /// </summary>
    bool ConfirmContinueWithoutRestorePoint(string message);

    /// <summary>
    /// Shows the summary window after a run. Returns true when the user chose to view
    /// file details.
    /// </summary>
    bool ShowSummary(CleanResult result, IReadOnlyList<CleanItemRow> rows, bool isOneClick, string[] drives);
}

/// <summary>
/// One scheduled worker describing the pending clean run; see <see cref="PendingClean"/>.
/// </summary>
public sealed class PendingClean
{
    public PendingClean(bool isOneClick, string[] drives, string[] itemIds)
    {
        IsOneClick = isOneClick;
        Drives = drives;
        ItemIds = itemIds;
    }

    public bool IsOneClick { get; }

    public string[] Drives { get; }

    public string[] ItemIds { get; }
}

/// <summary>
/// Coordinates the full cleaning flow: scan, confirm, restore point, clean, history.
/// </summary>
public sealed class CleaningFlow
{
    private readonly GuiAppServices services;
    private readonly Func<IPlatform> platformFactory;
    private readonly ICleanerDialogs dialogs;
    private readonly CleanerViewModel viewModel;

    public CleaningFlow(GuiAppServices services, Func<IPlatform> platformFactory, ICleanerDialogs dialogs, CleanerViewModel viewModel)
    {
        this.services = services;
        this.platformFactory = platformFactory;
        this.dialogs = dialogs;
        this.viewModel = viewModel;
    }

    /// <summary>
    /// Runs a scan followed by confirm + clean when <paramref name="scanThenClean"/> is
    /// true (one-click mode); otherwise only the scan runs and the user presses Clean.
    /// </summary>
    public void Start(bool scanThenClean)
    {
        if (!viewModel.CanStart)
        {
            return;
        }

        var platform = platformFactory();
        viewModel.IsOneClick = scanThenClean;
        var started = viewModel.Scan(platform);
        if (!started)
        {
            return;
        }

        if (!scanThenClean)
        {
            return;
        }

        void Handler(ScanResult result)
        {
            viewModel.ScanCompleted -= Handler;
            RunCleanAfterScan(platform, result);
        }

        viewModel.ScanCompleted += Handler;
    }

    /// <summary>
    /// Cleans the current selection after a manual scan finished.
    /// </summary>
    public void CleanNow()
    {
        if (!viewModel.CanStart)
        {
            return;
        }

        var platform = platformFactory();
        var selectedItems = SelectedRows();
        if (selectedItems.Count == 0)
        {
            return;
        }

        // The confirm dialog must show a real reclaimable size. When nothing has been
        // scanned yet (row.Scan is null), scan first and then clean, instead of showing
        // a misleading "0 B" estimate.
        if (!HasScanData(selectedItems))
        {
            ScanThenClean(platform);
            return;
        }

        var drives = viewModel.SelectedDrives();
        var estimated = EstimatedBytes(selectedItems);
        if (!dialogs.ConfirmClean(selectedItems, drives, estimated))
        {
            return;
        }

        RunClean(platform, new PendingClean(viewModel.IsOneClick, drives, viewModel.SelectedItemIds()), viewModel.CleanCancellationToken);
    }

    private void ScanThenClean(IPlatform platform)
    {
        // Standard clean pressed before any scan: scan the current selection, then clean
        // with a real estimate. Do not flip IsOneClick: the user asked for a standard clean.
        viewModel.IsOneClick = false;
        var started = viewModel.Scan(platform);
        if (!started)
        {
            return;
        }

        void Handler(ScanResult result)
        {
            viewModel.ScanCompleted -= Handler;
            RunCleanAfterScan(platform, result);
        }

        viewModel.ScanCompleted += Handler;
    }

    private static bool HasScanData(IReadOnlyList<CleanItemRow> rows)
    {
        foreach (var row in rows)
        {
            // Skipped/Failed rows legitimately contribute 0 B, but a row that was never
            // scanned (Scan == null) would be silently undercounted, so re-scan instead.
            if (row.Scan is null)
            {
                return false;
            }
        }

        return true;
    }

    private void RunCleanAfterScan(IPlatform platform, ScanResult scan)
    {
        if (scan.TotalReclaimableBytes <= 0 && scan.TotalFileCount <= 0)
        {
            viewModel.StatusText = UiStringsBridge.Get("Cleaner.Status.ScanDone");
            return;
        }

        var selectedItems = SelectedRows();
        if (selectedItems.Count == 0)
        {
            return;
        }

        var drives = viewModel.SelectedDrives();
        if (!dialogs.ConfirmClean(selectedItems, drives, scan.TotalReclaimableBytes))
        {
            return;
        }

        RunClean(platform, new PendingClean(viewModel.IsOneClick, drives, viewModel.SelectedItemIds()), viewModel.CleanCancellationToken);
    }

    private async void RunClean(IPlatform platform, PendingClean pending, CancellationToken cancellationToken)
    {
        var generation = viewModel.BeginProgress(
            UiStringsBridge.Get("Cleaner.Status.RestorePoint"), indeterminate: true);
        viewModel.StatusText = UiStringsBridge.Get("Cleaner.Status.RestorePoint");
        try
        {
            // Off the UI thread: the progress panel must stay responsive/animated while
            // the restore point is being created.
            var restorePoint = await Task.Run(() => TryCreateRestorePoint(), cancellationToken);
            if (restorePoint.Attempted && !restorePoint.Succeeded)
            {
                if (!dialogs.ConfirmContinueWithoutRestorePoint(restorePoint.Message))
                {
                    viewModel.StatusText = UiStringsBridge.Get("Cleaner.Status.Cancelled");
                    return;
                }
            }

            var cleaner = new CleanupCleaner(services.Manifest, platform);
            var request = new CleanRequest(pending.Drives, pending.ItemIds, services.Settings.CustomCleanupFolders);
            var progress = new Progress<CleanProgress>(p =>
            {
                // CleanProgress.ItemIndex is 1-based.
                var completed = p.Completed ? p.ItemIndex : p.ItemIndex - 1;
                var percent = p.ItemCount > 0 ? completed * 100.0 / p.ItemCount : 0;
                var text = UiStringsBridge.Format(
                    "Cleaner.Status.Cleaning", p.ItemIndex, p.ItemCount, viewModel.TitleOf(p.ItemId));
                viewModel.ReportProgress(generation, text, percent);
                viewModel.StatusText = text;
            });

            var initialText = pending.ItemIds.Length > 0
                ? UiStringsBridge.Format(
                    "Cleaner.Status.Cleaning", 1, pending.ItemIds.Length, viewModel.TitleOf(pending.ItemIds[0]))
                : UiStringsBridge.Get("Cleaner.Status.RestorePoint");
            viewModel.ReportProgress(generation, initialText, 0, indeterminate: true);
            viewModel.StatusText = initialText;

            // Do NOT use ConfigureAwait(false) here: the continuation appends to history
            // and opens the summary window, which must run on the WPF dispatcher thread.
            // CleanAsync already offloads the actual deletion work to a worker thread.
            var result = await cleaner.CleanAsync(request, progress, cancellationToken);
            viewModel.EndProgress(generation);
            viewModel.ApplyClean(result);
            var runId = Guid.NewGuid().ToString("N");
            var record = BuildHistoryRecord(runId, pending.IsOneClick ? "oneClick" : "standard", platform.IsAdministrator, restorePoint, result);
            services.HistoryStore.Append(record);
            if (services.Settings.HistoryRetentionDays > 0)
            {
                services.HistoryStore.Prune(services.Settings.HistoryRetentionDays, DateTime.UtcNow);
            }

            dialogs.ShowSummary(result, viewModel.Items, pending.IsOneClick, pending.Drives);
        }
        catch (OperationCanceledException)
        {
            viewModel.EndProgress(generation);
            viewModel.StatusText = UiStringsBridge.Get("Cleaner.Status.CleanCancelled");
        }
        catch (Exception ex)
        {
            viewModel.StatusText = UiStringsBridge.Format("Cleaner.Status.Failed", ex.Message);
        }
        finally
        {
            viewModel.EndProgress(generation);
        }
    }

    private RestorePointHistory TryCreateRestorePoint()
    {
        var history = new RestorePointHistory
        {
            Attempted = true,
            Succeeded = false,
            Message = "",
        };

        try
        {
            var result = services.RestorePointService.TryCreate("WinScrub cleaning run");
            history.Succeeded = result.Succeeded;
            history.Message = result.Message ?? "";
        }
        catch (Exception ex)
        {
            history.Message = ex.Message;
        }

        return history;
    }

    private static long EstimatedBytes(IReadOnlyList<CleanItemRow> rows)
    {
        long total = 0;
        foreach (var row in rows)
        {
            if (row.Scan is { Status: ScanItemStatus.Completed })
            {
                total += row.Scan.ReclaimableBytes;
            }
        }

        return total;
    }

    private IReadOnlyList<CleanItemRow> SelectedRows()
    {
        var rows = new List<CleanItemRow>();
        foreach (var row in viewModel.Items)
        {
            if (row.IsSelected)
            {
                rows.Add(row);
            }
        }

        return rows;
    }

    /// <summary>
    /// Maps a clean result into a history record (mirrors the CLI).
    /// </summary>
    public static CleanHistoryRecord BuildHistoryRecord(
        string runId, string mode, bool elevated, RestorePointHistory restorePoint, CleanResult result)
    {
        var record = new CleanHistoryRecord
        {
            RunId = runId,
            TimestampUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture),
            Mode = mode,
            Elevated = elevated,
            RestorePoint = restorePoint,
            Bytes = result.TotalBytesCleaned,
            Files = result.TotalFilesCleaned,
            Succeeded = result.TotalFilesCleaned,
            Skipped = result.TotalFilesSkipped,
            Failed = result.TotalFilesFailed,
        };

        var items = new List<CleanHistoryItem>();
        foreach (var item in result.Items)
        {
            var titleKey = "Item." + item.ItemId + ".Title";
            items.Add(new CleanHistoryItem
            {
                Id = item.ItemId,
                Title = UiStringsBridge.TryGet(titleKey) ?? item.ItemId,
                Bytes = item.BytesCleaned,
                FilesCleaned = item.FilesCleaned,
                FilesSkipped = item.FilesSkipped,
                FilesFailed = item.FilesFailed,
                Status = item.Status.ToString(),
                Notes = new List<string>(item.Notes),
            });
        }

        record.Items = items;

        var files = new List<CleanHistoryFile>();
        foreach (var item in result.Items)
        {
            if (item.Files is null)
            {
                continue;
            }

            foreach (var file in item.Files)
            {
                files.Add(new CleanHistoryFile
                {
                    Path = file.Path,
                    Bytes = file.Bytes,
                    Status = file.Status.ToString().ToLowerInvariant(),
                    Reason = file.Reason,
                });
            }
        }

        record.FileEntries = files;
        return record;
    }
}
