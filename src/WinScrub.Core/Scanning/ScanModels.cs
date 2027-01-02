using System;
using System.Collections.Generic;
using WinScrub.Core.Platform;
using WinScrub.Core.Safety;

namespace WinScrub.Core.Scanning;

/// <summary>
/// Status of a single item scan.
/// </summary>
public enum ScanItemStatus
{
    /// <summary>
    /// Scan completed (may have zero bytes and notes).
    /// </summary>
    Completed,

    /// <summary>
    /// Item was not scanned because it requires administrator rights,
    /// the required drive is not selected, or a locator was not found.
    /// </summary>
    Skipped,

    /// <summary>
    /// Scan failed due to an unexpected error (e.g. external process failure).
    /// </summary>
    Failed,
}

/// <summary>
/// Request parameters for a cleanup scan.
/// </summary>
public sealed class ScanRequest
{
    /// <summary>
    /// Creates a scan request.
    /// </summary>
    /// <param name="drives">Selected drive letters (e.g. "C", "D"). Must not be empty.</param>
    /// <param name="itemIds">Manifest item ids to scan. Must not be empty.</param>
    /// <param name="customFolders">Optional user-defined folders to scan as a synthetic "custom-folders" item.</param>
    /// <exception cref="ArgumentNullException"><paramref name="drives"/> or <paramref name="itemIds"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="drives"/> is empty, contains invalid drive designators, or <paramref name="itemIds"/> is empty.</exception>
    public ScanRequest(IReadOnlyList<string> drives, IReadOnlyList<string> itemIds, IReadOnlyList<string>? customFolders = null)
    {
        if (drives is null)
        {
            throw new ArgumentNullException(nameof(drives));
        }
        if (itemIds is null)
        {
            throw new ArgumentNullException(nameof(itemIds));
        }
        if (drives.Count == 0)
        {
            throw new ArgumentException("At least one drive must be selected.", nameof(drives));
        }
        if (itemIds.Count == 0)
        {
            throw new ArgumentException("At least one item id must be provided.", nameof(itemIds));
        }

        // Normalize and deduplicate drives preserving order
        var seenDrives = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var normalizedDrives = new List<string>();
        foreach (var drive in drives)
        {
            var norm = PathSafety.NormalizeDrive(drive);
            if (seenDrives.Add(norm))
            {
                normalizedDrives.Add(norm);
            }
        }

        Drives = normalizedDrives;
        ItemIds = new List<string>(itemIds);
        CustomFolders = customFolders ?? new List<string>();
    }

    /// <summary>
    /// Selected drive letters in uppercase single-letter form (e.g. "C").
    /// </summary>
    public IReadOnlyList<string> Drives { get; }

    /// <summary>
    /// Manifest item ids to scan.
    /// </summary>
    public IReadOnlyList<string> ItemIds { get; }

    /// <summary>
    /// Optional user-defined folders to scan as a synthetic item.
    /// </summary>
    public IReadOnlyList<string> CustomFolders { get; }
}

/// <summary>
/// Progress reported during a scan.
/// </summary>
public sealed class ScanProgress
{
    /// <summary>
    /// Creates a progress report.
    /// </summary>
    /// <param name="itemIndex">1-based index of the current item among all items being scanned.</param>
    /// <param name="itemCount">Total number of items being scanned.</param>
    /// <param name="itemId">Id of the current item.</param>
    /// <param name="completed">True when the item has finished scanning; false when starting.</param>
    public ScanProgress(int itemIndex, int itemCount, string itemId, bool completed)
    {
        ItemIndex = itemIndex;
        ItemCount = itemCount;
        ItemId = itemId ?? throw new ArgumentNullException(nameof(itemId));
        Completed = completed;
    }

    /// <summary>
    /// 1-based index of the current item among all items being scanned.
    /// </summary>
    public int ItemIndex { get; }

    /// <summary>
    /// Total number of items being scanned.
    /// </summary>
    public int ItemCount { get; }

    /// <summary>
    /// Id of the current item.
    /// </summary>
    public string ItemId { get; }

    /// <summary>
    /// True when the item has finished scanning; false when starting.
    /// </summary>
    public bool Completed { get; }
}

