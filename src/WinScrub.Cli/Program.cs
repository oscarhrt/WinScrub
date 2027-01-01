using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using WinScrub.Core.Cleaning;
using WinScrub.Core.Manifest;
using WinScrub.Core.Platform;
using WinScrub.Core.Resources;
using WinScrub.Core.Safety;
using WinScrub.Core.Scanning;
using WinScrub.Core.Storage;

namespace WinScrub.Cli;

internal static class Program
{
    private static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        try
        {
            var parsed = CommandLine.Parse(args);
            return Run(parsed);
        }
        catch (CliUsageException ex)
        {
            Console.Error.WriteLine(ex.Message);
            Console.Error.WriteLine("Run 'cli.winscrub help' to see the available commands.");
            return ExitCodes.InvalidArguments;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            return ExitCodes.GeneralFailure;
        }
    }

    private static int Run(ParsedCommand parsed)
    {
        if (parsed.HelpRequested)
        {
            Help.WriteCommand(parsed.Name);
            return ExitCodes.Success;
        }

        switch (parsed.Name)
        {
            case "":
            case "help":
                Help.WriteGeneral();
                return ExitCodes.Success;
            case "scan":
                return RunScan(parsed);
            case "clean":
                return RunClean(parsed);
            case "list-items":
                return RunListItems(parsed);
            case "history":
                return RunHistory(parsed);
            case "config":
                return RunConfig(parsed);
            case "update":
                return RunUpdate(parsed);
            case "version":
                return RunVersion(parsed);
            default:
                Console.Error.WriteLine($"Unknown command '{parsed.Name}'. Run 'cli.winscrub help' to see the available commands.");
                return ExitCodes.InvalidArguments;
        }
    }

    private static CliContext CreateContext()
    {
        var appPaths = AppPaths.Resolve(AppContext.BaseDirectory, Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));
        var settingsStore = new SettingsStore(appPaths.SettingsFilePath);
        var settings = settingsStore.Load();
        return new CliContext(appPaths, settings);
    }

    private sealed record CliContext(AppPaths AppPaths, AppSettings Settings);

    private static IPlatform CreatePlatform()
    {
        return Environment.OSVersion.Platform == PlatformID.Win32NT
            ? new WindowsPlatform()
            : throw new PlatformNotSupportedException("WinScrub only supports Windows.");
    }

    // ------------------------------------------------------------------
    // scan
    // ------------------------------------------------------------------

    private static int RunScan(ParsedCommand parsed)
    {
        var context = CreateContext();
        if (!TryResolveSelection(parsed, context.Settings, out var itemIds, out var drives, out var error))
        {
            Console.Error.WriteLine(error);
            return ExitCodes.InvalidArguments;
        }

        var platform = CreatePlatform();
        var manifest = ManifestLoader.LoadDefault();
        var scanner = new CleanupScanner(manifest, platform);
        var request = new ScanRequest(drives, itemIds, context.Settings.CustomCleanupFolders);

        var json = parsed.HasFlag("json");
        if (!json)
        {
            Console.WriteLine($"Scanning {drives.Length} drive(s) across {itemIds.Length + (context.Settings.CustomCleanupFolders.Count > 0 ? 1 : 0)} item(s)...");
        }

        var progress = json ? null : new Progress<ScanProgress>(p =>
        {
            if (p.Completed)
            {
                Console.Error.WriteLine($"[{p.ItemIndex}/{p.ItemCount}] {DescribeItem(p.ItemId)}");
            }
        });
        try
        {
            var result = scanner.ScanAsync(request, progress, CancellationToken.None).GetAwaiter().GetResult();

            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(ScanPayload(result, drives), CliFormat.JsonOptions));
            }
            else
            {
                WriteScanTable(result, drives);
            }

            return ExitCodes.Success;
        }
        catch (ArgumentException ex)
        {
            Console.Error.WriteLine(ex.Message);
            return ExitCodes.InvalidArguments;
        }
    }

    private static void WriteScanTable(ScanResult result, string[] drives)
    {
        Console.WriteLine();
        Console.WriteLine($"{"Item",-40} {"Risk",-10} {"Files",10} {"Reclaimable",16}");
        Console.WriteLine(new string('-', 80));
        foreach (var item in result.Items)
        {
            var title = DescribeItem(item.ItemId);
            var manifestItem = ManifestLoader.LoadDefault().FindItem(item.ItemId);
            var risk = manifestItem is null ? "-" : CliFormat.RiskText(manifestItem.Risk);
            Console.WriteLine($"{title,-40} {risk,-10} {item.FileCount,10} {CliFormat.FormatBytes(item.ReclaimableBytes),16}");
        }

        Console.WriteLine(new string('-', 80));
        Console.WriteLine($"Total: {CliFormat.FormatBytes(result.TotalReclaimableBytes)} across {CliFormat.Files(result.TotalFileCount)}");
        Console.WriteLine();
        foreach (var drive in result.Drives)
        {
            Console.WriteLine($"Drive {drive.Letter}: {CliFormat.FormatBytes(drive.FreeBytes)} free of {CliFormat.FormatBytes(drive.TotalBytes)}");
        }
    }

    private static object ScanPayload(ScanResult result, string[] drives)
    {
        return new
        {
            drives = drives,
            items = result.Items.Select(i => new
            {
                id = i.ItemId,
                title = DescribeItem(i.ItemId),
                reclaimableBytes = i.ReclaimableBytes,
                fileCount = i.FileCount,
                status = i.Status.ToString().ToLowerInvariant(),
                notes = i.Notes,
            }),
            totals = new
            {
                reclaimableBytes = result.TotalReclaimableBytes,
                fileCount = result.TotalFileCount,
            },
            driveInfo = result.Drives.Select(d => new
            {
                letter = d.Letter,
                totalBytes = d.TotalBytes,
                freeBytes = d.FreeBytes,
                available = d.Available,
            }),
        };
    }

    // ------------------------------------------------------------------
    // clean
    // ------------------------------------------------------------------

    private static int RunClean(ParsedCommand parsed)
    {
        var context = CreateContext();
        if (!TryResolveSelection(parsed, context.Settings, out var itemIds, out var drives, out var error))
        {
            Console.Error.WriteLine(error);
            return ExitCodes.InvalidArguments;
        }

        var platform = CreatePlatform();
        var manifest = ManifestLoader.LoadDefault();
        var cleaner = new CleanupCleaner(manifest, platform);
        var json = parsed.HasFlag("json");
        var interactive = !parsed.HasFlag("yes") && !json;
        var confirmed = parsed.HasFlag("yes");

        var request = new CleanRequest(drives, itemIds, context.Settings.CustomCleanupFolders);

        var progress = json ? null : new Progress<CleanProgress>(p =>
        {
            if (p.Completed)
            {
                Console.Error.WriteLine($"[{p.ItemIndex}/{p.ItemCount}] {DescribeItem(p.ItemId)}");
            }
        });

        try
        {
            // Preview pass: scan first so the user can confirm before deleting.
            var scanner = new CleanupScanner(manifest, platform);
            var scanResult = scanner.ScanAsync(new ScanRequest(drives, itemIds, context.Settings.CustomCleanupFolders), null, CancellationToken.None).GetAwaiter().GetResult();

            if (!confirmed)
            {
                if (!json)
                {
                    WriteScanTable(scanResult, drives);
                }
                else
                {
                    Console.WriteLine(JsonSerializer.Serialize(ScanPayload(scanResult, drives), CliFormat.JsonOptions));
                }

                if (interactive)
                {
                    Console.Write("Proceed with cleaning? [y/N]: ");
                    var answer = Console.ReadLine();
                    if (!string.Equals(answer?.Trim(), "y", StringComparison.OrdinalIgnoreCase))
                    {
                        Console.WriteLine("Cancelled.");
                        return ExitCodes.UserCancelled;
                    }
                    confirmed = true;
                }
                else
                {
                    // Non-interactive without --yes: print preview only.
                    return ExitCodes.Success;
                }
            }

            if (!platform.IsAdministrator && !json)
            {
                Console.Error.WriteLine("Warning: not running as administrator; some items will be skipped.");
            }

            RestorePointHistory restorePoint;
            if (interactive)
            {
                Console.Write("Create a system restore point first? [Y/n]: ");
                var answer = Console.ReadLine();
                var skip = string.Equals(answer?.Trim(), "n", StringComparison.OrdinalIgnoreCase);
                restorePoint = skip
                    ? new RestorePointHistory { Attempted = false, Succeeded = false, Message = "Skipped by user." }
                    : TryCreateRestorePoint();
            }
            else
            {
                restorePoint = TryCreateRestorePoint();
            }

            if (!restorePoint.Succeeded && interactive)
            {
                Console.Write("Restore point failed. Continue anyway? [y/N]: ");
                var answer = Console.ReadLine();
                if (!string.Equals(answer?.Trim(), "y", StringComparison.OrdinalIgnoreCase))
                {
                    Console.WriteLine("Cancelled.");
                    return ExitCodes.UserCancelled;
                }
            }

            var result = cleaner.CleanAsync(request, progress, CancellationToken.None).GetAwaiter().GetResult();

            var runId = Guid.NewGuid().ToString("N");
            var record = BuildHistoryRecord(runId, "standard", platform.IsAdministrator, restorePoint, result);
            var historyStore = new HistoryStore(context.AppPaths.HistoryFilePath);
            historyStore.Append(record);
            historyStore.Prune(context.Settings.HistoryRetentionDays, DateTime.UtcNow);

            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(CleanPayload(result, restorePoint), CliFormat.JsonOptions));
            }
            else
            {
                WriteCleanSummary(result, restorePoint, context.AppPaths);
            }

            return ExitCodes.Success;
        }
        catch (ArgumentException ex)
        {
            Console.Error.WriteLine(ex.Message);
            return ExitCodes.InvalidArguments;
        }
    }

    private static RestorePointHistory TryCreateRestorePoint()
    {
        try
        {
            var service = new WindowsRestorePointService();
            var outcome = service.TryCreate("WinScrub cleaning run");
            return new RestorePointHistory { Attempted = true, Succeeded = outcome.Succeeded, Message = outcome.Message };
        }
        catch (Exception ex)
        {
            return new RestorePointHistory { Attempted = true, Succeeded = false, Message = ex.Message };
        }
    }

    private static void WriteCleanSummary(CleanResult result, RestorePointHistory restorePoint, AppPaths appPaths)
    {
        Console.WriteLine();
        Console.WriteLine("Cleaning complete.");
        Console.WriteLine($"  Bytes cleaned:      {CliFormat.FormatBytes(result.TotalBytesCleaned)}");
        Console.WriteLine($"  Files cleaned:      {result.TotalFilesCleaned}");
        if (result.TotalFilesSkipped > 0)
        {
            Console.WriteLine($"  Files skipped:      {result.TotalFilesSkipped}");
        }
        if (result.TotalFilesFailed > 0)
        {
            Console.WriteLine($"  Files failed:       {result.TotalFilesFailed}");
        }
        Console.WriteLine($"  Restore point:      {(restorePoint.Succeeded ? "created" : "failed")} — {restorePoint.Message}");
        Console.WriteLine($"  History written to: {appPaths.HistoryFilePath}");

        var failures = result.Items.Where(i => i.Status == CleanItemStatus.Failed).ToList();
        if (failures.Count > 0)
        {
            Console.WriteLine();
            Console.Error.WriteLine("The following items reported failures:");
            foreach (var item in failures)
            {
                Console.Error.WriteLine($"  {DescribeItem(item.ItemId)} — {string.Join("; ", item.Notes)}");
            }
        }
    }

    private static object CleanPayload(CleanResult result, RestorePointHistory restorePoint)
    {
        return new
        {
            totals = new
            {
                bytesCleaned = result.TotalBytesCleaned,
                filesCleaned = result.TotalFilesCleaned,
                filesSkipped = result.TotalFilesSkipped,
                filesFailed = result.TotalFilesFailed,
            },
            restorePoint = new
            {
                attempted = restorePoint.Attempted,
                succeeded = restorePoint.Succeeded,
                message = restorePoint.Message,
            },
            items = result.Items.Select(i => new
            {
                id = i.ItemId,
                title = DescribeItem(i.ItemId),
                bytesCleaned = i.BytesCleaned,
                filesCleaned = i.FilesCleaned,
                filesSkipped = i.FilesSkipped,
                filesFailed = i.FilesFailed,
                status = i.Status.ToString().ToLowerInvariant(),
                notes = i.Notes,
            }),
        };
    }

    private static CleanHistoryRecord BuildHistoryRecord(string runId, string mode, bool elevated, RestorePointHistory restorePoint, CleanResult result)
    {
        var items = new List<CleanHistoryItem>();
        var files = new List<CleanHistoryFile>();

        foreach (var item in result.Items)
        {
            items.Add(new CleanHistoryItem
            {
                Id = item.ItemId,
                Title = DescribeItem(item.ItemId),
                Bytes = item.BytesCleaned,
                FilesCleaned = item.FilesCleaned,
                FilesSkipped = item.FilesSkipped,
                FilesFailed = item.FilesFailed,
                Status = item.Status.ToString(),
                Notes = new List<string>(item.Notes),
            });

            if (item.Files is { Count: > 0 })
            {
                foreach (var file in item.Files)
                {
                    files.Add(new CleanHistoryFile
                    {
                        Path = file.Path,
                        Bytes = file.Bytes,
                        Status = file.Status.ToString().ToLowerInvariant(),
                        Reason = file.Reason,
                    });
                }
            }
        }

        return new CleanHistoryRecord
        {
            RunId = runId,
            TimestampUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture),
            Mode = mode,
            Elevated = elevated,
            RestorePoint = restorePoint,
            Bytes = result.TotalBytesCleaned,
            Files = result.TotalFilesCleaned,
            Succeeded = result.TotalFilesCleaned,
            Skipped = result.TotalFilesSkipped,
            Failed = result.TotalFilesFailed,
            Items = items,
            FileEntries = files,
        };
    }

    // ------------------------------------------------------------------
    // list-items
    // ------------------------------------------------------------------

    private static int RunListItems(ParsedCommand parsed)
    {
        var manifest = ManifestLoader.LoadDefault();
        var json = parsed.HasFlag("json");

        if (json)
        {
            var payload = manifest.Items.Select(i => new
            {
                id = i.Id,
                title = DescribeItem(i.Id),
                description = Strings.TryGet(i.DescriptionKey, null),
                risk = CliFormat.RiskText(i.Risk),
                defaultSelected = i.DefaultSelected,
                requiresAdmin = i.RequiresAdmin,
                handler = CliFormat.HandlerText(i.Handler),
            });
            Console.WriteLine(JsonSerializer.Serialize(payload, CliFormat.JsonOptions));
            return ExitCodes.Success;
        }

        Console.WriteLine($"{"Id",-40} {"Risk",-10} {"Admin",-6} Handler");
        Console.WriteLine(new string('-', 90));
        foreach (var item in manifest.Items)
        {
            var admin = item.RequiresAdmin ? "yes" : "no";
            Console.WriteLine($"{item.Id,-40} {CliFormat.RiskText(item.Risk),-10} {admin,-6} {CliFormat.HandlerText(item.Handler)}");
        }

        return ExitCodes.Success;
    }

    // ------------------------------------------------------------------
    // history
    // ------------------------------------------------------------------

    private static int RunHistory(ParsedCommand parsed)
    {
        var context = CreateContext();
        var store = new HistoryStore(context.AppPaths.HistoryFilePath);
        var records = store.ReadAll();

        var limit = 10;
        var limitText = parsed.FirstValue("limit");
        if (limitText is not null && (!int.TryParse(limitText, NumberStyles.None, CultureInfo.InvariantCulture, out limit) || limit < 1))
        {
            Console.Error.WriteLine("Option '--limit' requires a positive integer.");
            return ExitCodes.InvalidArguments;
        }

        var exportPath = parsed.FirstValue("export");
        if (exportPath is not null)
        {
            try
            {
                ExportHistory(records, exportPath);
                Console.WriteLine($"History exported to {exportPath} ({records.Count} record(s)).");
                return ExitCodes.Success;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Failed to export history: {ex.Message}");
                return ExitCodes.GeneralFailure;
            }
        }

        var selected = records.Count > limit ? records.Skip(records.Count - limit).ToList() : records.ToList();
        if (parsed.HasFlag("json"))
        {
            Console.WriteLine(JsonSerializer.Serialize(selected, CliFormat.JsonOptions));
            return ExitCodes.Success;
        }

        Console.WriteLine($"{"Run",-34} {"When (UTC)",-24} {"Bytes",14} {"Files",8} Status");
        Console.WriteLine(new string('-', 92));
        foreach (var record in selected)
        {
            var whenText = DateTime.TryParse(record.TimestampUtc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var when)
                ? when.ToUniversalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
                : record.TimestampUtc;
            Console.WriteLine(
                $"{record.RunId,-34} {whenText,-24} {CliFormat.FormatBytes(record.Bytes),14} {record.Files,8} {(record.Succeeded > 0 ? "completed" : "failed")}");
        }

        return ExitCodes.Success;
    }

    private static void ExportHistory(IReadOnlyList<CleanHistoryRecord> records, string path)
    {
        if (string.Equals(Path.GetExtension(path), ".csv", StringComparison.OrdinalIgnoreCase))
        {
            var builder = new StringBuilder();
            builder.AppendLine("runId,timestampUtc,bytes,files,status");
            foreach (var record in records)
            {
                builder.Append(EscapeCsv(record.RunId)).Append(',');
                builder.Append(record.TimestampUtc).Append(',');
                builder.Append(record.Bytes.ToString(CultureInfo.InvariantCulture)).Append(',');
                builder.Append(record.Files.ToString(CultureInfo.InvariantCulture)).Append(',');
                builder.Append(record.Succeeded > 0 ? "completed" : "failed");
                builder.AppendLine();
            }

            File.WriteAllText(path, builder.ToString(), new UTF8Encoding(false));
            return;
        }

        var json = JsonSerializer.Serialize(records, CliFormat.JsonOptions);
        File.WriteAllText(path, json, new UTF8Encoding(false));
    }

    private static string EscapeCsv(string value)
    {
        if (value.Contains(',') || value.Contains('"') || value.Contains('\n') || value.Contains('\r'))
        {
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }

        return value;
    }

    // ------------------------------------------------------------------
    // config
    // ------------------------------------------------------------------

    private static int RunConfig(ParsedCommand parsed)
    {
        var context = CreateContext();
        var store = new SettingsStore(context.AppPaths.SettingsFilePath);
        var settings = store.Load();
        var positionals = parsed.Positionals;

        if (positionals.Count == 0)
        {
            // Default: list
            return WriteConfigList(settings, parsed.HasFlag("json"));
        }

        var subcommand = positionals[0].ToLowerInvariant();
        switch (subcommand)
        {
            case "list":
                return WriteConfigList(settings, parsed.HasFlag("json"));
            case "get" when positionals.Count >= 2:
            {
                var key = positionals[1];
                if (!AppSettings.TryGetProperty(settings, key, out var value))
                {
                    Console.Error.WriteLine($"Unknown setting '{key}'.");
                    return ExitCodes.InvalidArguments;
                }

                Console.WriteLine(value);
                return ExitCodes.Success;
            }
            case "set" when positionals.Count >= 3:
            {
                var key = positionals[1];
                var value = positionals[2];
                try
                {
                    SettingsStore.SetProperty(settings, key, value);
                }
                catch (ArgumentException ex)
                {
                    Console.Error.WriteLine(ex.Message);
                    return ExitCodes.InvalidArguments;
                }

                store.Save(settings);
                Console.WriteLine($"{key} = {value}");
                return ExitCodes.Success;
            }
            case "reset":
            {
                var defaults = SettingsStore.CreateDefaults();
                store.Save(defaults);
                Console.WriteLine("Settings reset to defaults.");
                return ExitCodes.Success;
            }
            default:
                Console.Error.WriteLine("Usage: cli.winscrub config [list | get <key> | set <key> <value> | reset]");
                return ExitCodes.InvalidArguments;
        }
    }

    private static int WriteConfigList(AppSettings settings, bool json)
    {
        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(settings, CliFormat.JsonOptions));
            return ExitCodes.Success;
        }

        Console.WriteLine($"{"Key",-32} Value");
        Console.WriteLine(new string('-', 70));
        foreach (var key in ConfigKeys)
        {
            AppSettings.TryGetProperty(settings, key, out var value);
            Console.WriteLine($"{key,-32} {value}");
        }

        return ExitCodes.Success;
    }

    private static readonly string[] ConfigKeys =
    {
        "uilanguage", "theme", "defaultcleaningmode", "loglevel", "logdirectory", "updatecheckenabled",
        "updatecheckfrequencyhours", "customcleanupfolders", "historyretentiondays", "telemetryenabled", "telemetryendpoint",
    };

    // ------------------------------------------------------------------
    // update / version
    // ------------------------------------------------------------------

    private static int RunUpdate(ParsedCommand parsed)
    {
        try
        {
            var release = new GitHubReleaseClient("WinScrub-CLI/" + Core.CoreInfo.Version).GetLatestAsync(CancellationToken.None).GetAwaiter().GetResult();
            var current = Core.CoreInfo.Version;
            if (SemVer.IsNewer(release.TagName, current))
            {
                Console.WriteLine($"Update available: {release.TagName} (current {current}).");
                Console.WriteLine(release.HtmlUrl);
            }
            else
            {
                Console.WriteLine($"You are running the latest version ({current}).");
            }

            return ExitCodes.Success;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Update check failed: {ex.Message}");
            return ExitCodes.GeneralFailure;
        }
    }

    private static int RunVersion(ParsedCommand parsed)
    {
        if (parsed.HasFlag("json"))
        {
            Console.WriteLine(JsonSerializer.Serialize(new { product = Core.CoreInfo.ProductName, version = Core.CoreInfo.Version }, CliFormat.JsonOptions));
        }
        else
        {
            Console.WriteLine($"{Core.CoreInfo.ProductName} {Core.CoreInfo.Version}");
        }

        return ExitCodes.Success;
    }

    // ------------------------------------------------------------------
    // shared helpers
    // ------------------------------------------------------------------

    private static bool TryResolveSelection(ParsedCommand parsed, AppSettings settings, out string[] itemIds, out string[] drives, out string? error)
    {
        itemIds = Array.Empty<string>();
        drives = Array.Empty<string>();
        error = null;

        var manifest = ManifestLoader.LoadDefault();

        var hasItems = parsed.ValuesFor("items").Count > 0;
        var hasSafe = parsed.HasFlag("safe");
        var hasAll = parsed.HasFlag("all");

        if (hasSafe && hasAll)
        {
            error = "Options '--safe' and '--all' cannot be combined.";
            return false;
        }

        if (hasItems)
        {
            var requested = parsed.ValuesFor("items")
                .SelectMany(SplitList)
                .Where(s => s.Length > 0)
                .Select(s => s.Trim())
                .ToList();

            var unknown = requested.Where(id => manifest.FindItem(id) is null).ToList();
            if (unknown.Count > 0)
            {
                error = $"Unknown item id(s): {string.Join(", ", unknown)}. Run 'cli.winscrub list-items' to see the available items.";
                return false;
            }

            itemIds = requested.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }
        else if (hasAll)
        {
            itemIds = manifest.Items.Select(i => i.Id).ToArray();
        }
        else
        {
            // Default and --safe: default-selected (safe) items.
            itemIds = manifest.Items.Where(i => i.DefaultSelected).Select(i => i.Id).ToArray();
        }

        var driveValues = parsed.ValuesFor("drive");
        if (driveValues.Count == 0)
        {
            error = "Option '--drive' is required (for example: --drive C).";
            return false;
        }

        var driveLetters = new List<string>();
        foreach (var raw in driveValues.SelectMany(SplitList))
        {
            try
            {
                driveLetters.Add(PathSafety.NormalizeDrive(raw));
            }
            catch (ArgumentException)
            {
                error = $"Invalid drive '{raw}'. Use a single drive letter such as C.";
                return false;
            }
        }

        drives = driveLetters.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        return true;
    }

    private static IEnumerable<string> SplitList(string value)
    {
        return value.Split(new[] { ',', ';', ':' }, StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim());
    }

    private static string DescribeItem(string itemId)
    {
        var manifest = ManifestLoader.LoadDefault();
        var item = manifest.FindItem(itemId);
        if (item is null)
        {
            return itemId;
        }

        return Strings.TryGet(item.TitleKey, null) ?? item.Id;
    }
}
