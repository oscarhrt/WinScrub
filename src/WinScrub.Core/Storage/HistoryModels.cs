using System.Collections.Generic;

namespace WinScrub.Core.Storage;

/// <summary>
/// One file handled during a clean run.
/// </summary>
public sealed class CleanHistoryFile
{
    /// <summary>
    /// Full path of the file.
    /// </summary>
    public string Path { get; set; } = "";

    /// <summary>
    /// Size of the file in bytes.
    /// </summary>
    public long Bytes { get; set; }

    /// <summary>
    /// Outcome: <c>deleted</c>, <c>skipped</c> or <c>failed</c>.
    /// </summary>
    public string Status { get; set; } = "deleted";

    /// <summary>
    /// Optional explanation for a skipped or failed file.
    /// </summary>
    public string? Reason { get; set; }
}

/// <summary>
/// One cleanup item (software or category) covered by a clean run.
/// </summary>
public sealed class CleanHistoryItem
{
    /// <summary>
    /// Manifest item id.
    /// </summary>
    public string Id { get; set; } = "";

    /// <summary>
    /// Display name of the software or category.
    /// </summary>
    public string Title { get; set; } = "";

    /// <summary>
    /// Bytes cleaned for this item.
    /// </summary>
    public long Bytes { get; set; }

    /// <summary>
    /// Number of files cleaned for this item.
    /// </summary>
    public long FilesCleaned { get; set; }

    /// <summary>
    /// Number of files skipped for this item.
    /// </summary>
    public long FilesSkipped { get; set; }

    /// <summary>
    /// Number of files that failed for this item.
    /// </summary>
    public long FilesFailed { get; set; }

    /// <summary>
    /// Item outcome, for example <c>Completed</c>, <c>Skipped</c> or <c>Failed</c>.
    /// </summary>
    public string Status { get; set; } = "Completed";

    /// <summary>
    /// Additional notes recorded for this item.
    /// </summary>
    public List<string> Notes { get; set; } = new List<string>();
}

/// <summary>
/// Outcome of the restore point attempt that preceded a clean run.
/// </summary>
public sealed class RestorePointHistory
{
    /// <summary>
    /// Whether a restore point was attempted.
    /// </summary>
    public bool Attempted { get; set; }

    /// <summary>
    /// Whether the attempt succeeded.
    /// </summary>
    public bool Succeeded { get; set; }

    /// <summary>
    /// Message returned by the restore point service.
    /// </summary>
    public string Message { get; set; } = "";
}

/// <summary>
/// One complete clean run, stored as a single JSON line in <c>history.jsonl</c>.
/// </summary>
public sealed class CleanHistoryRecord
{
    /// <summary>
    /// Unique id of the run.
    /// </summary>
    public string RunId { get; set; } = "";

    /// <summary>
    /// UTC timestamp of the run in ISO 8601 round-trip format.
    /// </summary>
    public string TimestampUtc { get; set; } = "";

    /// <summary>
    /// Cleaning mode: <c>standard</c> or <c>oneClick</c>.
    /// </summary>
    public string Mode { get; set; } = "standard";

    /// <summary>
    /// Whether the run was elevated.
    /// </summary>
    public bool Elevated { get; set; }

    /// <summary>
    /// Restore point outcome for the run.
    /// </summary>
    public RestorePointHistory RestorePoint { get; set; } = new RestorePointHistory();

    /// <summary>
    /// Total bytes cleaned.
    /// </summary>
    public long Bytes { get; set; }

    /// <summary>
    /// Total number of files handled.
    /// </summary>
    public long Files { get; set; }

    /// <summary>
    /// Number of files cleaned successfully.
    /// </summary>
    public long Succeeded { get; set; }

    /// <summary>
    /// Number of files skipped.
    /// </summary>
    public long Skipped { get; set; }

    /// <summary>
    /// Number of files that failed.
    /// </summary>
    public long Failed { get; set; }

    /// <summary>
    /// Per-item summary of the run.
    /// </summary>
    public List<CleanHistoryItem> Items { get; set; } = new List<CleanHistoryItem>();

    /// <summary>
    /// Per-file details of the run.
    /// </summary>
    public List<CleanHistoryFile> FileEntries { get; set; } = new List<CleanHistoryFile>();
}
