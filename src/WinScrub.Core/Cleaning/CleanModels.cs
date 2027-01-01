using System;
using System.Collections.Generic;
using WinScrub.Core.Safety;

namespace WinScrub.Core.Cleaning;

/// <summary>
/// Status of a single cleanup item.
/// </summary>
public enum CleanItemStatus
{
    /// <summary>
    /// The item was processed (it may have cleaned zero files and still carry notes).
    /// </summary>
    Completed,

    /// <summary>
    /// The item was not cleaned because it requires administrator rights, its
    /// locations are not on the selected drives, a locator was not found, or the
    /// handler is driven by the request rather than the manifest.
    /// </summary>
    Skipped,

    /// <summary>
    /// The item failed as a whole (for example an external process failure or an
    /// unsupported handler).
    /// </summary>
    Failed,
}

/// <summary>
/// Outcome of handling a single file.
/// </summary>
public enum CleanFileStatus
{
    /// <summary>
    /// The file was deleted.
    /// </summary>
    Deleted,

    /// <summary>
    /// The file was left untouched (in use, access denied, hard-linked, reparse point
    /// or outside the allowed root).
    /// </summary>
    Skipped,

    /// <summary>
    /// Deleting the file failed with an unexpected error.
    /// </summary>
    Failed,
}

/// <summary>
/// One file handled during a cleanup run.
/// </summary>
public sealed class CleanFileRecord
{
    /// <summary>
    /// Creates a file record.
    /// </summary>
    /// <param name="path">Full path of the file.</param>
    /// <param name="bytes">Size of the file in bytes at the time it was handled.</param>
    /// <param name="status">Outcome for the file.</param>
    /// <param name="reason">Optional explanation for a skipped or failed file.</param>
    public CleanFileRecord(string path, long bytes, CleanFileStatus status, string? reason = null)
    {
        Path = path ?? throw new ArgumentNullException(nameof(path));
        Bytes = bytes;
        Status = status;
        Reason = reason;
    }

    /// <summary>
    /// Full path of the file.
    /// </summary>
    public string Path { get; }

    /// <summary>
    /// Size of the file in bytes at the time it was handled.
    /// </summary>
    public long Bytes { get; }

    /// <summary>
    /// Outcome for the file.
    /// </summary>
    public CleanFileStatus Status { get; }

    /// <summary>
    /// Optional explanation for a skipped or failed file.
    /// </summary>
    public string? Reason { get; }
}

/// <summary>
/// Request parameters for a cleanup run.
/// </summary>
public sealed class CleanRequest
{
    /// <summary>
    /// Creates a cleanup request. Drives are normalized to uppercase single letters
    /// and deduplicated preserving order; at least one drive and one item id are
    /// required.
    /// </summary>
    /// <param name="drives">Selected drive letters (e.g. "C", "D").</param>
    /// <param name="itemIds">Manifest item ids to clean.</param>
    /// <param name="customFolders">Optional user-defined folders cleaned as a synthetic "custom-folders" item.</param>
    /// <exception cref="ArgumentNullException"><paramref name="drives"/> or <paramref name="itemIds"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="drives"/> is empty or contains an invalid drive designator, or <paramref name="itemIds"/> is empty.</exception>
    public CleanRequest(IReadOnlyList<string> drives, IReadOnlyList<string> itemIds, IReadOnlyList<string>? customFolders = null)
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
    /// Manifest item ids to clean.
    /// </summary>
    public IReadOnlyList<string> ItemIds { get; }

    /// <summary>
    /// Optional user-defined folders cleaned as a synthetic item.
    /// </summary>
    public IReadOnlyList<string> CustomFolders { get; }
}

/// <summary>
/// Progress reported during a cleanup run.
/// </summary>
public sealed class CleanProgress
{
    /// <summary>
    /// Creates a progress report.
    /// </summary>
    /// <param name="itemIndex">1-based index of the current item among all items being cleaned.</param>
    /// <param name="itemCount">Total number of items being cleaned.</param>
    /// <param name="itemId">Id of the current item.</param>
    /// <param name="completed">True when the item has finished; false when starting.</param>
    public CleanProgress(int itemIndex, int itemCount, string itemId, bool completed)
    {
        ItemIndex = itemIndex;
        ItemCount = itemCount;
        ItemId = itemId ?? throw new ArgumentNullException(nameof(itemId));
        Completed = completed;
    }

    /// <summary>
    /// 1-based index of the current item among all items being cleaned.
    /// </summary>
    public int ItemIndex { get; }

    /// <summary>
    /// Total number of items being cleaned.
    /// </summary>
    public int ItemCount { get; }

    /// <summary>
    /// Id of the current item.
    /// </summary>
    public string ItemId { get; }

    /// <summary>
    /// True when the item has finished; false when starting.
    /// </summary>
    public bool Completed { get; }
}

