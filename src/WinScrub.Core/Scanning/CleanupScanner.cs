using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using WinScrub.Core.Manifest;
using WinScrub.Core.Platform;
using WinScrub.Core.Safety;

namespace WinScrub.Core.Scanning;

/// <summary>
/// Main cleanup scanner that orchestrates scanning of all cleanup item handlers.
/// </summary>
public sealed class CleanupScanner
{
    private readonly CleanupManifest _manifest;
    private readonly IPlatform _platform;

    /// <summary>
    /// Creates a cleanup scanner.
    /// </summary>
    /// <param name="manifest">The cleanup item manifest.</param>
    /// <param name="platform">Platform abstraction for OS services.</param>
    public CleanupScanner(CleanupManifest manifest, IPlatform platform)
    {
        _manifest = manifest ?? throw new ArgumentNullException(nameof(manifest));
        _platform = platform ?? throw new ArgumentNullException(nameof(platform));
    }

    /// <summary>
    /// Performs a cleanup scan asynchronously.
    /// </summary>
    /// <param name="request">Scan request with selected drives and item ids.</param>
    /// <param name="progress">Optional progress reporter.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Scan result with per-item reclaimable sizes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> is null.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    public Task<ScanResult> ScanAsync(ScanRequest request, IProgress<ScanProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        if (request is null)
        {
            throw new ArgumentNullException(nameof(request));
        }

        // Validate item ids exist in manifest
        var selectedItemIds = new HashSet<string>(request.ItemIds, StringComparer.Ordinal);
        foreach (var itemId in selectedItemIds)
        {
            if (_manifest.FindItem(itemId) is null)
            {
                throw new ArgumentException($"Unknown item id: {itemId}", nameof(request));
            }
        }

