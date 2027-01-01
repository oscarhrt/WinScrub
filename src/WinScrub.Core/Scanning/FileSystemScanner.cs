using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security;
using System.Threading;
using Microsoft.Win32.SafeHandles;
using WinScrub.Core.Manifest;
using WinScrub.Core.Platform;
using WinScrub.Core.Safety;

namespace WinScrub.Core.Scanning;

/// <summary>
/// Encapsulates per-item accumulation during a scan.
/// </summary>
internal sealed class ItemAccumulator
{
    public string ItemId { get; }
    public long Bytes { get; internal set; }
    public long Files { get; internal set; }
    public int LocationsAttempted { get; internal set; }
    public int LocationsMissing { get; internal set; }
    public int LocationsSkippedByDrive { get; internal set; }
    public int LocationsInvalid { get; internal set; }
    public int AccessDeniedDirs { get; internal set; }
    public int ReparsePointsSkipped { get; internal set; }
    public int HardLinksSkipped { get; internal set; }
    public int ExcludedFiles { get; internal set; }
    public int DuplicateFiles { get; internal set; }
    public long DuplicateBytes { get; internal set; }
    public HashSet<string> DuplicateOwners { get; } = new(StringComparer.Ordinal);
    public bool HadError { get; internal set; }
    public List<string> ExtraNotes { get; } = new();
    public bool LocatorMissingNoted { get; set; }

    public ItemAccumulator(string itemId)
    {
        ItemId = itemId ?? throw new ArgumentNullException(nameof(itemId));
    }

    public void AddBytes(long length)
    {
        Bytes += length;
    }

    public void IncrementFiles()
    {
        Files++;
    }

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

    public void MarkAccessDenied()
    {
        AccessDeniedDirs++;
    }

    public void MarkReparsePoint()
    {
        ReparsePointsSkipped++;
    }

    public void MarkHardLink()
    {
        HardLinksSkipped++;
    }

    public void MarkExcluded()
    {
        ExcludedFiles++;
    }

    public void MarkDuplicate(long length, string ownerId)
    {
        DuplicateFiles++;
        DuplicateBytes += length;
        DuplicateOwners.Add(ownerId);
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

        if (ReparsePointsSkipped > 0)
        {
            notes.Add($"{ReparsePointsSkipped} reparse point(s) skipped.");
        }

        if (HardLinksSkipped > 0)
        {
            notes.Add($"{HardLinksSkipped} hard-linked file(s) skipped.");
        }

        if (DuplicateFiles > 0)
        {
            var owners = string.Join(", ", DuplicateOwners);
            notes.Add($"{DuplicateFiles} file(s) ({DuplicateBytes} bytes) already counted in earlier items: {owners}.");
        }

        notes.AddRange(ExtraNotes);

        return notes;
    }
}

/// <summary>
/// Scans the file system for cleanup items.
/// </summary>
internal sealed class FileSystemScanner
{
    private readonly IPlatform _platform;
    private readonly IReadOnlyList<string> _selectedDrives;
    private readonly Dictionary<string, string> _claimedPaths;
    private readonly CancellationToken _cancellationToken;

    public FileSystemScanner(IPlatform platform, IReadOnlyList<string> selectedDrives, Dictionary<string, string> claimedPaths, CancellationToken cancellationToken)
    {
        _platform = platform ?? throw new ArgumentNullException(nameof(platform));
        _selectedDrives = selectedDrives ?? throw new ArgumentNullException(nameof(selectedDrives));
        _claimedPaths = claimedPaths ?? throw new ArgumentNullException(nameof(claimedPaths));
        _cancellationToken = cancellationToken;
    }