/// <summary>
/// Result of scanning a single cleanup item.
/// </summary>
public sealed class ScanItemResult
{
    /// <summary>
    /// Creates a scan item result.
    /// </summary>
    /// <param name="itemId">Manifest item id or "custom-folders".</param>
    /// <param name="reclaimableBytes">Total reclaimable bytes.</param>
    /// <param name="fileCount">Total file count.</param>
    /// <param name="status">Scan status.</param>
    /// <param name="notes">Human-readable notes about the scan (may be empty).</param>
    public ScanItemResult(string itemId, long reclaimableBytes, long fileCount, ScanItemStatus status, IReadOnlyList<string> notes)
    {
        ItemId = itemId ?? throw new ArgumentNullException(nameof(itemId));
        ReclaimableBytes = reclaimableBytes;
        FileCount = fileCount;
        Status = status;
        Notes = notes ?? throw new ArgumentNullException(nameof(notes));
    }

    /// <summary>
    /// Manifest item id, or "custom-folders" for the synthetic item.
    /// </summary>
    public string ItemId { get; }

    /// <summary>
    /// Total reclaimable bytes for this item.
    /// </summary>
    public long ReclaimableBytes { get; }

    /// <summary>
    /// Total file count for this item.
    /// </summary>
    public long FileCount { get; }

    /// <summary>
    /// Scan status.
    /// </summary>
    public ScanItemStatus Status { get; }

    /// <summary>
    /// Human-readable notes about the scan (may be empty).
    /// </summary>
    public IReadOnlyList<string> Notes { get; }
}

/// <summary>
/// Result of a full cleanup scan.
/// </summary>
public sealed class ScanResult
{
    /// <summary>
    /// Creates a scan result.
    /// </summary>
    /// <param name="items">Per-item results in manifest order (custom-folders last if present).</param>
    /// <param name="drives">Drive information for the selected drives.</param>
    public ScanResult(IReadOnlyList<ScanItemResult> items, IReadOnlyList<DriveScanInfo> drives)
    {
        Items = items ?? throw new ArgumentNullException(nameof(items));
        Drives = drives ?? throw new ArgumentNullException(nameof(drives));

        long totalBytes = 0;
        long totalFiles = 0;
        foreach (var item in Items)
        {
            totalBytes += item.ReclaimableBytes;
            totalFiles += item.FileCount;
        }
        TotalReclaimableBytes = totalBytes;
        TotalFileCount = totalFiles;
    }

    /// <summary>
    /// Per-item results in manifest order (custom-folders last if present).
    /// </summary>
    public IReadOnlyList<ScanItemResult> Items { get; }

    /// <summary>
    /// Total reclaimable bytes across all items.
    /// </summary>
    public long TotalReclaimableBytes { get; }

    /// <summary>
    /// Total file count across all items.
    /// </summary>
    public long TotalFileCount { get; }

    /// <summary>
    /// Drive information for the selected drives.
    /// </summary>
    public IReadOnlyList<DriveScanInfo> Drives { get; }
}

/// <summary>
/// Drive information for a scanned drive.
/// </summary>
public sealed class DriveScanInfo
{
    /// <summary>
    /// Creates drive scan info.
    /// </summary>
    /// <param name="letter">Drive letter (e.g. "C").</param>
    /// <param name="totalBytes">Total bytes, or 0 if unavailable.</param>
    /// <param name="freeBytes">Free bytes, or 0 if unavailable.</param>
    /// <param name="available">True when the drive exists and is ready.</param>
    /// <param name="volumeLabel">Volume label (e.g. "Windows"), or null when unknown.</param>
    public DriveScanInfo(string letter, long totalBytes, long freeBytes, bool available, string? volumeLabel = null)
    {
        Letter = letter ?? throw new ArgumentNullException(nameof(letter));
        TotalBytes = totalBytes;
        FreeBytes = freeBytes;
        Available = available;
        VolumeLabel = volumeLabel;
    }

    /// <summary>
    /// Drive letter (e.g. "C").
    /// </summary>
    public string Letter { get; }

    /// <summary>
    /// Total bytes, or 0 if unavailable.
    /// </summary>
    public long TotalBytes { get; }

    /// <summary>
    /// Free bytes, or 0 if unavailable.
    /// </summary>
    public long FreeBytes { get; }

    /// <summary>
    /// True when the drive exists and is ready.
    /// </summary>
    public bool Available { get; }

    /// <summary>
    /// Volume label (e.g. "Windows"), or null when unknown.
    /// </summary>
    public string? VolumeLabel { get; }
}
