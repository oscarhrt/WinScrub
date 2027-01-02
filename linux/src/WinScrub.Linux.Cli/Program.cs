using System.Globalization;
using System.Text;
using WinScrub.Linux.Core;
using WinScrub.Linux.Core.Cli;
using WinScrub.Linux.Core.Engine;
using WinScrub.Linux.Core.Manifest;
using WinScrub.Linux.Core.Runtime;
using WinScrub.Linux.Core.Safety;
using WinScrub.Linux.Core.Storage;

namespace WinScrub.Linux.Cli;

/// <summary>Process-level input/output/clock dependencies of the CLI, injectable for tests.</summary>
internal sealed class CliHost
{
    private CliHost(
        TextWriter output,
        TextWriter error,
        TextReader? input,
        bool isInputRedirected,
        IRuntimeEnvironment environment)
    {
        Output = output;
        Error = error;
        Input = input;
        IsInputRedirected = isInputRedirected;
        Environment = environment;
    }

    public TextWriter Output { get; }

    public TextWriter Error { get; }

    public TextReader? Input { get; }

    public bool IsInputRedirected { get; }

    public IRuntimeEnvironment Environment { get; }

    public static CliHost System() => new(
        Console.Out,
        Console.Error,
        Console.IsInputRedirected ? null : Console.In,
        Console.IsInputRedirected,
        SystemRuntimeEnvironment.Instance);

    public static CliHost ForTest(
        TextWriter output,
        TextWriter error,
        TextReader? input,
        IRuntimeEnvironment environment) =>
        new(output, error, input, input is null, environment);
}

/// <summary>
/// Command-line entry point. The process is a thin wrapper around the Core library:
/// it parses arguments, resolves the cleanup selection, runs the engine and maps the
/// outcome to the documented exit codes. It never invokes sudo and never deletes
/// anything for commands other than 'clean'.
/// </summary>
internal static class Program
{
    private static readonly string[] Commands =
        ["scan", "clean", "list-items", "history", "config", "version", "help"];

    private static readonly CommandLineParser.OptionSpec[] ScanSpecs =
    [
        new("safe", false, false),
        new("all", false, false),
        new("items", true, true),
        new("path", true, false),
        new("json", false, false),
        new("help", false, false),
    ];

    private static readonly CommandLineParser.OptionSpec[] CleanSpecs =
    [
        new("yes", false, false),
        new("dry-run", false, false),
        new("accept-risky", false, false),
        new("safe", false, false),
        new("all", false, false),
        new("items", true, true),
        new("path", true, false),
        new("json", false, false),
        new("help", false, false),
    ];

    private static readonly CommandLineParser.OptionSpec[] ListItemsSpecs =
    [
        new("json", false, false),
        new("help", false, false),
    ];

    private static readonly CommandLineParser.OptionSpec[] HistorySpecs =
    [
        new("limit", true, false),
        new("json", false, false),
        new("help", false, false),
    ];

    private static readonly CommandLineParser.OptionSpec[] ConfigSpecs =
    [
        new("json", false, false),
        new("help", false, false),
    ];

    private static readonly CommandLineParser.OptionSpec[] VersionSpecs =
    [
        new("json", false, false),
        new("help", false, false),
    ];

    private static readonly CommandLineParser.OptionSpec[] HelpSpecs =
    [
        new("help", false, false),
    ];

    public static int Main(string[] args)
    {
        if (!Console.IsOutputRedirected)
        {
            try
            {
                Console.OutputEncoding = new UTF8Encoding(false);
            }
            catch (IOException)
            {
                // A console that cannot change its encoding must not stop the command.
            }
        }

        return Run(args, CliHost.System());
    }

    internal static int Run(string[] args, CliHost host)
    {
        try
        {
            return Execute(args, host);
        }
        catch (CliUsageException ex)
        {
            host.Error.WriteLine($"Error: {ex.Message}");
            return ExitCodes.InvalidArguments;
        }
        catch (ManifestValidationException ex)
        {
            host.Error.WriteLine(ex.Message);
            return ExitCodes.GeneralFailure;
        }
        catch (Exception ex)
        {
            host.Error.WriteLine($"Error: {ex.Message}");
            return ExitCodes.GeneralFailure;
        }
    }