        return Task.Run(() => ExecuteScan(request, progress, cancellationToken), cancellationToken);
    }

    private ScanResult ExecuteScan(ScanRequest request, IProgress<ScanProgress>? progress, CancellationToken cancellationToken)
    {
        var selectedDrives = request.Drives.ToList();
        var selectedItemIds = new HashSet<string>(request.ItemIds, StringComparer.Ordinal);
        var customFolders = request.CustomFolders?.Where(f => !string.IsNullOrWhiteSpace(f)).ToList() ?? new List<string>();

        // Global claimed paths for dedupe (path -> item id)
        var claimedPaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        var fileSystemScanner = new FileSystemScanner(_platform, selectedDrives, claimedPaths, cancellationToken);
        var itemResults = new List<ScanItemResult>();

        // Get drives info
        var driveInfos = new List<DriveScanInfo>();
        foreach (var drive in selectedDrives)
        {
            var driveSpace = _platform.GetDrive(drive);
            if (driveSpace is not null)
            {
                driveInfos.Add(new DriveScanInfo(driveSpace.Letter, driveSpace.TotalBytes, driveSpace.FreeBytes, true, driveSpace.VolumeLabel));
            }
            else
            {
                driveInfos.Add(new DriveScanInfo(drive, 0, 0, false));
            }
        }

        // Determine items to scan in manifest order
        var itemsToScan = new List<CleanupItem>();
        foreach (var item in _manifest.Items)
        {
            if (selectedItemIds.Contains(item.Id))
            {
                itemsToScan.Add(item);
            }
        }

        // Add custom folders as synthetic item if any
        var hasCustomFolders = customFolders.Count > 0;
        var totalItems = itemsToScan.Count + (hasCustomFolders ? 1 : 0);
        var itemIndex = 0;

        // Scan manifest items in order
        foreach (var item in itemsToScan)
        {
            cancellationToken.ThrowIfCancellationRequested();
            itemIndex++;

            progress?.Report(new ScanProgress(itemIndex, totalItems, item.Id, false));

            var acc = ScanItem(item, fileSystemScanner, selectedDrives, cancellationToken);

            var notes = acc.BuildNotes();
            ScanItemStatus status;
            if (acc.HadError)
            {
                status = ScanItemStatus.Failed;
            }
            else if (acc.LocationsAttempted == 0)
            {
                // Check if skipped due to admin or no locations on selected drives
                if (item.RequiresAdmin && !_platform.IsAdministrator)
                {
                    status = ScanItemStatus.Skipped;
                    if (!acc.ExtraNotes.Any(n => n.Contains("administrator", StringComparison.OrdinalIgnoreCase)))
                    {
                        notes = notes.Concat(new[] { "Requires administrator rights." }).ToList();
                    }
                }
                else if (acc.LocationsSkippedByDrive > 0 && acc.LocationsMissing == 0 && !acc.LocatorMissingNoted)
                {
                    status = ScanItemStatus.Skipped;
                    notes = notes.Concat(new[] { "No location is on a selected drive." }).ToList();
                }
                else if (acc.LocatorMissingNoted)
                {
                    status = ScanItemStatus.Skipped;
                }
                else
                {
                    status = ScanItemStatus.Completed;
                }
            }
            else
            {
                status = ScanItemStatus.Completed;
            }

            itemResults.Add(new ScanItemResult(item.Id, acc.Bytes, acc.Files, status, notes));

            progress?.Report(new ScanProgress(itemIndex, totalItems, item.Id, true));
        }

        // Scan custom folders if any
        if (hasCustomFolders)
        {
            cancellationToken.ThrowIfCancellationRequested();
            itemIndex++;

            progress?.Report(new ScanProgress(itemIndex, totalItems, "custom-folders", false));

            var acc = fileSystemScanner.ScanCustomFolders(customFolders);

            var notes = acc.BuildNotes();
            var status = acc.LocationsAttempted == 0 && acc.LocationsSkippedByDrive > 0
                ? ScanItemStatus.Skipped
                : ScanItemStatus.Completed;

            itemResults.Add(new ScanItemResult("custom-folders", acc.Bytes, acc.Files, status, notes));

            progress?.Report(new ScanProgress(itemIndex, totalItems, "custom-folders", true));
        }

        return new ScanResult(itemResults, driveInfos);
    }

    private ItemAccumulator ScanItem(CleanupItem item, FileSystemScanner scanner, IReadOnlyList<string> selectedDrives, CancellationToken cancellationToken)
    {
        // Admin check
        if (item.RequiresAdmin && !_platform.IsAdministrator)
        {
            var acc = new ItemAccumulator(item.Id);
            acc.AddNote("Requires administrator rights.");
            return acc;
        }

        // Non-Windows check for Windows-specific handlers
        if (!_platform.IsWindows && IsWindowsOnlyHandler(item.Handler))
        {
            var acc = new ItemAccumulator(item.Id);
            acc.AddNote("Not supported on this platform.");
            acc.HadError = true;
            return acc;
        }

        return item.Handler switch
        {
            CleanupHandlerKind.Files => scanner.ScanFilesItem(item),
            CleanupHandlerKind.BrowserCache => scanner.ScanBrowserCacheItem(item),
            CleanupHandlerKind.RecycleBin => ScanRecycleBin(item, selectedDrives, cancellationToken),
            CleanupHandlerKind.Dism => ScanDism(item, cancellationToken),
            CleanupHandlerKind.Appx => ScanAppx(item, scanner, cancellationToken),
            CleanupHandlerKind.Powercfg => ScanPowercfg(item),
            CleanupHandlerKind.CustomFolder => ScanCustomFolderManifestItem(item),
            _ => ScanUnsupportedHandler(item),
        };
    }

    private static bool IsWindowsOnlyHandler(CleanupHandlerKind handler)
    {
        return handler is CleanupHandlerKind.Dism or CleanupHandlerKind.Appx or CleanupHandlerKind.Powercfg;
    }

    private ItemAccumulator ScanRecycleBin(CleanupItem item, IReadOnlyList<string> selectedDrives, CancellationToken cancellationToken)
    {
        var acc = new ItemAccumulator(item.Id);

        if (!_platform.IsWindows)
        {
            acc.AddNote("Recycle Bin is only available on Windows.");
            return acc;
        }

        foreach (var drive in selectedDrives)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var driveRoot = drive + ":\\";
            var state = _platform.QueryRecycleBin(driveRoot);

            if (state.Succeeded)
            {
                if (state.SizeBytes > 0)
                {
                    acc.AddBytes(state.SizeBytes);
                    acc.Files += state.ItemCount;
                }
            }
            else
            {
                acc.AddNote($"Recycle Bin query failed for {drive}:\\: {state.Error}");
            }
        }

        return acc;
    }

    private ItemAccumulator ScanDism(CleanupItem item, CancellationToken cancellationToken)
    {
        var acc = new ItemAccumulator(item.Id);

        if (!_platform.IsWindows)
        {
            acc.AddNote("DISM is only available on Windows.");
            acc.HadError = true;
            return acc;
        }

        try
        {
            var result = _platform.RunProcess("dism.exe", "/Online /Cleanup-Image /AnalyzeComponentStore", TimeSpan.FromMinutes(15), cancellationToken);
            if (!result.Succeeded)
            {
                acc.AddNote($"DISM analysis failed: {result.Error}");
                acc.HadError = true;
                return acc;
            }

            var (backupsSize, cacheSize) = DismOutputParser.ParseAnalyzeComponentStore(result.Output);
            var total = backupsSize + cacheSize;

            if (total > 0)
            {
                acc.AddBytes(total);
                acc.IncrementFiles(); // Count as 1 "file" for reporting purposes
            }

            if (backupsSize > 0)
            {
                acc.AddNote($"Backups and Disabled Features: {FormatBytes(backupsSize)}");
            }
            if (cacheSize > 0)
            {
                acc.AddNote($"Cache and Temporary Data: {FormatBytes(cacheSize)}");
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            acc.AddNote($"DISM analysis error: {ex.Message}");
            acc.HadError = true;
        }

        return acc;
    }

    private ItemAccumulator ScanAppx(CleanupItem item, FileSystemScanner scanner, CancellationToken cancellationToken)
    {
        var acc = new ItemAccumulator(item.Id);

        if (!_platform.IsWindows)
        {
            acc.AddNote("AppX is only available on Windows.");
            acc.HadError = true;
            return acc;
        }

        try
        {
            // Get registered package full names
            var psCommand = "Get-AppxPackage -AllUsers | ForEach-Object { $_.PackageFullName }";
            var result = _platform.RunProcess("powershell.exe", $"-NoProfile -NonInteractive -Command \"{psCommand}\"", TimeSpan.FromMinutes(2), cancellationToken);

            if (!result.Succeeded)
            {
                acc.AddNote($"Failed to get registered AppX packages: {result.Error}");
                acc.HadError = true;
                return acc;
            }

            var registeredPackages = new HashSet<string>(result.Output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries), StringComparer.OrdinalIgnoreCase);

            // Scan WindowsApps directory
            var programFiles = _platform.GetEnvironmentVariable("PROGRAMFILES") ?? @"C:\Program Files";
            var windowsAppsPath = Path.Combine(programFiles, "WindowsApps");

            if (!Directory.Exists(windowsAppsPath))
            {
                acc.AddNote("WindowsApps directory not found.");
                return acc;
            }

            string[] dirs;
            try
            {
                dirs = Directory.GetDirectories(windowsAppsPath);
            }
            catch (Exception ex)
            {
                acc.AddNote($"Failed to enumerate WindowsApps: {ex.Message}");
                acc.HadError = true;
                return acc;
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
                    continue; // Registered package, not a leftover
                }

                // Unregistered package directory - scan it using the shared scanner (with dedupe)
                scanner.ScanDirectory(acc, dir, true, Array.Empty<string>(), Array.Empty<string>());
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            acc.AddNote($"AppX scan error: {ex.Message}");
            acc.HadError = true;
        }

        return acc;
    }

    private ItemAccumulator ScanPowercfg(CleanupItem item)
    {
        var acc = new ItemAccumulator(item.Id);

        if (!_platform.IsWindows)
        {
            acc.AddNote("Hibernation file is only available on Windows.");
            return acc;
        }

        var systemDrive = _platform.GetEnvironmentVariable("SYSTEMDRIVE") ?? "C:";
        var driveLetter = PathSafety.GetDriveLetter(systemDrive);
        if (driveLetter is null)
        {
            driveLetter = "C";
        }

        var hiberfilPath = Path.Combine(driveLetter + ":\\", "hiberfil.sys");

        if (File.Exists(hiberfilPath))
        {
            try
            {
                var fi = new FileInfo(hiberfilPath);
                acc.AddBytes(fi.Length);
                acc.IncrementFiles();
            }
            catch
            {
                acc.AddNote("Could not read hiberfil.sys size.");
            }
        }
        else
        {
            acc.AddNote("Hibernation is not enabled (hiberfil.sys not found).");
        }

        return acc;
    }

    private ItemAccumulator ScanCustomFolderManifestItem(CleanupItem item)
    {
        var acc = new ItemAccumulator(item.Id);
        acc.AddNote("Custom folder items are driven by the scan request, not the manifest.");
        return acc;
    }

    private ItemAccumulator ScanUnsupportedHandler(CleanupItem item)
    {
        var acc = new ItemAccumulator(item.Id);
        acc.AddNote($"Handler '{item.Handler}' is not supported by the scanner.");
        acc.HadError = true;
        return acc;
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
        // Last part should contain __ (double underscore for publisher)
        return name.Contains("__");
    }

    private static string FormatBytes(long bytes)
    {
        if (bytes < 1024) return $"{bytes} bytes";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:F1} KB";
        if (bytes < 1024 * 1024 * 1024) return $"{bytes / (1024.0 * 1024):F1} MB";
        return $"{bytes / (1024.0 * 1024 * 1024):F1} GB";
    }
}