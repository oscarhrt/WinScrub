using WinScrub.Linux.Core.Manifest;

namespace WinScrub.Linux.Core.Engine;

public static class ItemStatuses
{
    public const string Ok = "ok";
    public const string RequiresRoot = "requires-root";
    public const string Error = "error";
}

public static class FileStatuses
{
    public const string Deleted = "deleted";
    public const string WouldDelete = "would-delete";
    public const string Skipped = "skipped";
    public const string Failed = "failed";
}

/// <summary>One file handled (or skipped) during a clean run, recorded in history.</summary>
public sealed record FileResult(string Path, long Bytes, string Status, string Reason);

public sealed record ScanItemResult(
    string ItemId,
    string Title,
    RiskLevel Risk,
    bool RequiresAdmin,
    long ReclaimableBytes,
    int FileCount,
    string Status,
    string? Note);

public sealed record ScanResult(
    DateTimeOffset Timestamp,
    bool IsRoot,
    IReadOnlyList<ScanItemResult> Items,
    long TotalReclaimableBytes,
    int TotalFileCount);

public sealed record CleanItemResult(
    string ItemId,
    string Title,
    RiskLevel Risk,
    bool RequiresAdmin,
    long BytesCleaned,
    int FilesCleaned,
    int FilesSkipped,
    int FilesFailed,
    string Status,
    string? Note,
    IReadOnlyList<FileResult> Files);

public sealed record CleanResult(
    string RunId,
    DateTimeOffset Timestamp,
    bool DryRun,
    bool IsRoot,
    IReadOnlyList<CleanItemResult> Items,
    long TotalBytesCleaned,
    int TotalFilesCleaned,
    int TotalFilesSkipped,
    int TotalFilesFailed);

public sealed record SelectionOptions(bool SafeOnly, bool All, IReadOnlyList<string> ItemIds);