    private static int Execute(string[] args, CliHost host)
    {
        if (args.Length == 0)
        {
            host.Output.WriteLine(Help.General);
            return ExitCodes.Success;
        }

        // A leading --help (or help command) always prints help and never touches the manifest.
        if (args[0] is "--help" or "-h")
        {
            host.Output.WriteLine(Help.General);
            return ExitCodes.Success;
        }

        var command = args.FirstOrDefault(a => !a.StartsWith('-')) ?? string.Empty;
        if (command.Length == 0)
        {
            host.Output.WriteLine(Help.General);
            return ExitCodes.Success;
        }

        var parsed = CommandLineParser.Parse(args, SpecsFor(command), Commands);
        if (parsed.HasFlag("help"))
        {
            host.Output.WriteLine(Help.For(parsed.Command));
            return ExitCodes.Success;
        }

        switch (parsed.Command)
        {
            case "scan":
                return RunScan(parsed, host);
            case "clean":
                return RunClean(parsed, host);
            case "list-items":
                return RunListItems(parsed, host);
            case "history":
                return RunHistory(parsed, host);
            case "config":
                return RunConfig(parsed, host);
            case "version":
                return RunVersion(parsed, host);
            case "help":
                return RunHelp(parsed, host);
            default:
                throw new CliUsageException($"Unknown command '{parsed.Command}'. Run 'winscrub help' for the command list.");
        }
    }

    private static IReadOnlyCollection<CommandLineParser.OptionSpec> SpecsFor(string command) => command switch
    {
        "scan" => ScanSpecs,
        "clean" => CleanSpecs,
        "list-items" => ListItemsSpecs,
        "history" => HistorySpecs,
        "config" => ConfigSpecs,
        "version" => VersionSpecs,
        "help" => HelpSpecs,
        _ => ScanSpecs,
    };

    // ------------------------------------------------------------------
    // scan
    // ------------------------------------------------------------------

    private static int RunScan(ParsedCommand parsed, CliHost host)
    {
        var runtime = new CommandContext(host);
        var manifest = LoadManifest(host);
        var selection = ResolveSelection(parsed, manifest);
        var json = parsed.HasFlag("json");
        if (parsed.Positionals.Count > 0)
        {
            throw new CliUsageException($"Unexpected argument '{parsed.Positionals[0]}'.");
        }

        var engine = new CleanupEngine(runtime.Expansion, runtime.Environment);
        runtime.Logger.Debug($"scan selection: {string.Join(", ", selection.Select(i => i.Id))}");
        ScanResult result;
        try
        {
            result = engine.Scan(manifest, selection, parsed.FirstValue("path"));
        }
        catch (SafetyException ex)
        {
            runtime.Logger.Error($"scan failed: {ex.Message}");
            host.Error.WriteLine($"Error: {ex.Message}");
            return ExitCodes.InvalidArguments;
        }

        runtime.Logger.Info($"scan complete: {result.TotalFileCount} file(s), {result.TotalReclaimableBytes} byte(s) reclaimable");
        runtime.Logger.Info($"scan timestamp {result.Timestamp:o}");
        if (json)
        {
            host.Output.WriteLine(CliJson.Serialize(CliJsonMapper.Map(result)));
        }
        else
        {
            WriteScanTable(host.Output, result);
        }

        return result.Items.Any(item => item.Status == ItemStatuses.Error)
            ? ExitCodes.GeneralFailure
            : ExitCodes.Success;
    }

    private static void WriteScanTable(TextWriter output, ScanResult result)
    {
        output.WriteLine("WinScrub Linux CLI - scan (read-only)");
        output.WriteLine();
        output.WriteLine($"{"Item",-24} {"Risk",-9} {"Root",-5} {"Reclaimable",12} {"Files",8}  Status");
        output.WriteLine(new string('-', 90));
        foreach (var item in result.Items)
        {
            var note = item.Note is null ? string.Empty : $"  ({item.Note})";
            output.WriteLine(
                $"{item.ItemId,-24} {CliFormat.RiskText(item.Risk),-9} {(item.RequiresAdmin ? "yes" : "no"),-5} " +
                $"{CliFormat.FormatBytes(item.ReclaimableBytes),12} {item.FileCount,8}  {item.Status}{note}");
        }

        output.WriteLine();
        output.WriteLine($"Total reclaimable: {CliFormat.FormatBytes(result.TotalReclaimableBytes)} in {result.TotalFileCount} file(s)");
        output.WriteLine("scan is read-only. Use 'winscrub clean --yes' to clean.");
    }

