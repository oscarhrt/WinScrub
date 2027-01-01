using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Threading;
using Microsoft.Win32.SafeHandles;
using WinScrub.Core.Platform;
using WinScrub.Core.Safety;

namespace WinScrub.Core.Cleaning;

/// <summary>
/// Accumulates per-item cleanup counters, notes and file records.
/// </summary>
internal sealed class CleanAccumulator
{
    public CleanAccumulator(string itemId)
    {
        ItemId = itemId ?? throw new ArgumentNullException(nameof(itemId));
    }

    public string ItemId { get; }
    public long BytesCleaned { get; internal set; }
    public long FilesCleaned { get; internal set; }
    public long FilesSkipped { get; internal set; }
    public long FilesFailed { get; internal set; }
    public int LocationsAttempted { get; internal set; }
    public int LocationsMissing { get; internal set; }
    public int LocationsSkippedByDrive { get; internal set; }
    public int LocationsInvalid { get; internal set; }
    public int AccessDeniedDirs { get; internal set; }
    public int InUseOrAccessDeniedFiles { get; internal set; }
    public int SafetySkippedFiles { get; internal set; }
    public bool HadError { get; internal set; }
    public bool LocatorMissingNoted { get; internal set; }
    public List<string> ExtraNotes { get; } = new();
    public List<CleanFileRecord> Files { get; } = new();

    public void MarkLocationAttempted()
    {
        LocationsAttempted++;
    }

    public void MarkLocationMissing()
    {
        LocationsMissing++;
    }

    public void MarkLocationSkippedByDrive()
    {
        LocationsSkippedByDrive++;
    }

    public void MarkLocationInvalid()
    {
        LocationsInvalid++;
    }

    public void MarkAccessDeniedDir()
    {
        AccessDeniedDirs++;
    }

    public void MarkInUseOrAccessDeniedFile()
    {
        FilesSkipped++;
        InUseOrAccessDeniedFiles++;
    }

    public void MarkSafetySkippedFile()
    {
        FilesSkipped++;
        SafetySkippedFiles++;
    }

    public void MarkFileFailed()
    {
        FilesFailed++;
    }

    public void MarkFileCleaned(long bytes)
    {
        BytesCleaned += bytes;
        FilesCleaned++;
    }

    public void MarkError()
    {
        HadError = true;
    }

    public void AddNote(string note)
    {
        ExtraNotes.Add(note);
    }

    public IReadOnlyList<string> BuildNotes()
    {
        var notes = new List<string>();

        if (LocationsMissing > 0)
        {
            notes.Add($"{LocationsMissing} location(s) not found.");
        }

        if (LocationsSkippedByDrive > 0)
        {
            notes.Add($"{LocationsSkippedByDrive} location(s) skipped because their drive is not selected.");
        }

        if (LocationsInvalid > 0)
        {
            notes.Add($"{LocationsInvalid} location(s) could not be resolved (invalid path).");
        }

        if (AccessDeniedDirs > 0)
        {
            notes.Add($"{AccessDeniedDirs} directory(ies) could not be accessed.");
        }

        if (InUseOrAccessDeniedFiles > 0)
        {
            notes.Add($"{InUseOrAccessDeniedFiles} file(s) in use or access denied.");
        }

        if (SafetySkippedFiles > 0)
        {
            notes.Add($"{SafetySkippedFiles} file(s) skipped (hard link, reparse point or outside the allowed root).");
        }

        if (FilesFailed > 0)
        {
            notes.Add($"{FilesFailed} file(s) failed to delete.");
        }

        notes.AddRange(ExtraNotes);

        return notes;
    }

    public CleanItemResult ToResult(CleanItemStatus status)
    {
        return new CleanItemResult(
            ItemId,
            BytesCleaned,
            FilesCleaned,
            FilesSkipped,
            FilesFailed,
            status,
            BuildNotes(),
            Files.ToArray());
    }
}

/// <summary>
/// Deletes files and directories for cleanup items while enforcing the safety rules:
/// containment within the item's allowed root, reparse point and hard link skipping,
/// in-use skipping and cross-item path deduplication.
/// </summary>
internal sealed class CleanDeletionEngine
{
    private readonly IPlatform _platform;
    private readonly IReadOnlyList<string> _selectedDrives;
    private readonly Dictionary<string, string> _claimedPaths;
    private readonly CancellationToken _cancellationToken;

    public CleanDeletionEngine(
        IPlatform platform,
        IReadOnlyList<string> selectedDrives,
        Dictionary<string, string> claimedPaths,
        CancellationToken cancellationToken)
    {
        _platform = platform ?? throw new ArgumentNullException(nameof(platform));
        _selectedDrives = selectedDrives ?? throw new ArgumentNullException(nameof(selectedDrives));
        _claimedPaths = claimedPaths ?? throw new ArgumentNullException(nameof(claimedPaths));
        _cancellationToken = cancellationToken;
    }