    /// <summary>
    /// Scans a files handler item.
    /// </summary>
    public ItemAccumulator ScanFilesItem(CleanupItem item)
    {
        var acc = new ItemAccumulator(item.Id);
        var parameters = (FilesParameters)item.Parameters;

        string? locatorRoot = null;
        if (parameters.Locator is not null)
        {
            locatorRoot = _platform.ResolveLocator(parameters.Locator);
            if (locatorRoot is null)
            {
                acc.AddNote($"Locator '{parameters.Locator}' was not found; no locations scanned.");
                acc.LocatorMissingNoted = true;
                return acc;
            }
            locatorRoot = PathSafety.NormalizeFullPath(locatorRoot);
        }

        foreach (var location in parameters.Locations)
        {
            _cancellationToken.ThrowIfCancellationRequested();

            string root;
            if (locatorRoot is not null)
            {
                root = Path.Combine(locatorRoot, location.Path);
            }
            else
            {
                var expanded = PathTemplate.Expand(location.Path, _platform.GetEnvironmentVariable);
                if (expanded.IndexOf('%') >= 0)
                {
                    acc.MarkLocationInvalid();
                    acc.AddNote($"Unresolved path template: {location.Path}");
                    continue;
                }

                try
                {
                    root = PathSafety.NormalizeFullPath(expanded);
                }
                catch (Exception ex) when (ex is ArgumentException or ArgumentNullException)
                {
                    acc.MarkLocationInvalid();
                    acc.AddNote($"Invalid path: {location.Path} ({ex.Message})");
                    continue;
                }
            }

            var driveLetter = PathSafety.GetDriveLetter(root);
            if (driveLetter is null || !_selectedDrives.Any(d => string.Equals(d, driveLetter, StringComparison.OrdinalIgnoreCase)))
            {
                acc.MarkLocationSkippedByDrive();
                continue;
            }

            acc.MarkLocationAttempted();

            try
            {
                if (File.Exists(root))
                {
                    ScanSingleFile(acc, root, location.Patterns, location.ExcludePatterns);
                }
                else if (Directory.Exists(root))
                {
                    bool effectiveRecursive = location.Recursive || location.DeleteRoot;
                    ScanDirectory(acc, root, effectiveRecursive, location.Patterns, location.ExcludePatterns);
                }
                else
                {
                    acc.MarkLocationMissing();
                }
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or SecurityException)
            {
                acc.MarkAccessDenied();
            }
        }

        return acc;
    }

    /// <summary>
    /// Scans a custom folders item.
    /// </summary>
    public ItemAccumulator ScanCustomFolders(IReadOnlyList<string> folders)
    {
        var acc = new ItemAccumulator("custom-folders");

        foreach (var folder in folders)
        {
            _cancellationToken.ThrowIfCancellationRequested();

            string root;
            try
            {
                root = PathSafety.NormalizeFullPath(folder);
            }
            catch (Exception ex) when (ex is ArgumentException or ArgumentNullException)
            {
                acc.MarkLocationInvalid();
                acc.AddNote($"Invalid custom folder path: {folder} ({ex.Message})");
                continue;
            }

            var driveLetter = PathSafety.GetDriveLetter(root);
            if (driveLetter is null || !_selectedDrives.Any(d => string.Equals(d, driveLetter, StringComparison.OrdinalIgnoreCase)))
            {
                acc.MarkLocationSkippedByDrive();
                continue;
            }

            acc.MarkLocationAttempted();

            try
            {
                if (Directory.Exists(root))
                {
                    ScanDirectory(acc, root, true, Array.Empty<string>(), Array.Empty<string>());
                }
                else if (File.Exists(root))
                {
                    ScanSingleFile(acc, root, Array.Empty<string>(), Array.Empty<string>());
                }
                else
                {
                    acc.MarkLocationMissing();
                }
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or SecurityException)
            {
                acc.MarkAccessDenied();
            }
        }

        return acc;
    }

    /// <summary>
    /// Scans a browser cache item.
    /// </summary>
    public ItemAccumulator ScanBrowserCacheItem(CleanupItem item)
    {
        var acc = new ItemAccumulator(item.Id);
        var parameters = (BrowserCacheParameters)item.Parameters;
        var locations = BrowserCacheLocator.GetLocations(parameters, _platform);

        foreach (var loc in locations)
        {
            _cancellationToken.ThrowIfCancellationRequested();

            var driveLetter = PathSafety.GetDriveLetter(loc.Path);
            if (driveLetter is null || !_selectedDrives.Any(d => string.Equals(d, driveLetter, StringComparison.OrdinalIgnoreCase)))
            {
                acc.MarkLocationSkippedByDrive();
                continue;
            }

            acc.MarkLocationAttempted();

            try
            {
                if (File.Exists(loc.Path))
                {
                    ScanSingleFile(acc, loc.Path, loc.Patterns, loc.Excludes);
                }
                else if (Directory.Exists(loc.Path))
                {
                    ScanDirectory(acc, loc.Path, loc.Recursive, loc.Patterns, loc.Excludes);
                }
                else
                {
                    // Browser locations that don't exist are normal (browser not installed)
                    // Don't count as missing to avoid noise
                }
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or SecurityException)
            {
                acc.MarkAccessDenied();
            }
        }

        return acc;
    }

