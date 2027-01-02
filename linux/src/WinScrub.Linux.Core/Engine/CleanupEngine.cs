using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using WinScrub.Linux.Core.Engine;
using WinScrub.Linux.Core.Manifest;
using WinScrub.Linux.Core.Runtime;
using WinScrub.Linux.Core.Safety;

namespace WinScrub.Linux.Core.Engine;

/// <summary>Scanner and cleaner for the manifest-driven Linux cleanup items.</summary>
public sealed class CleanupEngine
{
    private readonly ExpansionContext _context;
    private readonly PathGuard _guard;
    private readonly IRuntimeEnvironment _environment;

    public CleanupEngine(ExpansionContext context, IRuntimeEnvironment environment)
    {
        _context = context;
        _guard = new PathGuard(context);
        _environment = environment;
    }

    public PathGuard Guard => _guard;

    public ExpansionContext Context => _context;

    /// <summary>Validates the optional --path filter before scanning or cleaning.</summary>
    public string? ValidatePathFilter(string? extraPath) =>
        string.IsNullOrWhiteSpace(extraPath) ? null : _guard.ValidateFilter(extraPath);

    // ------------------------------------------------------------------
    // scan
    // ------------------------------------------------------------------

    public ScanResult Scan(CleanupManifest manifest, IReadOnlyList<CleanupItem> items, string? extraPath)
    {
        extraPath = ValidatePathFilter(extraPath);
        var results = new List<ScanItemResult>();
        foreach (var item in items)
        {
            results.Add(ScanItem(item, extraPath));
        }

        return new ScanResult(
            _environment.Now,
            _environment.IsRoot,
            results,
            results.Sum(result => result.ReclaimableBytes),
            results.Sum(result => result.FileCount));
    }

    private ScanItemResult ScanItem(CleanupItem item, string? extraPath)
    {
        try
        {
            if (item.RequiresAdmin && !_environment.IsRoot)
            {
                return new ScanItemResult(item.Id, Resources.Strings.ItemTitle(item.Id), item.Risk, item.RequiresAdmin,
                    0, 0, ItemStatuses.RequiresRoot,
                    "requires root; run the CLI as root to clean this item (WinScrub never calls sudo)");
            }

            if (item.Handler == HandlerKinds.Journal)
            {
                return new ScanItemResult(item.Id, Resources.Strings.ItemTitle(item.Id), item.Risk, item.RequiresAdmin,
                    0, 0, ItemStatuses.Ok,
                    extraPath is null
                        ? "Journal vacuum is performed during clean; nothing to scan."
                        : "Skipped: --path does not apply to journal vacuum.");
            }

            if (item.Handler == HandlerKinds.PackageManager)
            {
                return new ScanItemResult(item.Id, Resources.Strings.ItemTitle(item.Id), item.Risk, item.RequiresAdmin,
                    0, 0, ItemStatuses.Ok,
                    extraPath is null
                        ? "Package manager caches are cleaned with the official package-manager commands; nothing to scan."
                        : "Skipped: --path does not apply to package manager caches.");
            }

            if (item.Handler == HandlerKinds.Trash)
            {
                return ScanTrash(item);
            }

            if (item.Handler != HandlerKinds.Files)
            {
                return new ScanItemResult(item.Id, Resources.Strings.ItemTitle(item.Id), item.Risk, item.RequiresAdmin,
                    0, 0, ItemStatuses.Error, $"Unsupported handler '{item.Handler}'.");
            }

            var paths = CollectFiles(item, extraPath, _environment.Now, out var notes);
            long bytes = 0;
            foreach (var path in paths)
            {
                if (FileSystemProbe.TryGetSize(path, out var size))
                {
                    bytes += size;
                }
            }

            return new ScanItemResult(item.Id, Resources.Strings.ItemTitle(item.Id), item.Risk, item.RequiresAdmin,
                bytes, paths.Count, ItemStatuses.Ok, notes.Count == 0 ? null : string.Join("; ", notes));
        }
        catch (Exception ex) when (ex is SafetyException or IOException or UnauthorizedAccessException or CliUsageException)
        {
            return new ScanItemResult(item.Id, Resources.Strings.ItemTitle(item.Id), item.Risk, item.RequiresAdmin,
                0, 0, ItemStatuses.Error, ex.Message);
        }
    }