    /// <summary>
    /// Cleans one resolved location that may be a file or a directory. Missing locations
    /// are counted when <paramref name="markMissing"/> is true.
    /// </summary>
    public void DeleteLocation(
        CleanAccumulator acc,
        string root,
        bool recursive,
        IReadOnlyList<string> patterns,
        IReadOnlyList<string> excludes,
        bool deleteRoot,
        bool markMissing)
    {
        _cancellationToken.ThrowIfCancellationRequested();

        // Re-validate the declared root at runtime before touching the filesystem.
        if (!ValidatePath(acc, root, root, out var normalizedRoot))
        {
            return;
        }

        if (File.Exists(normalizedRoot))
        {
            DeleteSingleFile(acc, normalizedRoot, patterns, excludes, normalizedRoot);
            return;
        }

        if (Directory.Exists(normalizedRoot))
        {
            DeleteDirectory(acc, normalizedRoot, recursive || deleteRoot, patterns, excludes, normalizedRoot, deleteRoot);
            return;
        }

        if (markMissing)
        {
            acc.MarkLocationMissing();
        }
    }

    /// <summary>
    /// Deletes one file that matched the location's patterns and was not excluded.
    /// </summary>
    public void DeleteSingleFile(
        CleanAccumulator acc,
        string filePath,
        IReadOnlyList<string> patterns,
        IReadOnlyList<string> excludes,
        string allowedRoot)
    {
        _cancellationToken.ThrowIfCancellationRequested();

        var fileName = Path.GetFileName(filePath);
        if (patterns.Count > 0 && !Wildcard.MatchesAny(patterns, fileName))
        {
            return;
        }

        if (excludes.Count > 0 && Wildcard.MatchesAny(excludes, fileName))
        {
            return;
        }

        DeleteFileCore(acc, filePath, allowedRoot);
    }

    /// <summary>
    /// Deletes matching files beneath a directory. When <paramref name="deleteRoot"/> is
    /// true, empty subdirectories are removed bottom-up and the root directory itself is
    /// removed last; failures to remove directories only produce notes.
    /// </summary>
    public void DeleteDirectory(
        CleanAccumulator acc,
        string directory,
        bool recursive,
        IReadOnlyList<string> patterns,
        IReadOnlyList<string> excludes,
        string allowedRoot,
        bool deleteRoot)
    {
        var stack = new Stack<string>();
        stack.Push(directory);
        var visitedDirectories = new List<string>();

        while (stack.Count > 0)
        {
            _cancellationToken.ThrowIfCancellationRequested();

            var currentDir = stack.Pop();
            if (!ValidatePath(acc, allowedRoot, currentDir, out var safeCurrentDir))
            {
                continue;
            }

            currentDir = safeCurrentDir;

            string[] entries;
            try
            {
                entries = Directory.GetFileSystemEntries(currentDir);
            }
            catch (Exception ex) when (IsAccessError(ex))
            {
                acc.MarkAccessDeniedDir();
                continue;
            }

            visitedDirectories.Add(currentDir);

            foreach (var entry in entries)
            {
                _cancellationToken.ThrowIfCancellationRequested();

                FileAttributes attrs;
                try
                {
                    attrs = File.GetAttributes(entry);
                }
                catch (Exception ex) when (IsAccessError(ex))
                {
                    acc.MarkAccessDeniedDir();
                    continue;
                }

                if (attrs.HasFlag(FileAttributes.ReparsePoint))
                {
                    acc.MarkSafetySkippedFile();
                    acc.Files.Add(new CleanFileRecord(
                        NormalizeOrRaw(entry),
                        0,
                        CleanFileStatus.Skipped,
                        attrs.HasFlag(FileAttributes.Directory)
                            ? "Reparse point directory."
                            : "Reparse point."));
                    continue;
                }

                if (attrs.HasFlag(FileAttributes.Directory))
                {
                    if (recursive)
                    {
                        stack.Push(entry);
                    }

                    continue;
                }

                var fileName = Path.GetFileName(entry);
                if (patterns.Count > 0 && !Wildcard.MatchesAny(patterns, fileName))
                {
                    continue;
                }

                if (excludes.Count > 0 && Wildcard.MatchesAny(excludes, fileName))
                {
                    continue;
                }

                DeleteFileCore(acc, entry, allowedRoot);
            }
        }

        if (!deleteRoot)
        {
            return;
        }

        // visitedDirectories[0] is the root because it was pushed first and popped first.
        for (var i = visitedDirectories.Count - 1; i >= 1; i--)
        {
            if (PathGuard.Check(allowedRoot, visitedDirectories[i], out var normalizedDir) != PathGuard.PathCheckResult.Safe)
            {
                continue;
            }

            try
            {
                Directory.Delete(normalizedDir, false);
            }
            catch (Exception ex) when (!(ex is OperationCanceledException))
            {
                // Removing empty subdirectories is best effort; failures are ignored.
            }
        }

        if (PathGuard.Check(allowedRoot, directory, out var normalizedDirectory) != PathGuard.PathCheckResult.Safe)
        {
            return;
        }

        try
        {
            Directory.Delete(normalizedDirectory, false);
        }
        catch (Exception ex) when (!(ex is OperationCanceledException))
        {
            acc.AddNote($"Could not remove directory: {directory} ({ex.Message})");
        }
    }

