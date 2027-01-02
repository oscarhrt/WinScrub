using System.Globalization;
using System.Text.Json;
using WinScrub.Linux.Cli;
using WinScrub.Linux.Core;
using WinScrub.Linux.Core.Engine;
using WinScrub.Linux.Core.Runtime;

namespace WinScrub.Linux.Tests;

/// <summary>End-to-end CLI tests that run Program.Run against a throwaway HOME tree.</summary>
public class CliTests
{
    private static (int ExitCode, string Output, string Error) Run(
        TempWorkspace workspace,
        FakeEnvironment environment,
        string[] args,
        string? input = null,
        string? manifestJson = null)
    {
        if (manifestJson is not null)
        {
            var manifestPath = workspace.PathOf("manifest.json");
            File.WriteAllText(manifestPath, manifestJson);
            environment.Set("WINSCRUB_MANIFEST", manifestPath);
        }

        var output = new StringWriter(CultureInfo.InvariantCulture);
        var error = new StringWriter(CultureInfo.InvariantCulture);
        var reader = input is null ? null : new StringReader(input);
        var host = CliHost.ForTest(output, error, reader, environment);
        var exitCode = Program.Run(args, host);
        return (exitCode, output.ToString(), error.ToString());
    }

    private static (int ExitCode, string Output, string Error) RunDefault(
        TempWorkspace workspace,
        FakeEnvironment environment,
        params string[] args) =>
        Run(workspace, environment, args);

    [Fact]
    public void No_arguments_shows_general_help()
    {
        using var workspace = new TempWorkspace();
        var environment = workspace.CreateEnvironment();

        var (exitCode, output, error) = RunDefault(workspace, environment);

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Contains("Usage:", output, StringComparison.Ordinal);
        Assert.Contains("scan", output, StringComparison.Ordinal);
        Assert.Equal(string.Empty, error);
    }

    [Theory]
    [InlineData("scan")]
    [InlineData("clean")]
    [InlineData("list-items")]
    [InlineData("history")]
    [InlineData("config")]
    [InlineData("version")]
    [InlineData("help")]
    public void Every_command_supports_help(string command)
    {
        using var workspace = new TempWorkspace();
        var environment = workspace.CreateEnvironment();

        var (exitCode, output, error) = RunDefault(workspace, environment, command, "--help");

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Contains("Usage:", output, StringComparison.Ordinal);
        Assert.Equal(string.Empty, error);
    }

    [Fact]
    public void Help_command_accepts_a_command_name()
    {
        using var workspace = new TempWorkspace();
        var environment = workspace.CreateEnvironment();

        var (exitCode, output, _) = RunDefault(workspace, environment, "help", "clean");

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Contains("winscrub clean", output, StringComparison.Ordinal);
    }