    // ------------------------------------------------------------------
    // clean
    // ------------------------------------------------------------------

    private static int RunClean(ParsedCommand parsed, CliHost host)
    {
        var runtime = new CommandContext(host);
        var manifest = LoadManifest(host);
        var selection = ResolveSelection(parsed, manifest);
        var json = parsed.HasFlag("json");
        var yes = parsed.HasFlag("yes");
        var dryRun = parsed.HasFlag("dry-run");
        var extraPath = parsed.FirstValue("path");
        if (parsed.Positionals.Count > 0)
        {
            throw new CliUsageException($"Unexpected argument '{parsed.Positionals[0]}'.");
        }

        var engine = new CleanupEngine(runtime.Expansion, runtime.Environment);
        var acceptRisky = parsed.HasFlag("accept-risky");
        var risky = selection.Where(item => item.Risk != RiskLevel.Safe).ToList();

        // Without --yes and without --dry-run, clean only lists what would be cleaned and
        // exits. Nothing is deleted and no history is written.
        if (!yes && !dryRun)
        {
            ScanResult preview;
            try
            {
                preview = engine.Scan(manifest, selection, extraPath);
            }
            catch (SafetyException ex)
            {
                host.Error.WriteLine($"Error: {ex.Message}");
                return ExitCodes.InvalidArguments;
            }

            if (json)
            {
                host.Output.WriteLine(CliJson.Serialize(CliJsonMapper.Map(preview)));
            }
            else
            {
                host.Output.WriteLine("Preview: nothing was deleted. Re-run with --yes to clean these items:");
                host.Output.WriteLine();
                WriteScanTable(host.Output, preview);
            }

            return preview.Items.Any(item => item.Status == ItemStatuses.Error)
                ? ExitCodes.GeneralFailure
                : ExitCodes.Success;
        }

        // Caution/advanced items need an extra explicit confirmation: the --accept-risky
        // flag, or typing 'yes' at the prompt when stdin is a terminal. Risky items can
        // only be selected through --items or --all in the first place.
        if (!dryRun && risky.Count > 0 && !acceptRisky)
        {
            var riskyIds = string.Join(", ", risky.Select(item => item.Id));
            if (host.IsInputRedirected || host.Input is null)
            {
                host.Error.WriteLine(
                    $"Refusing to clean caution/advanced items ({riskyIds}) without --accept-risky. " +
                    "Pass --accept-risky to confirm, or use --dry-run to simulate.");
                return ExitCodes.InvalidArguments;
            }

            host.Error.Write(
                $"Caution/advanced items selected ({riskyIds}). Type 'yes' to confirm cleaning them: ");
            if (!string.Equals(host.Input.ReadLine()?.Trim(), "yes", StringComparison.Ordinal))
            {
                host.Error.WriteLine("Cancelled.");
                return ExitCodes.UserCancelled;
            }
        }

        if (dryRun && risky.Count > 0)
        {
            runtime.Logger.Info($"dry run with caution/advanced items: {string.Join(", ", risky.Select(item => item.Id))}");
        }

        CleanResult result;
        try
        {
            runtime.Logger.Info($"clean starting: {string.Join(", ", selection.Select(i => i.Id))}; dryRun={dryRun}");
            result = engine.Clean(manifest, selection, extraPath, dryRun);
        }
        catch (SafetyException ex)
        {
            runtime.Logger.Error($"clean failed: {ex.Message}");
            host.Error.WriteLine($"Error: {ex.Message}");
            return ExitCodes.InvalidArguments;
        }

        // History is written for real runs only (not dry runs and not previews).
        if (!dryRun)
        {
            try
            {
                var record = HistoryRecord.FromCleanResult(result, "clean");
                var store = new HistoryStore(runtime.Expansion.AppPaths.HistoryFile);
                store.Append(record);
                store.Prune(runtime.Settings.HistoryRetentionRuns);
                runtime.Logger.Info($"history appended: {record.RunId}");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                runtime.Logger.Warning($"history could not be written: {ex.Message}");
                host.Error.WriteLine($"Warning: history could not be written: {ex.Message}");
            }
        }

        runtime.Logger.Info($"clean complete: {result.TotalFilesCleaned} file(s), {result.TotalBytesCleaned} byte(s)");

        if (json)
        {
            host.Output.WriteLine(CliJson.Serialize(CliJsonMapper.Map(result)));
        }
        else
        {
            WriteCleanTable(host.Output, result, dryRun);
        }

        var hasErrorItems = result.Items.Any(item => item.Status == ItemStatuses.Error);
        if (hasErrorItems || result.TotalFilesFailed > 0)
        {
            return ExitCodes.GeneralFailure;
        }

        var requiresRoot = !dryRun && result.Items.Any(item => item.Status == ItemStatuses.RequiresRoot);
        if (requiresRoot)
        {
            return ExitCodes.AdministratorRequired;
        }

        return ExitCodes.Success;
    }