    internal void ScanDirectory(ItemAccumulator acc, string directory, bool recursive, IReadOnlyList<string> patterns, IReadOnlyList<string> excludes)
    {
        var stack = new Stack<string>();
        stack.Push(directory);

        while (stack.Count > 0)
        {
            _cancellationToken.ThrowIfCancellationRequested();

            var currentDir = stack.Pop();

            IEnumerable<string> entries;
            try
            {
                entries = Directory.EnumerateFileSystemEntries(currentDir);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or SecurityException or DirectoryNotFoundException)
            {
                acc.MarkAccessDenied();
                continue;
            }

            foreach (var entry in entries)
            {
                _cancellationToken.ThrowIfCancellationRequested();

                FileAttributes attrs;
                try
                {
                    attrs = File.GetAttributes(entry);
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or SecurityException or FileNotFoundException)
                {
                    acc.MarkAccessDenied();
                    continue;
                }

                if (attrs.HasFlag(FileAttributes.ReparsePoint))
                {
                    acc.MarkReparsePoint();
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

                // It's a file
                var fileName = Path.GetFileName(entry);
                if (patterns.Count > 0 && !Wildcard.MatchesAny(patterns, fileName))
                {
                    continue;
                }

                if (excludes.Count > 0 && Wildcard.MatchesAny(excludes, fileName))
                {
                    acc.MarkExcluded();
                    continue;
                }

                long length;
                try
                {
                    var fi = new FileInfo(entry);
                    length = fi.Length;
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or SecurityException or FileNotFoundException)
                {
                    acc.MarkAccessDenied();
                    continue;
                }

                // Hard link detection
                if (IsHardLink(entry))
                {
                    acc.MarkHardLink();
                    continue;
                }

                // Dedupe check
                var normalized = PathSafety.NormalizeFullPath(entry);
                if (_claimedPaths.TryGetValue(normalized, out var owner))
                {
                    if (!string.Equals(owner, acc.ItemId, StringComparison.Ordinal))
                    {
                        acc.MarkDuplicate(length, owner);
                    }
                    continue;
                }

                _claimedPaths[normalized] = acc.ItemId;
                acc.AddBytes(length);
                acc.IncrementFiles();
            }
        }
    }

    private void ScanSingleFile(ItemAccumulator acc, string filePath, IReadOnlyList<string> patterns, IReadOnlyList<string> excludes)
    {
        var fileName = Path.GetFileName(filePath);
        if (patterns.Count > 0 && !Wildcard.MatchesAny(patterns, fileName))
        {
            return;
        }

        if (excludes.Count > 0 && Wildcard.MatchesAny(excludes, fileName))
        {
            acc.MarkExcluded();
            return;
        }

        long length;
        try
        {
            var fi = new FileInfo(filePath);
            length = fi.Length;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or SecurityException or FileNotFoundException)
        {
            acc.MarkAccessDenied();
            return;
        }

        if (IsHardLink(filePath))
        {
            acc.MarkHardLink();
            return;
        }

        var normalized = PathSafety.NormalizeFullPath(filePath);
        if (_claimedPaths.TryGetValue(normalized, out var owner))
        {
            if (!string.Equals(owner, acc.ItemId, StringComparison.Ordinal))
            {
                acc.MarkDuplicate(length, owner);
            }
            return;
        }

        _claimedPaths[normalized] = acc.ItemId;
        acc.AddBytes(length);
        acc.IncrementFiles();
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
                0, // No access needed, just query metadata
                0x00000001 | 0x00000002 | 0x00000004, // FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE
                IntPtr.Zero,
                3, // OPEN_EXISTING
                0x02000000, // FILE_FLAG_BACKUP_SEMANTICS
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
            // If we can't determine, don't skip
        }

        return false;
    }

    // P/Invoke for hard link detection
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