    private void DeleteFileCore(CleanAccumulator acc, string filePath, string allowedRoot)
    {
        if (!ValidatePath(acc, allowedRoot, filePath, out var normalized))
        {
            return;
        }

        FileAttributes attrs;
        try
        {
            attrs = File.GetAttributes(normalized);
        }
        catch (Exception ex) when (IsAccessError(ex))
        {
            acc.MarkInUseOrAccessDeniedFile();
            acc.Files.Add(new CleanFileRecord(normalized, 0, CleanFileStatus.Skipped, ex.Message));
            return;
        }

        if (attrs.HasFlag(FileAttributes.ReparsePoint))
        {
            acc.MarkSafetySkippedFile();
            acc.Files.Add(new CleanFileRecord(normalized, 0, CleanFileStatus.Skipped, "Reparse point."));
            return;
        }

        // Cross-item deduplication: the first item that reaches a path owns it.
        if (_claimedPaths.ContainsKey(normalized))
        {
            return;
        }

        _claimedPaths[normalized] = acc.ItemId;

        long length;
        try
        {
            length = new FileInfo(normalized).Length;
        }
        catch (Exception ex) when (IsAccessError(ex))
        {
            acc.MarkInUseOrAccessDeniedFile();
            acc.Files.Add(new CleanFileRecord(normalized, 0, CleanFileStatus.Skipped, ex.Message));
            return;
        }

        if (IsHardLink(normalized))
        {
            acc.MarkSafetySkippedFile();
            acc.Files.Add(new CleanFileRecord(normalized, length, CleanFileStatus.Skipped, "Hard-linked file."));
            return;
        }

        try
        {
            File.Delete(normalized);
            acc.MarkFileCleaned(length);
            acc.Files.Add(new CleanFileRecord(normalized, length, CleanFileStatus.Deleted));
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            acc.MarkInUseOrAccessDeniedFile();
            acc.Files.Add(new CleanFileRecord(normalized, length, CleanFileStatus.Skipped, ex.Message));
        }
        catch (Exception ex)
        {
            acc.MarkFileFailed();
            acc.Files.Add(new CleanFileRecord(normalized, length, CleanFileStatus.Failed, ex.Message));
        }
    }

    private static bool ValidatePath(CleanAccumulator acc, string allowedRoot, string candidate, out string normalized)
    {
        var result = PathGuard.Check(allowedRoot, candidate, out normalized);
        if (result == PathGuard.PathCheckResult.Safe)
        {
            return true;
        }

        acc.MarkSafetySkippedFile();
        var reason = result switch
        {
            PathGuard.PathCheckResult.Invalid => "Invalid path.",
            PathGuard.PathCheckResult.OutsideRoot => "Path is outside the allowed root.",
            _ => "Reparse point.",
        };
        acc.Files.Add(new CleanFileRecord(normalized, 0, CleanFileStatus.Skipped, reason));
        return false;
    }

    private static string NormalizeOrRaw(string path)
    {
        try
        {
            return PathSafety.NormalizeFullPath(path);
        }
        catch (Exception ex) when (ex is ArgumentException or ArgumentNullException)
        {
            return path;
        }
    }

    private static bool IsAccessError(Exception ex)
    {
        return ex is UnauthorizedAccessException or IOException or SecurityException;
    }

    /// <summary>
    /// Determines if a file has more than one hard link.
    /// </summary>
    private static bool IsHardLink(string filePath)
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            return false;
        }

        try
        {
            var handle = CreateFileW(
                filePath,
                0,
                0x00000001 | 0x00000002 | 0x00000004,
                IntPtr.Zero,
                3,
                0x02000000,
                IntPtr.Zero);

            if (handle.IsInvalid)
            {
                return false;
            }

            using (handle)
            {
                if (GetFileInformationByHandle(handle, out var info))
                {
                    return info.nNumberOfLinks > 1;
                }
            }
        }
        catch
        {
            // If we cannot determine the link count, do not skip the file.
        }

        return false;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, BestFitMapping = false)]
    private static extern SafeFileHandle CreateFileW(
        string lpFileName,
        uint dwDesiredAccess,
        uint dwShareMode,
        IntPtr lpSecurityAttributes,
        uint dwCreationDisposition,
        uint dwFlagsAndAttributes,
        IntPtr hTemplateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle hFile, out BY_HANDLE_FILE_INFORMATION lpFileInformation);

    [StructLayout(LayoutKind.Sequential)]
    private struct BY_HANDLE_FILE_INFORMATION
    {
        public uint dwFileAttributes;
        public FILETIME ftCreationTime;
        public FILETIME ftLastAccessTime;
        public FILETIME ftLastWriteTime;
        public uint dwVolumeSerialNumber;
        public uint nFileSizeHigh;
        public uint nFileSizeLow;
        public uint nNumberOfLinks;
        public uint nFileIndexHigh;
        public uint nFileIndexLow;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FILETIME
    {
        public uint dwLowDateTime;
        public uint dwHighDateTime;
    }
}