    private static void WriteCleanTable(TextWriter output, CleanResult result, bool dryRun)
    {
        output.WriteLine(dryRun ? "WinScrub Linux CLI - clean (dry run, nothing deleted)" : "WinScrub Linux CLI - clean");
        output.WriteLine();
        output.WriteLine($"{"Item",-24} {"Risk",-9} {"Cleaned",12} {"Files",8} {"Skipped",8} {"Failed",8}  Status");
        output.WriteLine(new string('-', 100));
        foreach (var item in result.Items)
        {
            var note = item.Note is null ? string.Empty : $"  ({item.Note})";
            output.WriteLine(
                $"{item.ItemId,-24} {CliFormat.RiskText(item.Risk),-9} " +
                $"{CliFormat.FormatBytes(item.BytesCleaned),12} {item.FilesCleaned,8} {item.FilesSkipped,8} {item.FilesFailed,8}  {item.Status}{note}");
            foreach (var file in item.Files.Where(file => file.Status is FileStatuses.Failed or FileStatuses.Skipped))
            {
                output.WriteLine($"    {CliFormat.FileStatusText(file.Status)}: {file.Path} ({file.Reason})");
            }
        }

        output.WriteLine();
        output.WriteLine(
            $"{(dryRun ? "Would clean" : "Cleaned")} {CliFormat.FormatBytes(result.TotalBytesCleaned)} in {result.TotalFilesCleaned} file(s); " +
            $"{result.TotalFilesSkipped} skipped, {result.TotalFilesFailed} failed.");
        if (dryRun)
        {
            output.WriteLine("Dry run: nothing was deleted and no history was written.");
        }
    }

    // ------------------------------------------------------------------
    // list-items
    // ------------------------------------------------------------------

    private static int RunListItems(ParsedCommand parsed, CliHost host)
    {
        if (parsed.Positionals.Count > 0)
        {
            throw new CliUsageException($"Unexpected argument '{parsed.Positionals[0]}'.");
        }

        var manifest = LoadManifest(host);
        var items = manifest.Items.Select(item => new ItemListJson(
            item.Id,
            CliFormat.ItemTitle(item.Id),
            CliFormat.ItemDescription(item.Id),
            CliFormat.RiskText(item.Risk),
            item.DefaultSelected,
            item.RequiresAdmin,
            CliFormat.HandlerText(item.Handler),
            item.ExclusiveGroup,
            item.Parameters)).ToList();

        if (parsed.HasFlag("json"))
        {
            host.Output.WriteLine(CliJson.Serialize(items));
            return ExitCodes.Success;
        }

        host.Output.WriteLine($"{"Id",-22} {"Risk",-9} {"Default",-8} {"Root",-5} {"Handler",-8} Title");
        host.Output.WriteLine(new string('-', 110));
        foreach (var item in items)
        {
            host.Output.WriteLine(
                $"{item.Id,-22} {item.Risk,-9} {(item.DefaultSelected ? "yes" : "no"),-8} " +
                $"{(item.RequiresAdmin ? "yes" : "no"),-5} {item.Handler,-8} {item.Title}");
        }

        host.Output.WriteLine();
        host.Output.WriteLine("Only safe items are selected by default. Use --items <id,...> or --all to select caution/advanced items.");
        return ExitCodes.Success;
    }

    // ------------------------------------------------------------------
    // history
    // ------------------------------------------------------------------

