using System;
using System.Threading;

namespace WinScrub.Core.Platform;

/// <summary>
/// Operating-system services the cleanup engine depends on. A fake implementation can be
/// supplied in tests so that scanning and cleaning never touch the real machine.
/// </summary>
public interface IPlatform
{
    string? GetEnvironmentVariable(string name);

    bool IsAdministrator { get; }

    bool IsWindows { get; }

    /// <summary>
    /// Resolves an optional path locator such as <c>steam</c> to its root folder, or null
    /// when the application is not installed.
    /// </summary>
    string? ResolveLocator(string locator);

    /// <summary>
    /// Returns the capacity and free space of a drive, or null when the drive does not
    /// exist or is not ready.
    /// </summary>
    DriveSpace? GetDrive(string driveLetter);

    /// <summary>
    /// Queries the amount of data in the Windows Recycle Bin for one drive root
    /// (for example <c>C:\</c>).
    /// </summary>
    RecycleBinState QueryRecycleBin(string driveRoot);

    /// <summary>
    /// Empties the Windows Recycle Bin for one drive root (for example <c>C:\</c>)
    /// without confirmation, progress UI or sound.
    /// </summary>
    RecycleBinEmptyResult EmptyRecycleBin(string driveRoot);

    /// <summary>
    /// Runs an external process and captures its output. Throws
    /// <see cref="OperationCanceledException"/> when cancelled.
    /// </summary>
    ProcessResult RunProcess(string fileName, string arguments, TimeSpan timeout, CancellationToken cancellationToken);
}

/// <summary>
/// Capacity and free space of one drive.
/// </summary>
public sealed class DriveSpace
{
    public DriveSpace(string letter, long totalBytes, long freeBytes, string? volumeLabel = null)
    {
        Letter = letter ?? throw new ArgumentNullException(nameof(letter));
        TotalBytes = totalBytes;
        FreeBytes = freeBytes;
        VolumeLabel = volumeLabel;
    }

    public string Letter { get; }

    public long TotalBytes { get; }

    public long FreeBytes { get; }

    /// <summary>
    /// Volume label (e.g. "Windows"), or null/empty when the drive has none.
    /// </summary>
    public string? VolumeLabel { get; }
}

/// <summary>
/// Outcome of a Recycle Bin query.
/// </summary>
public sealed class RecycleBinState
{
    private RecycleBinState(bool succeeded, long sizeBytes, long itemCount, string? error)
    {
        Succeeded = succeeded;
        SizeBytes = sizeBytes;
        ItemCount = itemCount;
        Error = error;
    }

    public static RecycleBinState Success(long sizeBytes, long itemCount)
    {
        return new RecycleBinState(true, sizeBytes, itemCount, null);
    }

    public static RecycleBinState Failure(string error)
    {
        return new RecycleBinState(false, 0, 0, error);
    }

    public bool Succeeded { get; }

    public long SizeBytes { get; }

    public long ItemCount { get; }

    public string? Error { get; }
}

/// <summary>
/// Outcome of emptying the Recycle Bin for one drive.
/// </summary>
public sealed class RecycleBinEmptyResult
{
    private RecycleBinEmptyResult(bool succeeded, string? error, bool noRecycleBin = false)
    {
        Succeeded = succeeded;
        Error = error;
        NoRecycleBin = noRecycleBin;
    }

    public static RecycleBinEmptyResult Success()
    {
        return new RecycleBinEmptyResult(true, null);
    }

    public static RecycleBinEmptyResult Failure(string error, bool noRecycleBin = false)
    {
        return new RecycleBinEmptyResult(false, error ?? throw new ArgumentNullException(nameof(error)), noRecycleBin);
    }

    public bool Succeeded { get; }

    public string? Error { get; }

    /// <summary>
    /// True when the drive has no Recycle Bin at all (for example a SUBST or
    /// RAM drive). Nothing was deleted, nothing was lost: the outcome is a
    /// note, not a failure.
    /// </summary>
    public bool NoRecycleBin { get; }
}

/// <summary>
/// Outcome of an external process run.
/// </summary>
public sealed class ProcessResult
{
    public ProcessResult(bool started, int exitCode, string output, string error, bool timedOut = false)
    {
        Started = started;
        ExitCode = exitCode;
        Output = output ?? string.Empty;
        Error = error ?? string.Empty;
        TimedOut = timedOut;
    }

    public bool Started { get; }

    public int ExitCode { get; }

    public string Output { get; }

    public string Error { get; }

    public bool TimedOut { get; }

    public bool Succeeded => Started && !TimedOut && ExitCode == 0;
}