    private ScanItemResult ScanTrash(CleanupItem item)
    {
        if (item.RequiresAdmin && !_environment.IsRoot)
        {
            return new ScanItemResult(item.Id, Resources.Strings.ItemTitle(item.Id), item.Risk, item.RequiresAdmin,
                0, 0, ItemStatuses.RequiresRoot,
                "requires root; run the CLI as root to clean this item (WinScrub never calls sudo)");
        }

        var entries = CollectTrash(item, _environment.Now, out var notes);
        long bytes = 0;
        foreach (var entry in entries)
        {
            if (FileSystemProbe.TryGetSize(entry.Path, out var size))
            {
                bytes += size;
            }
        }

        return new ScanItemResult(item.Id, Resources.Strings.ItemTitle(item.Id), item.Risk, item.RequiresAdmin,
            bytes, entries.Count, ItemStatuses.Ok, notes.Count == 0 ? null : string.Join("; ", notes));
    }

    // ------------------------------------------------------------------
    // clean
    // ------------------------------------------------------------------

    public CleanResult Clean(CleanupManifest manifest, IReadOnlyList<CleanupItem> items, string? extraPath, bool dryRun)
    {
        extraPath = ValidatePathFilter(extraPath);
        var runId = Guid.NewGuid().ToString("N");
        var results = new List<CleanItemResult>();
        foreach (var item in items)
        {
            results.Add(CleanItem(item, extraPath, dryRun));
        }

        return new CleanResult(
            runId,
            _environment.Now,
            dryRun,
            _environment.IsRoot,
            results,
            results.Sum(result => result.BytesCleaned),
            results.Sum(result => result.FilesCleaned),
            results.Sum(result => result.FilesSkipped),
            results.Sum(result => result.FilesFailed));
    }

