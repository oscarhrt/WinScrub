using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security;
using System.Threading;
using System.Threading.Tasks;
using WinScrub.Core.Manifest;
using WinScrub.Core.Platform;
using WinScrub.Core.Safety;
using WinScrub.Core.Scanning;

namespace WinScrub.Core.Cleaning;

/// <summary>
/// Main cleanup executor that runs every selected cleanup item's handler.
/// Each item is independent: a failure in one item never aborts the run.
/// </summary>
public sealed class CleanupCleaner
{
    private readonly CleanupManifest _manifest;
    private readonly IPlatform _platform;

    /// <summary>
    /// Creates a cleanup executor.
    /// </summary>
    /// <param name="manifest">The cleanup item manifest.</param>
    /// <param name="platform">Platform abstraction for OS services.</param>
    public CleanupCleaner(CleanupManifest manifest, IPlatform platform)
    {
        _manifest = manifest ?? throw new ArgumentNullException(nameof(manifest));
        _platform = platform ?? throw new ArgumentNullException(nameof(platform));
    }

    /// <summary>
    /// Cleans the selected items asynchronously.
    /// </summary>
    /// <param name="request">Clean request with selected drives, item ids and optional custom folders.</param>
    /// <param name="progress">Optional progress reporter.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Clean result with per-item outcomes in manifest order ("custom-folders" last).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> is null.</exception>
    /// <exception cref="ArgumentException">The request contains an unknown item id.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    public Task<CleanResult> CleanAsync(CleanRequest request, IProgress<CleanProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        if (request is null)
        {
            throw new ArgumentNullException(nameof(request));
        }

        // Validate item ids exist in the manifest.
        var selectedItemIds = new HashSet<string>(request.ItemIds, StringComparer.Ordinal);
        foreach (var itemId in selectedItemIds)
        {
            if (_manifest.FindItem(itemId) is null)
            {
                throw new ArgumentException($"Unknown item id: {itemId}", nameof(request));
            }
        }