/// <summary>
/// Result of cleaning a single item.
/// </summary>
public sealed class CleanItemResult
{
    /// <summary>
    /// Creates a cleanup item result.
    /// </summary>
    /// <param name="itemId">Manifest item id or "custom-folders".</param>
    /// <param name="bytesCleaned">Bytes deleted by this item.</param>
    /// <param name="filesCleaned">Files deleted by this item.</param>
    /// <param name="filesSkipped">Files left untouched because they were in use, access denied, hard-linked or reparse points.</param>
    /// <param name="filesFailed">Files whose deletion failed with an unexpected exception.</param>
    /// <param name="status">Item status.</param>
    /// <param name="notes">Human-readable notes (may be empty).</param>
    public CleanItemResult(string itemId, long bytesCleaned, long filesCleaned, long filesSkipped, long filesFailed, CleanItemStatus status, IReadOnlyList<string> notes)
        : this(itemId, bytesCleaned, filesCleaned, filesSkipped, filesFailed, status, notes, Array.Empty<CleanFileRecord>())
    {
    }

    /// <summary>
    /// Creates a cleanup item result with per-file details.
    /// </summary>
    /// <param name="itemId">Manifest item id or "custom-folders".</param>
    /// <param name="bytesCleaned">Bytes deleted by this item.</param>
    /// <param name="filesCleaned">Files deleted by this item.</param>
    /// <param name="filesSkipped">Files left untouched because they were in use, access denied, hard-linked or reparse points.</param>
    /// <param name="filesFailed">Files whose deletion failed with an unexpected exception.</param>
    /// <param name="status">Item status.</param>
    /// <param name="notes">Human-readable notes (may be empty).</param>
    /// <param name="files">Per-file details for this item (may be empty).</param>
    public CleanItemResult(string itemId, long bytesCleaned, long filesCleaned, long filesSkipped, long filesFailed, CleanItemStatus status, IReadOnlyList<string> notes, IReadOnlyList<CleanFileRecord> files)
    {
        ItemId = itemId ?? throw new ArgumentNullException(nameof(itemId));
        BytesCleaned = bytesCleaned;
        FilesCleaned = filesCleaned;
        FilesSkipped = filesSkipped;
        FilesFailed = filesFailed;
        Status = status;
        Notes = notes ?? throw new ArgumentNullException(nameof(notes));
        Files = files ?? throw new ArgumentNullException(nameof(files));
    }

    /// <summary>
    /// Manifest item id, or "custom-folders" for the synthetic item.
    /// </summary>
    public string ItemId { get; }

    /// <summary>
    /// Bytes deleted by this item.
    /// </summary>
    public long BytesCleaned { get; }

    /// <summary>
    /// Files deleted by this item.
    /// </summary>
    public long FilesCleaned { get; }

    /// <summary>
    /// Files left untouched because they were in use, access denied, hard-linked or reparse points.
    /// </summary>
    public long FilesSkipped { get; }

    /// <summary>
    /// Files whose deletion failed with an unexpected exception.
    /// </summary>
    public long FilesFailed { get; }

    /// <summary>
    /// Item status.
    /// </summary>
    public CleanItemStatus Status { get; }

    /// <summary>
    /// Human-readable notes (may be empty).
    /// </summary>
    public IReadOnlyList<string> Notes { get; }

    /// <summary>
    /// Per-file details for this item (may be empty).
    /// </summary>
    public IReadOnlyList<CleanFileRecord> Files { get; }
}

/// <summary>
/// Result of a full cleanup run.
/// </summary>
public sealed class CleanResult
{
    /// <summary>
    /// Creates a cleanup result and aggregates the per-item counters.
    /// </summary>
    /// <param name="items">Per-item results in manifest order ("custom-folders" last if present).</param>
    public CleanResult(IReadOnlyList<CleanItemResult> items)
    {
        Items = items ?? throw new ArgumentNullException(nameof(items));

        long totalBytes = 0;
        long totalFiles = 0;
        long totalSkipped = 0;
        long totalFailed = 0;
        foreach (var item in Items)
        {
            totalBytes += item.BytesCleaned;
            totalFiles += item.FilesCleaned;
            totalSkipped += item.FilesSkipped;
            totalFailed += item.FilesFailed;
        }

        TotalBytesCleaned = totalBytes;
        TotalFilesCleaned = totalFiles;
        TotalFilesSkipped = totalSkipped;
        TotalFilesFailed = totalFailed;
    }

    /// <summary>
    /// Per-item results in manifest order ("custom-folders" last if present).
    /// </summary>
    public IReadOnlyList<CleanItemResult> Items { get; }

    /// <summary>
    /// Total bytes cleaned across all items.
    /// </summary>
    public long TotalBytesCleaned { get; }

    /// <summary>
    /// Total files cleaned across all items.
    /// </summary>
    public long TotalFilesCleaned { get; }

    /// <summary>
    /// Total files skipped across all items.
    /// </summary>
    public long TotalFilesSkipped { get; }

    /// <summary>
    /// Total files that failed to delete across all items.
    /// </summary>
    public long TotalFilesFailed { get; }
}