    private static int RunHistory(ParsedCommand parsed, CliHost host)
    {
        if (parsed.Positionals.Count > 0)
        {
            throw new CliUsageException($"Unexpected argument '{parsed.Positionals[0]}'.");
        }

        var limit = 10;
        var limitText = parsed.FirstValue("limit");
        if (limitText is not null &&
            (!int.TryParse(limitText, NumberStyles.None, CultureInfo.InvariantCulture, out limit) || limit < 1))
        {
            host.Error.WriteLine("Option '--limit' requires a positive integer.");
            return ExitCodes.InvalidArguments;
        }

        var runtime = new CommandContext(host);
        var store = new HistoryStore(runtime.Expansion.AppPaths.HistoryFile);
        var records = store.ReadAll();
        var selected = records.Count > limit ? records.Skip(records.Count - limit).ToList() : records.ToList();

        if (parsed.HasFlag("json"))
        {
            host.Output.WriteLine(CliJson.Serialize(selected));
            return ExitCodes.Success;
        }

        if (selected.Count == 0)
        {
            host.Output.WriteLine($"No history yet ({runtime.Expansion.AppPaths.HistoryFile}).");
            return ExitCodes.Success;
        }

        host.Output.WriteLine($"{"Run",-34} {"When (UTC)",-21} {"Dry",-4} {"Bytes",12} {"Files",7} {"Skipped",8} {"Failed",7} Root");
        host.Output.WriteLine(new string('-', 110));
        foreach (var record in selected)
        {
            var whenText = DateTimeOffset.TryParse(record.TimestampUtc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var when)
                ? when.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
                : record.TimestampUtc;
            host.Output.WriteLine(
                $"{record.RunId,-34} {whenText,-21} {(record.DryRun ? "yes" : "no"),-4} " +
                $"{CliFormat.FormatBytes(record.BytesCleaned),12} {record.FilesCleaned,7} {record.FilesSkipped,8} {record.FilesFailed,7} {(record.IsRoot ? "yes" : "no")}");
        }

        host.Output.WriteLine();
        host.Output.WriteLine($"History: {store.Path}");
        return ExitCodes.Success;
    }

    // ------------------------------------------------------------------
    // config
    // ------------------------------------------------------------------

    private static int RunConfig(ParsedCommand parsed, CliHost host)
    {
        var runtime = new CommandContext(host);
        var store = new SettingsStore(runtime.Expansion.AppPaths.ConfigFile);
        var loaded = store.Load();
        var settings = loaded.Settings;
        if (loaded.Warning is not null)
        {
            runtime.Logger.Warning(loaded.Warning);
            host.Error.WriteLine($"Warning: {loaded.Warning}");
        }

        var positionals = parsed.Positionals;
        if (positionals.Count == 0)
        {
            return WriteConfigList(host.Output, settings, parsed.HasFlag("json"));
        }

        var subcommand = positionals[0].ToLowerInvariant();
        switch (subcommand)
        {
            case "list" when positionals.Count == 1:
                return WriteConfigList(host.Output, settings, parsed.HasFlag("json"));
            case "get" when positionals.Count == 2:
            {
                var key = positionals[1];
                if (!SettingsKeys.All.Contains(key, StringComparer.Ordinal))
                {
                    host.Error.WriteLine($"Unknown setting '{key}'. Valid keys: {string.Join(", ", SettingsKeys.All)}.");
                    return ExitCodes.InvalidArguments;
                }

                var value = SettingsKeys.Get(settings, key);
                if (parsed.HasFlag("json"))
                {
                    host.Output.WriteLine(CliJson.Serialize(new Dictionary<string, string> { [key] = value }));
                }
                else
                {
                    host.Output.WriteLine(value);
                }

                return ExitCodes.Success;
            }
            case "set" when positionals.Count == 3:
            {
                var key = positionals[1];
                var value = positionals[2];
                try
                {
                    SettingsKeys.Set(settings, key, value);
                }
                catch (ArgumentException ex)
                {
                    host.Error.WriteLine(ex.Message);
                    return ExitCodes.InvalidArguments;
                }

                store.Save(settings);
                host.Output.WriteLine($"{key} = {value}");
                return ExitCodes.Success;
            }
            case "reset" when positionals.Count == 1:
                store.Save(AppSettings.Defaults());
                host.Output.WriteLine("Settings reset to defaults.");
                return ExitCodes.Success;
            default:
                host.Error.WriteLine("Usage: winscrub config [list | get <key> | set <key> <value> | reset]");
                return ExitCodes.InvalidArguments;
        }
    }