        return Task.Run(() => ExecuteClean(request, progress, cancellationToken), cancellationToken);
    }

    private CleanResult ExecuteClean(CleanRequest request, IProgress<CleanProgress>? progress, CancellationToken cancellationToken)
    {
        var selectedDrives = request.Drives.ToList();
        var selectedItemIds = new HashSet<string>(request.ItemIds, StringComparer.Ordinal);
        var customFolders = request.CustomFolders?.Where(f => !string.IsNullOrWhiteSpace(f)).ToList() ?? new List<string>();

        // Global claimed paths for cross-item dedupe (normalized path -> item id).
        var claimedPaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var engine = new CleanDeletionEngine(_platform, selectedDrives, claimedPaths, cancellationToken);

        // Process selected items in manifest order.
        var itemsToClean = new List<CleanupItem>();
        foreach (var item in _manifest.Items)
        {
            if (selectedItemIds.Contains(item.Id))
            {
                itemsToClean.Add(item);
            }
        }

        var hasCustomFolders = customFolders.Count > 0;
        var totalItems = itemsToClean.Count + (hasCustomFolders ? 1 : 0);
        var itemIndex = 0;
        var results = new List<CleanItemResult>();

        foreach (var item in itemsToClean)
        {
            cancellationToken.ThrowIfCancellationRequested();
            itemIndex++;

            progress?.Report(new CleanProgress(itemIndex, totalItems, item.Id, false));

            var result = CleanItem(item, engine, selectedDrives, cancellationToken);
            results.Add(result);

            progress?.Report(new CleanProgress(itemIndex, totalItems, item.Id, true));
        }

        // Custom folders are handled as a synthetic item after all manifest items.
        if (hasCustomFolders)
        {
            cancellationToken.ThrowIfCancellationRequested();
            itemIndex++;

            progress?.Report(new CleanProgress(itemIndex, totalItems, "custom-folders", false));

            var result = CleanCustomFolders(customFolders, engine, selectedDrives, cancellationToken);
            results.Add(result);

            progress?.Report(new CleanProgress(itemIndex, totalItems, "custom-folders", true));
        }

        return new CleanResult(results);
    }

    private CleanItemResult CleanItem(CleanupItem item, CleanDeletionEngine engine, IReadOnlyList<string> selectedDrives, CancellationToken cancellationToken)
    {
        // Admin check: non-admin runs skip admin items with a note.
        if (item.RequiresAdmin && !_platform.IsAdministrator)
        {
            var skipped = new CleanAccumulator(item.Id);
            skipped.AddNote("Requires administrator rights.");
            return skipped.ToResult(CleanItemStatus.Skipped);
        }

        // Non-Windows check for Windows-specific handlers.
        if (!_platform.IsWindows && IsWindowsOnlyHandler(item.Handler))
        {
            var unsupported = new CleanAccumulator(item.Id);
            unsupported.AddNote("Not supported on this platform.");
            return unsupported.ToResult(CleanItemStatus.Failed);
        }

        switch (item.Handler)
        {
            case CleanupHandlerKind.Files:
                return CleanFilesItem(item, engine, selectedDrives, cancellationToken);

            case CleanupHandlerKind.BrowserCache:
                return CleanBrowserCacheItem(item, engine, selectedDrives, cancellationToken);

            case CleanupHandlerKind.RecycleBin:
                return CleanRecycleBin(item, selectedDrives, cancellationToken);

            case CleanupHandlerKind.Dism:
                return CleanDism(item, cancellationToken);

            case CleanupHandlerKind.Appx:
                return CleanAppx(item, engine, cancellationToken);

            case CleanupHandlerKind.Powercfg:
                return CleanPowercfg(item, cancellationToken);

            case CleanupHandlerKind.CustomFolder:
                var custom = new CleanAccumulator(item.Id);
                custom.AddNote("Custom folder items are driven by the clean request, not the manifest.");
                return custom.ToResult(CleanItemStatus.Skipped);

            default:
                var unknown = new CleanAccumulator(item.Id);
                unknown.AddNote($"Handler '{item.Handler}' is not supported by the cleaner.");
                return unknown.ToResult(CleanItemStatus.Failed);
        }
    }

    private static bool IsWindowsOnlyHandler(CleanupHandlerKind handler)
    {
        return handler is CleanupHandlerKind.Dism or CleanupHandlerKind.Appx or CleanupHandlerKind.Powercfg;
    }

    private CleanItemResult CleanFilesItem(CleanupItem item, CleanDeletionEngine engine, IReadOnlyList<string> selectedDrives, CancellationToken cancellationToken)
    {
        var acc = new CleanAccumulator(item.Id);
        var parameters = (FilesParameters)item.Parameters;

        string? locatorRoot = null;
        if (parameters.Locator is not null)
        {
            locatorRoot = _platform.ResolveLocator(parameters.Locator);
            if (locatorRoot is null)
            {
                acc.AddNote($"Locator '{parameters.Locator}' was not found; no locations cleaned.");
                acc.LocatorMissingNoted = true;
                return acc.ToResult(CleanItemStatus.Skipped);
            }

            try
            {
                locatorRoot = PathSafety.NormalizeFullPath(locatorRoot);
            }
            catch (Exception ex) when (ex is ArgumentException or ArgumentNullException)
            {
                acc.MarkLocationInvalid();
                acc.AddNote($"Invalid locator root: {locatorRoot} ({ex.Message})");
                acc.LocatorMissingNoted = true;
                return acc.ToResult(CleanItemStatus.Skipped);
            }
        }

        foreach (var location in parameters.Locations)
        {
            cancellationToken.ThrowIfCancellationRequested();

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
            if (driveLetter is null || !selectedDrives.Any(d => string.Equals(d, driveLetter, StringComparison.OrdinalIgnoreCase)))
            {
                acc.MarkLocationSkippedByDrive();
                continue;
            }

            acc.MarkLocationAttempted();

            try
            {
                engine.DeleteLocation(acc, root, location.Recursive, location.Patterns, location.ExcludePatterns, location.DeleteRoot, true);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or SecurityException)
            {
                acc.MarkAccessDeniedDir();
            }
        }

        return Finish(acc);
    }

    private CleanItemResult CleanBrowserCacheItem(CleanupItem item, CleanDeletionEngine engine, IReadOnlyList<string> selectedDrives, CancellationToken cancellationToken)
    {
        var acc = new CleanAccumulator(item.Id);
        var parameters = (BrowserCacheParameters)item.Parameters;
        var locations = BrowserCacheLocator.GetLocations(parameters, _platform);

        foreach (var loc in locations)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var driveLetter = PathSafety.GetDriveLetter(loc.Path);
            if (driveLetter is null || !selectedDrives.Any(d => string.Equals(d, driveLetter, StringComparison.OrdinalIgnoreCase)))
            {
                acc.MarkLocationSkippedByDrive();
                continue;
            }

            acc.MarkLocationAttempted();

            try
            {
                // Missing browser locations are normal (the browser is not installed).
                engine.DeleteLocation(acc, loc.Path, loc.Recursive, loc.Patterns, loc.Excludes, false, false);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or SecurityException)
            {
                acc.MarkAccessDeniedDir();
            }
        }

        return Finish(acc);
    }

    private CleanItemResult CleanRecycleBin(CleanupItem item, IReadOnlyList<string> selectedDrives, CancellationToken cancellationToken)
    {
        var acc = new CleanAccumulator(item.Id);

        if (!_platform.IsWindows)
        {
            acc.AddNote("Recycle Bin is only available on Windows.");
            return acc.ToResult(CleanItemStatus.Completed);
        }

        var anyEmptied = false;
        foreach (var drive in selectedDrives)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var driveRoot = drive + ":\\";
            var result = _platform.EmptyRecycleBin(driveRoot);
            if (result.Succeeded)
            {
                anyEmptied = true;
            }
            else if (result.NoRecycleBin)
            {
                // The drive has no Recycle Bin at all: nothing to clean, no
                // data at risk. Record a note and keep the item successful.
                acc.AddNote($"No Recycle Bin on {driveRoot}.");
            }
            else
            {
                acc.AddNote($"Recycle Bin could not be emptied for {driveRoot}: {result.Error}");
                acc.MarkError();
            }
        }

        if (anyEmptied)
        {
            // The item's size is unknown; count it as one cleaned entry and zero bytes.
            acc.MarkFileCleaned(0);
            acc.AddNote("Recycle Bin emptied for the selected drives.");
        }

        return acc.ToResult(acc.HadError ? CleanItemStatus.Failed : CleanItemStatus.Completed);
    }

    private CleanItemResult CleanDism(CleanupItem item, CancellationToken cancellationToken)
    {
        var acc = new CleanAccumulator(item.Id);
        var parameters = (DismParameters)item.Parameters;

        if (!_platform.IsWindows)
        {
            acc.AddNote("DISM is only available on Windows.");
            return acc.ToResult(CleanItemStatus.Failed);
        }

        var arguments = "/Online /Cleanup-Image /StartComponentCleanup";
        if (parameters.ResetBase)
        {
            arguments += " /ResetBase";
        }

        try
        {
            var result = _platform.RunProcess("dism.exe", arguments, TimeSpan.FromMinutes(60), cancellationToken);
            if (!result.Succeeded)
            {
                acc.AddNote($"DISM cleanup failed: {DescribeProcessFailure(result)}");
                return acc.ToResult(CleanItemStatus.Failed);
            }

            acc.AddNote("DISM component cleanup completed.");
            return acc.ToResult(CleanItemStatus.Completed);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            acc.AddNote($"DISM cleanup error: {ex.Message}");
            return acc.ToResult(CleanItemStatus.Failed);
        }
    }

    private CleanItemResult CleanAppx(CleanupItem item, CleanDeletionEngine engine, CancellationToken cancellationToken)
    {
        var acc = new CleanAccumulator(item.Id);

        if (!_platform.IsWindows)
        {
            acc.AddNote("AppX is only available on Windows.");
            return acc.ToResult(CleanItemStatus.Failed);
        }

        try
        {
            // Get registered package full names.
            var psCommand = "Get-AppxPackage -AllUsers | ForEach-Object { $_.PackageFullName }";
            var result = _platform.RunProcess("powershell.exe", $"-NoProfile -NonInteractive -Command \"{psCommand}\"", TimeSpan.FromMinutes(2), cancellationToken);

            if (!result.Succeeded)
            {
                acc.AddNote($"Failed to get registered AppX packages: {DescribeProcessFailure(result)}");
                return acc.ToResult(CleanItemStatus.Failed);
            }

            var registeredPackages = new HashSet<string>(
                result.Output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries),
                StringComparer.OrdinalIgnoreCase);

            // Clean unregistered package directories in WindowsApps.
            var programFiles = _platform.GetEnvironmentVariable("PROGRAMFILES") ?? @"C:\Program Files";
            var windowsAppsPath = Path.Combine(programFiles, "WindowsApps");

            if (!Directory.Exists(windowsAppsPath))
            {
                acc.AddNote("WindowsApps directory not found.");
                return acc.ToResult(CleanItemStatus.Completed);
            }

            string[] dirs;
            try
            {
                dirs = Directory.GetDirectories(windowsAppsPath);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or SecurityException)
            {
                acc.AddNote($"Failed to enumerate WindowsApps: {ex.Message}");
                return acc.ToResult(CleanItemStatus.Failed);
            }

            foreach (var dir in dirs)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var dirName = Path.GetFileName(dir);
                if (!IsAppxPackageDirectory(dirName))
                {
                    continue;
                }

                if (registeredPackages.Contains(dirName))
                {
                    continue; // Registered package, never touched.
                }

                acc.MarkLocationAttempted();

                try
                {
                    engine.DeleteLocation(acc, dir, true, Array.Empty<string>(), Array.Empty<string>(), false, false);
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or SecurityException)
                {
                    acc.MarkAccessDeniedDir();
                }
            }

            return acc.ToResult(CleanItemStatus.Completed);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            acc.AddNote($"AppX cleanup error: {ex.Message}");
            return acc.ToResult(CleanItemStatus.Failed);
        }
    }

    private CleanItemResult CleanPowercfg(CleanupItem item, CancellationToken cancellationToken)
    {
        var acc = new CleanAccumulator(item.Id);

        if (!_platform.IsWindows)
        {
            acc.AddNote("Hibernation file is only available on Windows.");
            return acc.ToResult(CleanItemStatus.Failed);
        }

        var parameters = (PowercfgParameters)item.Parameters;
        switch (parameters.Action)
        {
            case PowercfgAction.TurnOffHibernation:
                try
                {
                    var result = _platform.RunProcess("powercfg.exe", "/hibernate off", TimeSpan.FromMinutes(2), cancellationToken);
                    if (!result.Succeeded)
                    {
                        acc.AddNote($"Powercfg failed: {DescribeProcessFailure(result)}");
                        return acc.ToResult(CleanItemStatus.Failed);
                    }

                    acc.AddNote("Hibernation turned off.");
                    return acc.ToResult(CleanItemStatus.Completed);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    acc.AddNote($"Powercfg error: {ex.Message}");
                    return acc.ToResult(CleanItemStatus.Failed);
                }

            default:
                acc.AddNote($"Unsupported powercfg action: {parameters.Action}");
                return acc.ToResult(CleanItemStatus.Failed);
        }
    }

    private CleanItemResult CleanCustomFolders(IReadOnlyList<string> customFolders, CleanDeletionEngine engine, IReadOnlyList<string> selectedDrives, CancellationToken cancellationToken)
    {
        var acc = new CleanAccumulator("custom-folders");

        foreach (var folder in customFolders)
        {
            cancellationToken.ThrowIfCancellationRequested();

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
            if (driveLetter is null || !selectedDrives.Any(d => string.Equals(d, driveLetter, StringComparison.OrdinalIgnoreCase)))
            {
                acc.MarkLocationSkippedByDrive();
                continue;
            }

            acc.MarkLocationAttempted();

            try
            {
                // Custom folders delete their files but never the folder itself.
                engine.DeleteLocation(acc, root, true, Array.Empty<string>(), Array.Empty<string>(), false, true);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or SecurityException)
            {
                acc.MarkAccessDeniedDir();
            }
        }

        return Finish(acc);
    }

    private static CleanItemResult Finish(CleanAccumulator acc)
    {
        if (acc.HadError)
        {
            return acc.ToResult(CleanItemStatus.Failed);
        }

        if (acc.LocationsAttempted == 0)
        {
            if (acc.LocationsSkippedByDrive > 0 && acc.LocationsMissing == 0 && !acc.LocatorMissingNoted)
            {
                acc.AddNote("No location is on a selected drive.");
                return acc.ToResult(CleanItemStatus.Skipped);
            }

            if (acc.LocatorMissingNoted)
            {
                return acc.ToResult(CleanItemStatus.Skipped);
            }
        }

        return acc.ToResult(CleanItemStatus.Completed);
    }

    private static bool IsAppxPackageDirectory(string name)
    {
        // AppX package directories have format: Name_Version_Architecture__PublisherId
        // e.g., Microsoft.WindowsStore_22309.1401.1.0_x64__8wekyb3d8bbwe
        var parts = name.Split('_');
        if (parts.Length < 4)
        {
            return false;
        }

        return name.Contains("__");
    }

    private static string DescribeProcessFailure(ProcessResult result)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(result.Error))
        {
            parts.Add(result.Error.Trim());
        }

        if (!string.IsNullOrWhiteSpace(result.Output))
        {
            parts.Add(result.Output.Trim());
        }

        var detail = string.Join(" ", parts);
        const int maxLength = 500;
        if (detail.Length > maxLength)
        {
            detail = detail.Substring(detail.Length - maxLength);
        }

        if (result.TimedOut)
        {
            return detail.Length > 0 ? "Timed out. " + detail : "Timed out.";
        }

        if (!result.Started)
        {
            return detail.Length > 0 ? detail : "Process could not be started.";
        }

        return detail.Length > 0 ? $"Exit code {result.ExitCode}. {detail}" : $"Exit code {result.ExitCode}.";
    }
}