    [Fact]
    public void Unknown_command_is_rejected_with_exit_code_2()
    {
        using var workspace = new TempWorkspace();
        var environment = workspace.CreateEnvironment();

        var (exitCode, _, error) = RunDefault(workspace, environment, "frobnicate");

        Assert.Equal(ExitCodes.InvalidArguments, exitCode);
        Assert.Contains("Unknown command", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Unknown_option_is_rejected_with_exit_code_2()
    {
        using var workspace = new TempWorkspace();
        var environment = workspace.CreateEnvironment();

        var (exitCode, _, error) = RunDefault(workspace, environment, "scan", "--bogus");

        Assert.Equal(ExitCodes.InvalidArguments, exitCode);
        Assert.Contains("Unknown option", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Version_prints_product_and_version()
    {
        using var workspace = new TempWorkspace();
        var environment = workspace.CreateEnvironment();

        var (exitCode, output, _) = RunDefault(workspace, environment, "version");

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Equal($"{CoreInfo.ProductName} {CoreInfo.Version}", output.Trim());
    }

    [Fact]
    public void Version_json_has_product_and_version()
    {
        using var workspace = new TempWorkspace();
        var environment = workspace.CreateEnvironment();

        var (exitCode, output, _) = RunDefault(workspace, environment, "version", "--json");

        Assert.Equal(ExitCodes.Success, exitCode);
        using var document = JsonDocument.Parse(output);
        Assert.Equal(CoreInfo.ProductName, document.RootElement.GetProperty("product").GetString());
        Assert.Equal(CoreInfo.Version, document.RootElement.GetProperty("version").GetString());
    }

    [Fact]
    public void List_items_lists_the_builtin_manifest()
    {
        using var workspace = new TempWorkspace();
        var environment = workspace.CreateEnvironment();

        var (exitCode, output, _) = RunDefault(workspace, environment, "list-items");

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Contains("user-cache", output, StringComparison.Ordinal);
        Assert.Contains("trash", output, StringComparison.Ordinal);
        Assert.Contains("developer-caches", output, StringComparison.Ordinal);
    }

    [Fact]
    public void List_items_json_has_nine_items_and_the_expected_fields()
    {
        using var workspace = new TempWorkspace();
        var environment = workspace.CreateEnvironment();

        var (exitCode, output, _) = RunDefault(workspace, environment, "list-items", "--json");

        Assert.Equal(ExitCodes.Success, exitCode);
        using var document = JsonDocument.Parse(output);
        Assert.Equal(JsonValueKind.Array, document.RootElement.ValueKind);
        Assert.Equal(9, document.RootElement.GetArrayLength());
        var first = document.RootElement[0];
        Assert.Equal("user-cache", first.GetProperty("id").GetString());
        Assert.Equal("safe", first.GetProperty("risk").GetString());
        Assert.True(first.GetProperty("defaultSelected").GetBoolean());
        Assert.Equal("files", first.GetProperty("handler").GetString());
        Assert.Equal(JsonValueKind.Object, first.GetProperty("parameters").ValueKind);
        Assert.Contains("title", first.EnumerateObject().Select(property => property.Name));
        Assert.Contains("description", first.EnumerateObject().Select(property => property.Name));
        Assert.Contains("requiresAdmin", first.EnumerateObject().Select(property => property.Name));
    }

    [Fact]
    public void Scan_is_read_only_and_reports_reclaimable_space()
    {
        using var workspace = new TempWorkspace();
        var environment = workspace.CreateEnvironment();
        var file = workspace.WriteFile("home/testroot/a.tmp", "hello");
        var manifest = TestManifests.FilesItem("""{ "path": "$HOME/testroot" }""");

        var (exitCode, output, error) = Run(workspace, environment, ["scan"], manifestJson: manifest);

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Equal(string.Empty, error);
        Assert.True(File.Exists(file));
        Assert.Contains("scan is read-only", output, StringComparison.Ordinal);
        Assert.Contains("5 B", output, StringComparison.Ordinal);
    }

    [Fact]
    public void Scan_json_emits_the_expected_shape()
    {
        using var workspace = new TempWorkspace();
        var environment = workspace.CreateEnvironment();
        workspace.WriteFile("home/testroot/a.tmp", "hello");
        var manifest = TestManifests.FilesItem("""{ "path": "$HOME/testroot" }""");

        var (exitCode, output, _) = Run(workspace, environment, ["scan", "--json"], manifestJson: manifest);

        Assert.Equal(ExitCodes.Success, exitCode);
        using var document = JsonDocument.Parse(output);
        var root = document.RootElement;
        Assert.Equal(5, root.GetProperty("totalReclaimableBytes").GetInt64());
        Assert.Equal(1, root.GetProperty("totalFileCount").GetInt32());
        Assert.False(root.GetProperty("isRoot").GetBoolean());
        Assert.Equal("test-cache", root.GetProperty("items")[0].GetProperty("id").GetString());
        Assert.Equal("ok", root.GetProperty("items")[0].GetProperty("status").GetString());
    }

    [Fact]
    public void Clean_without_yes_only_previews_and_deletes_nothing()
    {
        using var workspace = new TempWorkspace();
        var environment = workspace.CreateEnvironment();
        var file = workspace.WriteFile("home/testroot/a.tmp", "hello");
        var manifest = TestManifests.FilesItem("""{ "path": "$HOME/testroot" }""");

        var (exitCode, output, error) = Run(workspace, environment, ["clean"], manifestJson: manifest);

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Equal(string.Empty, error);
        Assert.True(File.Exists(file));
        Assert.Contains("Preview: nothing was deleted", output, StringComparison.Ordinal);
        Assert.False(File.Exists(workspace.HistoryFile));
    }

    [Fact]
    public void Clean_without_yes_and_json_only_previews()
    {
        using var workspace = new TempWorkspace();
        var environment = workspace.CreateEnvironment();
        var file = workspace.WriteFile("home/testroot/a.tmp", "hello");
        var manifest = TestManifests.FilesItem("""{ "path": "$HOME/testroot" }""");

        var (exitCode, output, _) = Run(workspace, environment, ["clean", "--json"], manifestJson: manifest);

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.True(File.Exists(file));
        using var document = JsonDocument.Parse(output);
        Assert.Equal(5, document.RootElement.GetProperty("totalReclaimableBytes").GetInt64());
    }

    [Fact]
    public void Clean_with_yes_deletes_files_and_writes_history()
    {
        using var workspace = new TempWorkspace();
        var environment = workspace.CreateEnvironment();
        var file = workspace.WriteFile("home/testroot/a.tmp", "hello");
        var manifest = TestManifests.FilesItem("""{ "path": "$HOME/testroot" }""");

        var (exitCode, output, error) = Run(workspace, environment, ["clean", "--yes"], manifestJson: manifest);

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Equal(string.Empty, error);
        Assert.False(File.Exists(file));
        Assert.Contains("Cleaned 5 B", output, StringComparison.Ordinal);

        Assert.True(File.Exists(workspace.HistoryFile));
        var lines = File.ReadAllLines(workspace.HistoryFile);
        var line = Assert.Single(lines);
        using var record = JsonDocument.Parse(line);
        Assert.Equal("clean", record.RootElement.GetProperty("command").GetString());
        Assert.False(record.RootElement.GetProperty("dryRun").GetBoolean());
        Assert.Equal(5, record.RootElement.GetProperty("bytesCleaned").GetInt64());
        var historyFile = record.RootElement.GetProperty("items")[0].GetProperty("files")[0];
        Assert.Equal(file, historyFile.GetProperty("path").GetString());
        Assert.Equal(5, historyFile.GetProperty("bytes").GetInt64());
        Assert.Equal("deleted", historyFile.GetProperty("status").GetString());
        Assert.Equal("deleted", historyFile.GetProperty("reason").GetString());
    }

    [Fact]
    public void Clean_dry_run_deletes_nothing_and_writes_no_history()
    {
        using var workspace = new TempWorkspace();
        var environment = workspace.CreateEnvironment();
        var file = workspace.WriteFile("home/testroot/a.tmp", "hello");
        var manifest = TestManifests.FilesItem("""{ "path": "$HOME/testroot" }""");

        var (exitCode, output, _) = Run(workspace, environment, ["clean", "--dry-run"], manifestJson: manifest);

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.True(File.Exists(file));
        Assert.Contains("Dry run: nothing was deleted", output, StringComparison.Ordinal);
        Assert.False(File.Exists(workspace.HistoryFile));
    }

    [Fact]
    public void Clean_dry_run_with_yes_deletes_nothing()
    {
        using var workspace = new TempWorkspace();
        var environment = workspace.CreateEnvironment();
        var file = workspace.WriteFile("home/testroot/a.tmp", "hello");
        var manifest = TestManifests.FilesItem("""{ "path": "$HOME/testroot" }""");

        var (exitCode, _, _) = Run(workspace, environment, ["clean", "--yes", "--dry-run"], manifestJson: manifest);

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.True(File.Exists(file));
        Assert.False(File.Exists(workspace.HistoryFile));
    }

    [Fact]
    public void Clean_with_items_selects_only_the_named_items()
    {
        using var workspace = new TempWorkspace();
        var environment = workspace.CreateEnvironment();
        var first = workspace.WriteFile("home/one/a.tmp", "1");
        var second = workspace.WriteFile("home/two/b.tmp", "1");
        var manifest = """
            {
              "schemaVersion": 1,
              "items": [
                { "id": "one", "titleKey": "Item.one.Title", "descriptionKey": "Item.one.Description",
                  "risk": "safe", "defaultSelected": true, "requiresAdmin": false, "handler": "files",
                  "parameters": { "locations": [ { "path": "$HOME/one" } ] } },
                { "id": "two", "titleKey": "Item.two.Title", "descriptionKey": "Item.two.Description",
                  "risk": "safe", "defaultSelected": true, "requiresAdmin": false, "handler": "files",
                  "parameters": { "locations": [ { "path": "$HOME/two" } ] } }
              ]
            }
            """;

        var (exitCode, _, _) = Run(workspace, environment, ["clean", "--yes", "--items", "two"], manifestJson: manifest);

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.True(File.Exists(first));
        Assert.False(File.Exists(second));
    }

    [Fact]
    public void Clean_with_all_selects_every_item_after_accept_risky()
    {
        using var workspace = new TempWorkspace();
        var environment = workspace.CreateEnvironment();
        var safeFile = workspace.WriteFile("home/safe/a.tmp", "1");
        var riskyFile = workspace.WriteFile("home/risky/b.tmp", "1");
        var manifest = """
            {
              "schemaVersion": 1,
              "items": [
                { "id": "safe-item", "titleKey": "Item.safe-item.Title", "descriptionKey": "Item.safe-item.Description",
                  "risk": "safe", "defaultSelected": true, "requiresAdmin": false, "handler": "files",
                  "parameters": { "locations": [ { "path": "$HOME/safe" } ] } },
                { "id": "risky-item", "titleKey": "Item.risky-item.Title", "descriptionKey": "Item.risky-item.Description",
                  "risk": "caution", "defaultSelected": false, "requiresAdmin": false, "handler": "files",
                  "parameters": { "locations": [ { "path": "$HOME/risky" } ] } }
              ]
            }
            """;

        var (exitCode, _, _) = Run(workspace, environment, ["clean", "--yes", "--all", "--accept-risky"], manifestJson: manifest);

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.False(File.Exists(safeFile));
        Assert.False(File.Exists(riskyFile));
    }

    [Fact]
    public void Clean_with_safe_selects_every_safe_item()
    {
        using var workspace = new TempWorkspace();
        var environment = workspace.CreateEnvironment();
        var safeFile = workspace.WriteFile("home/safe/a.tmp", "1");
        var riskyFile = workspace.WriteFile("home/risky/b.tmp", "1");
        var manifest = """
            {
              "schemaVersion": 1,
              "items": [
                { "id": "safe-item", "titleKey": "Item.safe-item.Title", "descriptionKey": "Item.safe-item.Description",
                  "risk": "safe", "defaultSelected": true, "requiresAdmin": false, "handler": "files",
                  "parameters": { "locations": [ { "path": "$HOME/safe" } ] } },
                { "id": "risky-item", "titleKey": "Item.risky-item.Title", "descriptionKey": "Item.risky-item.Description",
                  "risk": "caution", "defaultSelected": false, "requiresAdmin": false, "handler": "files",
                  "parameters": { "locations": [ { "path": "$HOME/risky" } ] } }
              ]
            }
            """;

        var (exitCode, _, _) = Run(workspace, environment, ["clean", "--yes", "--safe"], manifestJson: manifest);

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.False(File.Exists(safeFile));
        Assert.True(File.Exists(riskyFile));
    }

    [Fact]
    public void Clean_with_risky_items_without_accept_risky_is_refused_when_stdin_is_redirected()
    {
        using var workspace = new TempWorkspace();
        var environment = workspace.CreateEnvironment();
        var file = workspace.WriteFile("home/risky/b.tmp", "1");
        var manifest = """
            {
              "schemaVersion": 1,
              "items": [
                { "id": "risky-item", "titleKey": "Item.risky-item.Title", "descriptionKey": "Item.risky-item.Description",
                  "risk": "caution", "defaultSelected": false, "requiresAdmin": false, "handler": "files",
                  "parameters": { "locations": [ { "path": "$HOME/risky" } ] } }
              ]
            }
            """;

        var (exitCode, _, error) = Run(workspace, environment, ["clean", "--yes", "--items", "risky-item"], manifestJson: manifest);

        Assert.Equal(ExitCodes.InvalidArguments, exitCode);
        Assert.Contains("Refusing to clean caution/advanced items", error, StringComparison.Ordinal);
        Assert.True(File.Exists(file));
        Assert.False(File.Exists(workspace.HistoryFile));
    }

    [Fact]
    public void Clean_with_risky_items_prompts_and_accepts_yes()
    {
        using var workspace = new TempWorkspace();
        var environment = workspace.CreateEnvironment();
        var file = workspace.WriteFile("home/risky/b.tmp", "1");
        var manifest = """
            {
              "schemaVersion": 1,
              "items": [
                { "id": "risky-item", "titleKey": "Item.risky-item.Title", "descriptionKey": "Item.risky-item.Description",
                  "risk": "caution", "defaultSelected": false, "requiresAdmin": false, "handler": "files",
                  "parameters": { "locations": [ { "path": "$HOME/risky" } ] } }
              ]
            }
            """;

        var (exitCode, _, error) = Run(
            workspace,
            environment,
            ["clean", "--yes", "--items", "risky-item"],
            input: "yes\n",
            manifestJson: manifest);

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Contains("Type 'yes' to confirm", error, StringComparison.Ordinal);
        Assert.False(File.Exists(file));
    }

    [Fact]
    public void Clean_with_risky_items_prompt_declined_returns_exit_code_4()
    {
        using var workspace = new TempWorkspace();
        var environment = workspace.CreateEnvironment();
        var file = workspace.WriteFile("home/risky/b.tmp", "1");
        var manifest = """
            {
              "schemaVersion": 1,
              "items": [
                { "id": "risky-item", "titleKey": "Item.risky-item.Title", "descriptionKey": "Item.risky-item.Description",
                  "risk": "caution", "defaultSelected": false, "requiresAdmin": false, "handler": "files",
                  "parameters": { "locations": [ { "path": "$HOME/risky" } ] } }
              ]
            }
            """;

        var (exitCode, _, error) = Run(
            workspace,
            environment,
            ["clean", "--yes", "--items", "risky-item"],
            input: "no\n",
            manifestJson: manifest);

        Assert.Equal(ExitCodes.UserCancelled, exitCode);
        Assert.Contains("Cancelled.", error, StringComparison.Ordinal);
        Assert.True(File.Exists(file));
    }

    [Fact]
    public void Clean_dry_run_with_risky_items_needs_no_confirmation()
    {
        using var workspace = new TempWorkspace();
        var environment = workspace.CreateEnvironment();
        var file = workspace.WriteFile("home/risky/b.tmp", "1");
        var manifest = """
            {
              "schemaVersion": 1,
              "items": [
                { "id": "risky-item", "titleKey": "Item.risky-item.Title", "descriptionKey": "Item.risky-item.Description",
                  "risk": "caution", "defaultSelected": false, "requiresAdmin": false, "handler": "files",
                  "parameters": { "locations": [ { "path": "$HOME/risky" } ] } }
              ]
            }
            """;

        var (exitCode, output, _) = Run(
            workspace,
            environment,
            ["clean", "--dry-run", "--items", "risky-item"],
            manifestJson: manifest);

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.True(File.Exists(file));
        Assert.Contains("Dry run", output, StringComparison.Ordinal);
    }

    [Fact]
    public void Unknown_item_id_is_rejected_with_exit_code_2()
    {
        using var workspace = new TempWorkspace();
        var environment = workspace.CreateEnvironment();

        var (exitCode, _, error) = RunDefault(workspace, environment, "scan", "--items", "does-not-exist");

        Assert.Equal(ExitCodes.InvalidArguments, exitCode);
        Assert.Contains("does-not-exist", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Conflicting_selection_flags_are_rejected()
    {
        using var workspace = new TempWorkspace();
        var environment = workspace.CreateEnvironment();

        var (exitCode, _, error) = RunDefault(workspace, environment, "scan", "--all", "--items", "trash");

        Assert.Equal(ExitCodes.InvalidArguments, exitCode);
        Assert.Contains("--all", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Path_option_must_exist()
    {
        using var workspace = new TempWorkspace();
        var environment = workspace.CreateEnvironment();
        var manifest = TestManifests.FilesItem("""{ "path": "$HOME/testroot" }""");
        workspace.WriteFile("home/testroot/a.tmp", "1");

        var (exitCode, _, error) = Run(
            workspace,
            environment,
            ["scan", "--path", workspace.PathOf("home/does-not-exist")],
            manifestJson: manifest);

        Assert.Equal(ExitCodes.InvalidArguments, exitCode);
        Assert.Contains("does not exist", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Path_option_narrows_scan_and_clean()
    {
        using var workspace = new TempWorkspace();
        var environment = workspace.CreateEnvironment();
        var inside = workspace.WriteFile("home/testroot/sub/a.tmp", "1");
        var outside = workspace.WriteFile("home/testroot/b.tmp", "1");
        var manifest = TestManifests.FilesItem("""{ "path": "$HOME/testroot" }""");

        var (exitCode, _, _) = Run(
            workspace,
            environment,
            ["clean", "--yes", "--path", workspace.PathOf("home/testroot/sub")],
            manifestJson: manifest);

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.False(File.Exists(inside));
        Assert.True(File.Exists(outside));
    }

    [Fact]
    public void Requires_root_item_returns_exit_code_3_and_deletes_nothing()
    {
        using var workspace = new TempWorkspace();
        var environment = workspace.CreateEnvironment();
        environment.IsRoot = false;
        var file = workspace.WriteFile("home/testroot/a.tmp", "1");
        var manifest = TestManifests.FilesItem(
            """{ "path": "$HOME/testroot" }""", id: "root-item", risk: "caution", defaultSelected: false, requiresAdmin: true);

        var (exitCode, _, _) = Run(
            workspace,
            environment,
            ["clean", "--yes", "--items", "root-item", "--accept-risky"],
            manifestJson: manifest);

        Assert.Equal(ExitCodes.AdministratorRequired, exitCode);
        Assert.True(File.Exists(file));
    }

    [Fact]
    public void Root_mode_cleans_safe_items_in_the_root_home()
    {
        using var workspace = new TempWorkspace();
        var environment = workspace.CreateEnvironment();
        environment.IsRoot = true;
        environment.RootHome = workspace.Home;
        var file = workspace.WriteFile("home/.cache/root-cache.tmp", "1");

        var (exitCode, _, error) = RunDefault(
            workspace,
            environment,
            "clean", "--yes", "--items", "user-cache");

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Equal(string.Empty, error);
        Assert.False(File.Exists(file));
    }

    [Fact]
    public void Root_mode_rejects_the_manifest_override()
    {
        using var workspace = new TempWorkspace();
        var environment = workspace.CreateEnvironment();
        environment.IsRoot = true;
        environment.RootHome = workspace.Home;
        var manifest = TestManifests.FilesItem("""{ "path": "$HOME/testroot" }""");

        var (exitCode, _, error) = Run(
            workspace,
            environment,
            ["list-items"],
            manifestJson: manifest);

        Assert.Equal(ExitCodes.InvalidArguments, exitCode);
        Assert.Contains("WINSCRUB_MANIFEST is not allowed when running as root", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Missing_journalctl_returns_exit_code_1()
    {
        using var workspace = new TempWorkspace();
        var environment = workspace.CreateEnvironment();
        environment.ExecutableFinder = _ => null;
        var manifest = TestManifests.JournalItem();

        var (exitCode, output, _) = Run(
            workspace,
            environment,
            ["clean", "--yes", "--items", "journal-vacuum", "--accept-risky"],
            manifestJson: manifest);

        Assert.Equal(ExitCodes.GeneralFailure, exitCode);
        Assert.Contains("journalctl is not available at a fixed system path", output, StringComparison.Ordinal);
    }

    [Fact]
    public void Failed_files_return_exit_code_1()
    {
        using var workspace = new TempWorkspace();
        var environment = workspace.CreateEnvironment();
        var runner = (RecordingCommandRunner)environment.CommandRunner;
        runner.Result = new CommandResult(1, string.Empty, "not running as root", true);
        var manifest = TestManifests.JournalItem();

        var (exitCode, _, _) = Run(
            workspace,
            environment,
            ["clean", "--yes", "--items", "journal-vacuum", "--accept-risky"],
            manifestJson: manifest);

        Assert.Equal(ExitCodes.GeneralFailure, exitCode);
    }

    [Fact]
    public void Missing_manifest_override_is_reported_with_exit_code_1()
    {
        using var workspace = new TempWorkspace();
        var environment = workspace.CreateEnvironment();
        environment.Set("WINSCRUB_MANIFEST", workspace.PathOf("no-such-manifest.json"));

        var (exitCode, _, error) = RunDefault(workspace, environment, "list-items");

        Assert.Equal(ExitCodes.GeneralFailure, exitCode);
        Assert.Contains("Manifest validation failed", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Invalid_manifest_override_is_reported_with_exit_code_1()
    {
        using var workspace = new TempWorkspace();
        var environment = workspace.CreateEnvironment();
        var manifestPath = workspace.PathOf("bad.json");
        File.WriteAllText(manifestPath, """{ "schemaVersion": 1, "items": [ { "id": "x" } ] }""");
        environment.Set("WINSCRUB_MANIFEST", manifestPath);

        var (exitCode, _, error) = RunDefault(workspace, environment, "list-items");

        Assert.Equal(ExitCodes.GeneralFailure, exitCode);
        Assert.Contains("Manifest validation failed", error, StringComparison.Ordinal);
    }

    [Fact]
    public void History_is_empty_before_any_clean_run()
    {
        using var workspace = new TempWorkspace();
        var environment = workspace.CreateEnvironment();

        var (exitCode, output, _) = RunDefault(workspace, environment, "history");

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Contains("No history yet", output, StringComparison.Ordinal);
    }

    [Fact]
    public void History_json_returns_the_recent_runs_and_honours_limit()
    {
        using var workspace = new TempWorkspace();
        var environment = workspace.CreateEnvironment();
        workspace.WriteFile("home/testroot/a.tmp", "hello");
        var manifest = TestManifests.FilesItem("""{ "path": "$HOME/testroot" }""");
        Run(workspace, environment, ["clean", "--yes"], manifestJson: manifest);
        workspace.WriteFile("home/testroot/b.tmp", "hello");
        Run(workspace, environment, ["clean", "--yes"], manifestJson: manifest);

        var (exitCode, output, _) = RunDefault(workspace, environment, "history", "--json", "--limit", "1");

        Assert.Equal(ExitCodes.Success, exitCode);
        using var document = JsonDocument.Parse(output);
        Assert.Equal(JsonValueKind.Array, document.RootElement.ValueKind);
        var record = Assert.Single(document.RootElement.EnumerateArray());
        Assert.Equal("clean", record.GetProperty("command").GetString());
        Assert.Equal(5, record.GetProperty("bytesCleaned").GetInt64());
    }

    [Fact]
    public void History_rejects_a_non_positive_limit()
    {
        using var workspace = new TempWorkspace();
        var environment = workspace.CreateEnvironment();

        var (exitCode, _, error) = RunDefault(workspace, environment, "history", "--limit", "0");

        Assert.Equal(ExitCodes.InvalidArguments, exitCode);
        Assert.Contains("positive integer", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Config_list_get_set_and_reset_work()
    {
        using var workspace = new TempWorkspace();
        var environment = workspace.CreateEnvironment();

        var (setExit, setOutput, _) = RunDefault(workspace, environment, "config", "set", "logLevel", "debug");
        Assert.Equal(ExitCodes.Success, setExit);
        Assert.Contains("logLevel = debug", setOutput, StringComparison.Ordinal);

        var (getExit, getOutput, _) = RunDefault(workspace, environment, "config", "get", "logLevel");
        Assert.Equal(ExitCodes.Success, getExit);
        Assert.Equal("debug", getOutput.Trim());

        var (listExit, listOutput, _) = RunDefault(workspace, environment, "config", "list", "--json");
        Assert.Equal(ExitCodes.Success, listExit);
        using (var document = JsonDocument.Parse(listOutput))
        {
            Assert.Equal("debug", document.RootElement.GetProperty("logLevel").GetString());
        }

        var (resetExit, resetOutput, _) = RunDefault(workspace, environment, "config", "reset");
        Assert.Equal(ExitCodes.Success, resetExit);
        Assert.Contains("reset", resetOutput, StringComparison.OrdinalIgnoreCase);

        var (afterResetExit, afterResetOutput, _) = RunDefault(workspace, environment, "config", "get", "logLevel");
        Assert.Equal(ExitCodes.Success, afterResetExit);
        Assert.Equal("info", afterResetOutput.Trim());
    }

    [Fact]
    public void Config_rejects_an_unknown_key_and_an_invalid_value()
    {
        using var workspace = new TempWorkspace();
        var environment = workspace.CreateEnvironment();

        var (unknownExit, _, unknownError) = RunDefault(workspace, environment, "config", "get", "nope");
        Assert.Equal(ExitCodes.InvalidArguments, unknownExit);
        Assert.Contains("Unknown setting", unknownError, StringComparison.Ordinal);

        var (badExit, _, badError) = RunDefault(workspace, environment, "config", "set", "logLevel", "verbose");
        Assert.Equal(ExitCodes.InvalidArguments, badExit);
        Assert.Contains("logLevel", badError, StringComparison.Ordinal);
    }

    [Fact]
    public void Config_get_json_returns_a_single_key_object()
    {
        using var workspace = new TempWorkspace();
        var environment = workspace.CreateEnvironment();

        var (exitCode, output, _) = RunDefault(workspace, environment, "config", "get", "logRetentionDays", "--json");

        Assert.Equal(ExitCodes.Success, exitCode);
        using var document = JsonDocument.Parse(output);
        Assert.Equal("30", document.RootElement.GetProperty("logRetentionDays").GetString());
    }

    [Fact]
    public void Scan_and_clean_support_help_flags_and_positional_errors()
    {
        using var workspace = new TempWorkspace();
        var environment = workspace.CreateEnvironment();

        var (scanExit, scanOutput, _) = RunDefault(workspace, environment, "scan", "--help");
        Assert.Equal(ExitCodes.Success, scanExit);
        Assert.Contains("winscrub scan", scanOutput, StringComparison.Ordinal);

        var (cleanExit, cleanOutput, _) = RunDefault(workspace, environment, "clean", "--help");
        Assert.Equal(ExitCodes.Success, cleanExit);
        Assert.Contains("winscrub clean", cleanOutput, StringComparison.Ordinal);

        var (extraExit, _, extraError) = RunDefault(workspace, environment, "scan", "extra");
        Assert.Equal(ExitCodes.InvalidArguments, extraExit);
        Assert.Contains("Unexpected argument", extraError, StringComparison.Ordinal);
    }

    [Fact]
    public void Clean_prints_skipped_files_with_their_reason()
    {
        using var workspace = new TempWorkspace();
        var environment = workspace.CreateEnvironment();
        var manifest = TestManifests.FilesItem(
            """{ "path": "$HOME/testroot", "deleteRoot": true, "excludeChildren": [ "keep.txt" ] }""");
        workspace.WriteFile("home/testroot/sub/a.tmp", "1");
        var kept = workspace.WriteFile("home/testroot/keep.txt", "1");

        var (exitCode, output, _) = Run(workspace, environment, ["clean", "--yes", "--json"], manifestJson: manifest);

        Assert.Equal(ExitCodes.Success, exitCode);
        using var document = JsonDocument.Parse(output);
        var files = document.RootElement.GetProperty("items")[0].GetProperty("files");
        Assert.Contains(
            files.EnumerateArray(),
            file => file.GetProperty("status").GetString() == "skipped" &&
                    file.GetProperty("reason").GetString() == "directory not empty; left in place");
        Assert.True(File.Exists(kept));
    }
}