    private static int WriteConfigList(TextWriter output, AppSettings settings, bool json)
    {
        if (json)
        {
            output.WriteLine(CliJson.Serialize(settings));
            return ExitCodes.Success;
        }

        output.WriteLine($"{"Key",-24} Value");
        output.WriteLine(new string('-', 60));
        foreach (var key in SettingsKeys.All)
        {
            output.WriteLine($"{key,-24} {SettingsKeys.Get(settings, key)}");
        }

        return ExitCodes.Success;
    }

    // ------------------------------------------------------------------
    // help / version
    // ------------------------------------------------------------------

    private static int RunHelp(ParsedCommand parsed, CliHost host)
    {
        if (parsed.Positionals.Count == 0)
        {
            host.Output.WriteLine(Help.General);
            return ExitCodes.Success;
        }

        var target = parsed.Positionals[0];
        if (!Commands.Contains(target, StringComparer.Ordinal))
        {
            throw new CliUsageException($"Unknown command '{target}'. Run 'winscrub help' for the command list.");
        }

        host.Output.WriteLine(Help.For(target));
        return ExitCodes.Success;
    }

    private static int RunVersion(ParsedCommand parsed, CliHost host)
    {
        if (parsed.HasFlag("json"))
        {
            host.Output.WriteLine(CliJson.Serialize(new Dictionary<string, string>
            {
                ["product"] = CoreInfo.ProductName,
                ["version"] = CoreInfo.Version,
            }));
        }
        else
        {
            host.Output.WriteLine($"{CoreInfo.ProductName} {CoreInfo.Version}");
        }

        return ExitCodes.Success;
    }

    // ------------------------------------------------------------------
    // shared helpers
    // ------------------------------------------------------------------

    /// <summary>
    /// Loads the built-in manifest, or the file named by WINSCRUB_MANIFEST when set. The
    /// override is meant for tests and advanced users; it does not relax the path checks.
    /// </summary>
    private static CleanupManifest LoadManifest(CliHost host)
    {
        var overridePath = host.Environment.GetEnvironmentVariable("WINSCRUB_MANIFEST");
        if (host.Environment.IsRoot && !string.IsNullOrWhiteSpace(overridePath))
        {
            throw new CliUsageException("WINSCRUB_MANIFEST is not allowed when running as root.");
        }

        return string.IsNullOrWhiteSpace(overridePath)
            ? ManifestLoader.LoadDefault()
            : ManifestLoader.LoadFile(overridePath);
    }

    private static IReadOnlyList<CleanupItem> ResolveSelection(ParsedCommand parsed, CleanupManifest manifest)
    {
        var itemIds = parsed.ValuesFor("items")
            .SelectMany(SplitList)
            .Where(id => id.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var options = new SelectionOptions(parsed.HasFlag("safe"), parsed.HasFlag("all"), itemIds);
        return ItemSelection.Resolve(manifest, options);
    }

    private static IEnumerable<string> SplitList(string value) =>
        value.Split(new[] { ',', ';', ':' }, StringSplitOptions.RemoveEmptyEntries).Select(part => part.Trim());

    /// <summary>Resolves XDG paths, settings and the leveled logger for one command invocation.</summary>
    private sealed class CommandContext
    {
        public CommandContext(CliHost host)
        {
            Environment = host.Environment;
            Expansion = ExpansionContext.Create(Environment);
            var settingsStore = new SettingsStore(Expansion.AppPaths.ConfigFile);
            Settings = settingsStore.Load().Settings;
            Logger = new FileLogger(Expansion.AppPaths.DefaultLogDirectory, Settings.ParsedLogLevel(), Settings.LogRetentionDays);
            Logger.PruneOldLogs();
            Logger.Info($"winscrub {CoreInfo.Version} command starting (root={Environment.IsRoot})");
        }

        public IRuntimeEnvironment Environment { get; }

        public ExpansionContext Expansion { get; }

        public AppSettings Settings { get; }

        public FileLogger Logger { get; }
    }
}