    private CleanItemResult CleanItem(CleanupItem item, string? extraPath, bool dryRun)
    {
        var title = Resources.Strings.ItemTitle(item.Id);
        var files = new List<FileResult>();
        try
        {
            if (item.RequiresAdmin && !_environment.IsRoot)
            {
                return new CleanItemResult(item.Id, title, item.Risk, item.RequiresAdmin, 0, 0, 0, 0,
                    ItemStatuses.RequiresRoot, "requires root; WinScrub never calls sudo", files);
            }

            if (item.Handler == HandlerKinds.Journal)
            {
                return CleanJournal(item, title, dryRun);
            }

            if (item.Handler == HandlerKinds.PackageManager)
            {
                return CleanPackageManager(item, title, dryRun);
            }

            if (item.Handler == HandlerKinds.Trash)
            {
                return CleanTrash(item, title, dryRun);
            }

            if (item.Handler != HandlerKinds.Files)
            {
                return new CleanItemResult(item.Id, title, item.Risk, item.RequiresAdmin, 0, 0, 0, 0,
                    ItemStatuses.Error, $"Unsupported handler '{item.Handler}'.", files);
            }

            var candidates = CollectFiles(item, extraPath, _environment.Now, out var notes);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var path in candidates)
            {
                if (!seen.Add(path))
                {
                    continue;
                }

                var root = FindAllowedRoot(item, path);
                if (root is null)
                {
                    files.Add(new FileResult(path, 0, FileStatuses.Skipped, "no allowed root"));
                    continue;
                }

                HandleFile(root, path, dryRun, files);
            }

            // deleteRoot locations are removed as a whole once every file inside was handled.
            DeleteEmptyRoots(item, dryRun, files, new HashSet<string>(candidates, StringComparer.Ordinal), extraPath);

            var deleted = files.Where(f => f.Status == FileStatuses.Deleted || f.Status == FileStatuses.WouldDelete).ToList();
            return new CleanItemResult(item.Id, title, item.Risk, item.RequiresAdmin,
                deleted.Sum(f => f.Bytes), deleted.Count,
                files.Count(f => f.Status == FileStatuses.Skipped),
                files.Count(f => f.Status == FileStatuses.Failed),
                ItemStatuses.Ok,
                notes.Count == 0 ? null : string.Join("; ", notes), files);
        }
        catch (Exception ex) when (ex is SafetyException or IOException or UnauthorizedAccessException or CliUsageException)
        {
            return new CleanItemResult(item.Id, title, item.Risk, item.RequiresAdmin, 0, 0, 0, 0,
                ItemStatuses.Error, ex.Message, files);
        }
    }

    private void HandleFile(string root, string path, bool dryRun, List<FileResult> files)
    {
        var info = FileSystemProbe.Probe(path);
        if (!info.Exists)
        {
            files.Add(new FileResult(path, 0, FileStatuses.Skipped, "file no longer exists"));
            return;
        }

        if (!_guard.TryValidateCandidate(root, path, out var normalized, out var reason))
        {
            files.Add(new FileResult(path, 0, FileStatuses.Skipped, reason));
            return;
        }

        if (info.Kind == FileKind.SymbolicLink)
        {
            files.Add(new FileResult(normalized, 0, FileStatuses.Skipped, "symbolic link"));
            return;
        }

        if (info.IsDirectory)
        {
            if (dryRun)
            {
                files.Add(new FileResult(normalized, 0, FileStatuses.WouldDelete, "directory"));
                return;
            }

            try
            {
                if (Directory.EnumerateFileSystemEntries(normalized).Any())
                {
                    files.Add(new FileResult(normalized, 0, FileStatuses.Skipped, "directory is not empty"));
                }
                else
                {
                    Directory.Delete(normalized, recursive: false);
                    files.Add(new FileResult(normalized, 0, FileStatuses.Deleted, "empty directory"));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                files.Add(new FileResult(normalized, 0, FileStatuses.Failed, ex.Message));
            }

            return;
        }

        if (!info.IsRegular)
        {
            files.Add(new FileResult(normalized, 0, FileStatuses.Skipped, "special file"));
            return;
        }

        if (info.LinkCount > 1)
        {
            files.Add(new FileResult(normalized, 0, FileStatuses.Skipped, "hard link"));
            return;
        }

        if (!FileSystemProbe.TryGetSize(normalized, out var size))
        {
            files.Add(new FileResult(normalized, 0, FileStatuses.Skipped, "cannot read file size"));
            return;
        }

        if (dryRun)
        {
            files.Add(new FileResult(normalized, size, FileStatuses.WouldDelete, "dry run"));
            return;
        }

        try
        {
            File.Delete(normalized);
            files.Add(new FileResult(normalized, size, FileStatuses.Deleted, "deleted"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            files.Add(new FileResult(normalized, size, FileStatuses.Failed, ex.Message));
        }
    }

    // ------------------------------------------------------------------
    // file collection
    // ------------------------------------------------------------------

    internal List<string> CollectFiles(CleanupItem item, string? pathFilter, DateTimeOffset now, out List<string> notes)
    {
        var result = new List<string>();
        notes = new List<string>();
        var locations = item.Parameters.Locations.ToList();

        foreach (var location in locations)
        {
            var expanded = PathTemplate.Expand(location.Path, _context, notes);
            if (expanded.Count == 0)
            {
                continue;
            }

            foreach (var rawRoot in expanded)
            {
                string root;
                try
                {
                    root = _guard.ValidateRoot(rawRoot);
                }
                catch (SafetyException ex)
                {
                    notes.Add(ex.Message);
                    continue;
                }

                if (pathFilter is not null && !Overlaps(root, pathFilter))
                {
                    continue;
                }

                if (location.DeleteRoot)
                {
                    // The root itself is cleaned: enumerate its contents, then delete the
                    // empty root. Files are subject to the same per-file checks.
                    CollectFromDirectory(root, root, location, now, result, notes, includeSelf: false, pathFilter);
                    continue;
                }

                CollectFromDirectory(root, root, location, now, result, notes, includeSelf: true, pathFilter);
            }
        }

        return result.Distinct(StringComparer.Ordinal).ToList();
    }

    private static bool Under(string path, string? filter) =>
        filter is null || PathGuard.IsSameOrDescendant(path, filter);

    private static bool Overlaps(string path, string filter) =>
        PathGuard.IsSameOrDescendant(path, filter) || PathGuard.IsSameOrDescendant(filter, path);

    private void CollectFromDirectory(
        string root,
        string directory,
        CleanupLocation location,
        DateTimeOffset now,
        List<string> result,
        List<string> notes,
        bool includeSelf,
        string? pathFilter)
    {
        var info = FileSystemProbe.Probe(directory);
        if (!info.Exists)
        {
            return;
        }

        if (info.IsSymlink)
        {
            notes.Add($"skipped symbolic link '{directory}'");
            return;
        }

        if (info.IsSpecial)
        {
            notes.Add($"skipped special file '{directory}'");
            return;
        }

        if (!info.IsDirectory)
        {
            return;
        }

        foreach (var child in EnumerateChildren(directory, notes))
        {
            var name = Path.GetFileName(child);
            var relative = Path.GetRelativePath(root, child).Replace('\\', '/');
            if (MatchesExclusion(name, location.ExcludeChildren) ||
                (location.ExcludePatterns.Count > 0 &&
                 location.ExcludePatterns.Any(pattern => Wildcard.IsMatchFilePattern(pattern, relative))))
            {
                continue;
            }

            var childInfo = FileSystemProbe.Probe(child);
            if (childInfo.Kind == FileKind.SymbolicLink)
            {
                notes.Add($"skipped symbolic link '{child}'");
                continue;
            }

            if (childInfo.IsSpecial)
            {
                notes.Add($"skipped special file '{child}'");
                continue;
            }

            if (childInfo.IsDirectory)
            {
                if (location.Recursive && (pathFilter is null || Overlaps(child, pathFilter)))
                {
                    CollectFromDirectory(root, child, location, now, result, notes, includeSelf: false, pathFilter);
                }

                continue;
            }

            if (childInfo.IsRegular)
            {
                if (childInfo.LinkCount > 1)
                {
                    notes.Add($"skipped hard link '{child}'");
                    continue;
                }

                if (Under(child, pathFilter) && MatchesFileFilters(root, child, location, now, out _))
                {
                    result.Add(child);
                }
            }
        }
    }

    private bool MatchesFileFilters(string root, string path, CleanupLocation location, DateTimeOffset now, out string reason)
    {
        reason = string.Empty;
        var relative = Path.GetRelativePath(root, path).Replace('\\', '/');
        var name = Path.GetFileName(path);

        if (MatchesExclusion(name, location.ExcludeChildren))
        {
            reason = "excluded";
            return false;
        }

        if (location.ExcludePatterns.Count > 0 &&
            location.ExcludePatterns.Any(pattern => Wildcard.IsMatchFilePattern(pattern, relative)))
        {
            reason = "excluded";
            return false;
        }

        if (location.Patterns.Count > 0 &&
            !location.Patterns.Any(pattern => Wildcard.IsMatchFilePattern(pattern, relative)))
        {
            reason = "pattern mismatch";
            return false;
        }

        if (location.MinAgeDays > 0)
        {
            if (!FileSystemProbe.TryGetLastWriteTimeUtc(path, out var lastWrite) ||
                lastWrite > now.UtcDateTime.AddDays(-location.MinAgeDays))
            {
                reason = "too recent";
                return false;
            }
        }

        return true;
    }

    private static bool MatchesExclusion(string name, IReadOnlyList<string> patterns) =>
        patterns.Any(pattern => Wildcard.IsMatch(pattern, name));

    private static IEnumerable<string> EnumerateChildren(string directory, List<string> notes)
    {
        List<string> children;
        try
        {
            children = Directory.EnumerateFileSystemEntries(directory).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            notes.Add($"cannot enumerate '{directory}': {ex.Message}");
            return [];
        }

        return children;
    }

    private void DeleteEmptyRoots(
        CleanupItem item,
        bool dryRun,
        List<FileResult> files,
        HashSet<string> candidates,
        string? pathFilter)
    {
        if (item.Handler != HandlerKinds.Files)
        {
            return;
        }

        foreach (var location in item.Parameters.Locations.Where(l => l.DeleteRoot))
        {
            foreach (var rawRoot in PathTemplate.Expand(location.Path, _context))
            {
                string root;
                try
                {
                    root = _guard.ValidateRoot(rawRoot);
                }
                catch (SafetyException)
                {
                    continue;
                }

                // --path narrows the operation. Never delete a deleteRoot directory unless
                // the filter covers the whole root (root == filter or filter contains root).
                if (pathFilter is not null && !PathGuard.IsSameOrDescendant(root, pathFilter))
                {
                    continue;
                }

                var info = FileSystemProbe.Probe(root);
                if (!info.IsDirectory || info.IsSymlink)
                {
                    continue;
                }

                var children = Directory.EnumerateFileSystemEntries(root).ToList();
                if (dryRun)
                {
                    // In a dry run nothing was deleted yet, so judge the root by what the run
                    // would have removed: the root would be empty when every entry inside is a
                    // collected candidate (regular files) and every directory only holds those.
                    if (WouldBecomeEmpty(root, candidates))
                    {
                        files.Add(new FileResult(root, 0, FileStatuses.WouldDelete, "directory (dry run)"));
                    }
                    else
                    {
                        files.Add(new FileResult(root, 0, FileStatuses.Skipped, "directory not empty (dry run)"));
                    }

                    continue;
                }

                if (children.Count > 0)
                {
                    files.Add(new FileResult(root, 0, FileStatuses.Skipped, "directory not empty; left in place"));
                    continue;
                }

                try
                {
                    Directory.Delete(root, recursive: false);
                    files.Add(new FileResult(root, 0, FileStatuses.Deleted, "directory deleted"));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    files.Add(new FileResult(root, 0, FileStatuses.Failed, ex.Message));
                }
            }
        }
    }

    /// <summary>True when a directory would be empty once every collected candidate file is deleted.</summary>
    private static bool WouldBecomeEmpty(string directory, HashSet<string> candidates)
    {
        List<string> children;
        try
        {
            children = Directory.EnumerateFileSystemEntries(directory).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }

        foreach (var child in children)
        {
            var info = FileSystemProbe.Probe(child);
            if (info.IsDirectory)
            {
                if (!WouldBecomeEmpty(child, candidates))
                {
                    return false;
                }

                continue;
            }

            if (!info.IsRegular || !candidates.Contains(child))
            {
                return false;
            }
        }

        return true;
    }

    private string? FindAllowedRoot(CleanupItem item, string path)
    {
        foreach (var location in item.Parameters.Locations)
        {
            foreach (var rawRoot in PathTemplate.Expand(location.Path, _context))
            {
                string root;
                try
                {
                    root = _guard.ValidateRoot(rawRoot);
                }
                catch (SafetyException)
                {
                    continue;
                }

                if (PathGuard.IsSameOrDescendant(path, root))
                {
                    return root;
                }
            }
        }

        return null;
    }

    // ------------------------------------------------------------------
    // trash handler
    // ------------------------------------------------------------------

    private sealed record TrashEntry(string Path, string Root, string Type);

    private List<TrashEntry> CollectTrash(CleanupItem item, DateTimeOffset now, out List<string> notes)
    {
        notes = new List<string>();
        var entries = new List<TrashEntry>();
        foreach (var template in item.Parameters.Directories)
        {
            foreach (var raw in PathTemplate.Expand(template, _context, notes))
            {
                string directory;
                try
                {
                    directory = _guard.ValidateRoot(raw);
                }
                catch (SafetyException ex)
                {
                    notes.Add(ex.Message);
                    continue;
                }

                var filesDirectory = Path.Combine(directory, "files");
                if (!FileSystemProbe.Probe(filesDirectory).IsDirectory)
                {
                    continue;
                }

                foreach (var child in EnumerateChildren(filesDirectory, notes))
                {
                    var info = FileSystemProbe.Probe(child);
                    if (info.Kind == FileKind.SymbolicLink)
                    {
                        notes.Add($"skipped symbolic link '{child}'");
                        continue;
                    }

                    if (info.IsSpecial)
                    {
                        notes.Add($"skipped special file '{child}'");
                        continue;
                    }

                    if (info.IsRegular)
                    {
                        if (item.Parameters.MinAgeDays > 0 &&
                            FileSystemProbe.TryGetLastWriteTimeUtc(child, out var lastWrite) &&
                            lastWrite > now.UtcDateTime.AddDays(-item.Parameters.MinAgeDays))
                        {
                            continue;
                        }

                        entries.Add(new TrashEntry(child, directory, "file"));
                    }
                    else if (info.IsDirectory)
                    {
                        entries.AddRange(CollectTrashDirectory(child, directory, item, now, notes));
                    }
                }
            }
        }

        return entries;
    }

    private List<TrashEntry> CollectTrashDirectory(
        string directory,
        string trashRoot,
        CleanupItem item,
        DateTimeOffset now,
        List<string> notes)
    {
        var entries = new List<TrashEntry> { new(directory, trashRoot, "directory") };
        foreach (var child in EnumerateChildren(directory, notes))
        {
            var info = FileSystemProbe.Probe(child);
            if (info.Kind == FileKind.SymbolicLink)
            {
                notes.Add($"skipped symbolic link '{child}'");
                continue;
            }

            if (info.IsSpecial)
            {
                notes.Add($"skipped special file '{child}'");
                continue;
            }

            if (info.IsRegular)
            {
                if (item.Parameters.MinAgeDays > 0 &&
                    FileSystemProbe.TryGetLastWriteTimeUtc(child, out var lastWrite) &&
                    lastWrite > now.UtcDateTime.AddDays(-item.Parameters.MinAgeDays))
                {
                    continue;
                }

                entries.Add(new TrashEntry(child, trashRoot, "file"));
            }
            else if (info.IsDirectory)
            {
                entries.AddRange(CollectTrashDirectory(child, trashRoot, item, now, notes));
            }
        }

        return entries;
    }

    private CleanItemResult CleanTrash(CleanupItem item, string title, bool dryRun)
    {
        var notes = new List<string>();
        var entries = CollectTrash(item, _environment.Now, out notes);
        var files = new List<FileResult>();

        foreach (var entry in entries.Where(e => e.Type == "file"))
        {
            if (!_guard.TryValidateCandidate(entry.Root, entry.Path, out var normalized, out var reason))
            {
                files.Add(new FileResult(entry.Path, 0, FileStatuses.Skipped, reason));
                continue;
            }

            if (!FileSystemProbe.TryGetSize(normalized, out var size))
            {
                files.Add(new FileResult(normalized, 0, FileStatuses.Skipped, "cannot read file size"));
                continue;
            }

            if (dryRun)
            {
                files.Add(new FileResult(normalized, size, FileStatuses.WouldDelete, "dry run"));
                continue;
            }

            try
            {
                File.Delete(normalized);
                files.Add(new FileResult(normalized, size, FileStatuses.Deleted, "deleted from trash"));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                files.Add(new FileResult(normalized, size, FileStatuses.Failed, ex.Message));
            }
        }

        foreach (var entry in entries.Where(e => e.Type == "directory").OrderByDescending(e => e.Path.Length))
        {
            if (!_guard.TryValidateCandidate(entry.Root, entry.Path, out var normalized, out var reason))
            {
                files.Add(new FileResult(entry.Path, 0, FileStatuses.Skipped, reason));
                continue;
            }

            if (!FileSystemProbe.Probe(normalized).IsDirectory)
            {
                continue;
            }

            if (Directory.EnumerateFileSystemEntries(normalized).Any())
            {
                files.Add(new FileResult(normalized, 0, FileStatuses.Skipped, "trash directory is not empty"));
                continue;
            }

            if (dryRun)
            {
                files.Add(new FileResult(normalized, 0, FileStatuses.WouldDelete, "dry run"));
                continue;
            }

            try
            {
                Directory.Delete(normalized, recursive: false);
                files.Add(new FileResult(normalized, 0, FileStatuses.Deleted, "deleted trash directory"));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                files.Add(new FileResult(normalized, 0, FileStatuses.Failed, ex.Message));
            }
        }

        CleanTrashInfo(item, dryRun, files, notes);

        var deleted = files.Where(f => f.Status == FileStatuses.Deleted || f.Status == FileStatuses.WouldDelete).ToList();
        return new CleanItemResult(item.Id, title, item.Risk, item.RequiresAdmin,
            deleted.Sum(f => f.Bytes), deleted.Count,
            files.Count(f => f.Status == FileStatuses.Skipped),
            files.Count(f => f.Status == FileStatuses.Failed),
            ItemStatuses.Ok,
            notes.Count == 0 ? null : string.Join("; ", notes), files);
    }

    private void CleanTrashInfo(CleanupItem item, bool dryRun, List<FileResult> files, List<string> notes)
    {
        foreach (var template in item.Parameters.Directories)
        {
            foreach (var raw in PathTemplate.Expand(template, _context, notes))
            {
                string directory;
                try
                {
                    directory = _guard.ValidateRoot(raw);
                }
                catch (SafetyException)
                {
                    continue;
                }

                foreach (var name in new[] { "info" })
                {
                    var infoDirectory = Path.Combine(directory, name);
                    if (!FileSystemProbe.Probe(infoDirectory).IsDirectory)
                    {
                        continue;
                    }

                    foreach (var infoFile in EnumerateChildren(infoDirectory, notes))
                    {
                        if (!FileSystemProbe.Probe(infoFile).IsRegular)
                        {
                            continue;
                        }

                        if (!_guard.TryValidateCandidate(directory, infoFile, out var normalized, out var reason))
                        {
                            files.Add(new FileResult(infoFile, 0, FileStatuses.Skipped, reason));
                            continue;
                        }

                        var trashedName = Path.GetFileNameWithoutExtension(normalized);
                        var stillExists = FileSystemProbe.Probe(Path.Combine(directory, "files", trashedName)).Exists;
                        if (stillExists)
                        {
                            continue;
                        }

                        if (dryRun)
                        {
                            files.Add(new FileResult(normalized, 0, FileStatuses.WouldDelete, "orphaned trash metadata (dry run)"));
                            continue;
                        }

                        try
                        {
                            File.Delete(normalized);
                            files.Add(new FileResult(normalized, 0, FileStatuses.Deleted, "orphaned trash metadata"));
                        }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                        {
                            files.Add(new FileResult(normalized, 0, FileStatuses.Failed, ex.Message));
                        }
                    }
                }
            }
        }
    }

    // ------------------------------------------------------------------
    // package manager handler
    // ------------------------------------------------------------------

    private static readonly HashSet<string> PackageManagerProcessNames = new(StringComparer.Ordinal)
    {
        "apt", "apt-get", "aptitude", "dpkg", "dpkg-deb", "dnf", "yum", "rpm", "pacman", "unattended-upgr",
    };

    private CleanItemResult CleanPackageManager(CleanupItem item, string title, bool dryRun)
    {
        var files = new List<FileResult>();
        var notes = new List<string>();
        if (PackageManagerTransactionRunning())
        {
            return new CleanItemResult(item.Id, title, item.Risk, item.RequiresAdmin, 0, 0, 0, 0,
                ItemStatuses.Ok, "skipped: a package manager transaction is running", files);
        }

        var executed = 0;
        var skipped = 0;
        var failed = 0;
        foreach (var manager in item.Parameters.Managers.Distinct(StringComparer.Ordinal))
        {
            var (program, arguments) = manager switch
            {
                "apt" => ("apt-get", new[] { "clean" }),
                "dnf" => ("dnf", new[] { "clean", "packages" }),
                "pacman" => ("pacman", new[] { "-Sc", "--noconfirm" }),
                _ => (null, Array.Empty<string>()),
            };
            if (program is null)
            {
                failed++;
                notes.Add($"unsupported package manager '{manager}'");
                continue;
            }

            var executable = _environment.FindExecutable(program);
            if (executable is null)
            {
                skipped++;
                notes.Add($"skipped {manager}: '{program}' is not available at a fixed system path");
                continue;
            }

            if (OperatingSystem.IsLinux() && _environment.IsRoot)
            {
                var info = FileSystemProbe.Probe(executable);
                if (!info.IsRegular || info.Uid != 0 || info.IsGroupOrWorldWritable)
                {
                    failed++;
                    notes.Add($"{program} at '{executable}' is not a safe root-owned executable");
                    continue;
                }
            }

            if (dryRun)
            {
                executed++;
                notes.Add($"dry run: would run {executable} {string.Join(' ', arguments)}");
                continue;
            }

            var result = _environment.CommandRunner.Run(executable, arguments);
            if (!result.Started)
            {
                failed++;
                notes.Add($"{program} could not be started: {result.StandardError.Trim()}");
                continue;
            }

            if (result.ExitCode != 0)
            {
                failed++;
                notes.Add($"{program} failed with exit code {result.ExitCode}: {result.StandardError.Trim()}");
                continue;
            }

            executed++;
            var output = result.StandardOutput.Trim();
            notes.Add(output.Length == 0 ? $"{program} cache clean completed" : $"{program}: {output}");
        }

        if (executed == 0 && failed == 0)
        {
            return new CleanItemResult(item.Id, title, item.Risk, item.RequiresAdmin, 0, 0, skipped, 1,
                ItemStatuses.Error, string.Join("; ", notes.Append("no supported package manager is available")), files);
        }

        return new CleanItemResult(item.Id, title, item.Risk, item.RequiresAdmin, 0, 0, skipped, failed,
            failed > 0 ? ItemStatuses.Error : ItemStatuses.Ok, notes.Count == 0 ? null : string.Join("; ", notes), files);
    }

    /// <summary>Checks /proc for a running package-manager transaction (Linux only).</summary>
    private static bool PackageManagerTransactionRunning()
    {
        if (!OperatingSystem.IsLinux() || !Directory.Exists("/proc"))
        {
            return false;
        }

        try
        {
            foreach (var directory in Directory.EnumerateDirectories("/proc"))
            {
                var name = Path.GetFileName(directory);
                if (name.Length == 0 || !name.All(char.IsAsciiDigit))
                {
                    continue;
                }

                try
                {
                    var comm = File.ReadAllText(Path.Combine(directory, "comm")).Trim();
                    if (PackageManagerProcessNames.Contains(comm))
                    {
                        return true;
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }

        return false;
    }

    // ------------------------------------------------------------------
    // journal handler
    // ------------------------------------------------------------------

    private CleanItemResult CleanJournal(CleanupItem item, string title, bool dryRun)
    {
        var files = new List<FileResult>();
        var action = item.Parameters.Action;
        var value = item.Parameters.Value;
        if (action != "vacuumTime" || string.IsNullOrEmpty(value))
        {
            return new CleanItemResult(item.Id, title, item.Risk, item.RequiresAdmin, 0, 0, 0, 1,
                ItemStatuses.Error, "invalid journal action", files);
        }

        var arguments = new List<string> { $"--vacuum-time={value}" };
        if (dryRun)
        {
            return new CleanItemResult(item.Id, title, item.Risk, item.RequiresAdmin, 0, 0, 0, 0,
                ItemStatuses.Ok, $"dry run: would run journalctl {string.Join(' ', arguments)}", files);
        }

        var executable = _environment.FindExecutable("journalctl");
        if (executable is null)
        {
            return new CleanItemResult(item.Id, title, item.Risk, item.RequiresAdmin, 0, 0, 0, 1,
                ItemStatuses.Error, "journalctl is not available at a fixed system path", files);
        }

        if (OperatingSystem.IsLinux() && _environment.IsRoot)
        {
            var info = FileSystemProbe.Probe(executable);
            if (!info.IsRegular || info.Uid != 0 || info.IsGroupOrWorldWritable)
            {
                return new CleanItemResult(item.Id, title, item.Risk, item.RequiresAdmin, 0, 0, 0, 1,
                    ItemStatuses.Error,
                    $"journalctl at '{executable}' is not a root-owned executable without group/world write permission",
                    files);
            }
        }

        var result = _environment.CommandRunner.Run(executable, arguments);
        if (!result.Started)
        {
            return new CleanItemResult(item.Id, title, item.Risk, item.RequiresAdmin, 0, 0, 0, 1,
                ItemStatuses.Error, $"journalctl is not available: {result.StandardError.Trim()}", files);
        }

        if (result.ExitCode != 0)
        {
            return new CleanItemResult(item.Id, title, item.Risk, item.RequiresAdmin, 0, 0, 0, 1,
                ItemStatuses.Error, $"journalctl failed with exit code {result.ExitCode}: {result.StandardError.Trim()}", files);
        }

        var output = result.StandardOutput.Trim();
        return new CleanItemResult(item.Id, title, item.Risk, item.RequiresAdmin, 0, 0, 0, 0,
            ItemStatuses.Ok, output.Length == 0 ? "journal vacuum completed" : output, files);
    }
}
