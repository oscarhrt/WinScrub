using System.Text.Json;
using WinScrub.Linux.Core.Engine;
using WinScrub.Linux.Core.Manifest;
using WinScrub.Linux.Core.Storage;

namespace WinScrub.Linux.Tests;

public class StorageTests
{
    private static HistoryRecord CreateRecord(string runId, DateTimeOffset timestamp, int files = 1)
    {
        var clean = new CleanResult(
            runId,
            timestamp,
            false,
            false,
            [
                new CleanItemResult(
                    "user-cache", "User Cache", RiskLevel.Safe, false, 10, files, 0, 0, ItemStatuses.Ok, null,
                    [
                        new FileResult("/tmp/home/.cache/a", 10, FileStatuses.Deleted, "deleted"),
                    ]),
            ],
            10,
            files,
            0,
            0);
        return HistoryRecord.FromCleanResult(clean, "clean");
    }

    [Fact]
    public void History_append_writes_one_json_line_per_run()
    {
        using var workspace = new TempWorkspace();
        var store = new HistoryStore(workspace.HistoryFile);

        store.Append(CreateRecord("run-1", new DateTimeOffset(2027, 1, 1, 10, 0, 0, TimeSpan.Zero)));
        store.Append(CreateRecord("run-2", new DateTimeOffset(2027, 1, 2, 10, 0, 0, TimeSpan.Zero)));

        var lines = File.ReadAllLines(workspace.HistoryFile);
        Assert.Equal(2, lines.Length);
        using var document = JsonDocument.Parse(lines[0]);
        var root = document.RootElement;
        Assert.Equal("run-1", root.GetProperty("runId").GetString());
        Assert.Equal("2027-01-01T10:00:00.000Z", root.GetProperty("timestampUtc").GetString());
        Assert.Equal("clean", root.GetProperty("command").GetString());
        var file = root.GetProperty("items")[0].GetProperty("files")[0];
        Assert.Equal("/tmp/home/.cache/a", file.GetProperty("path").GetString());
        Assert.Equal(10, file.GetProperty("bytes").GetInt64());
        Assert.Equal("deleted", file.GetProperty("status").GetString());
        Assert.Equal("deleted", file.GetProperty("reason").GetString());
    }

    [Fact]
    public void History_read_skips_blank_and_malformed_lines()
    {
        using var workspace = new TempWorkspace();
        Directory.CreateDirectory(workspace.DataDirectory);
        var record = CreateRecord("run-1", new DateTimeOffset(2027, 1, 1, 10, 0, 0, TimeSpan.Zero));
        File.WriteAllLines(workspace.HistoryFile,
        [
            "{ not json",
            string.Empty,
            JsonSerializer.Serialize(record),
            "{\"runId\":\"broken\"}",
        ]);
        var store = new HistoryStore(workspace.HistoryFile);

        var records = store.ReadAll();

        Assert.Single(records);
        Assert.Equal("run-1", records[0].RunId);
    }

    [Fact]
    public void History_read_returns_empty_when_missing()
    {
        using var workspace = new TempWorkspace();
        var store = new HistoryStore(workspace.HistoryFile);

        Assert.Empty(store.ReadAll());
    }

    [Fact]
    public void History_prune_keeps_the_newest_runs()
    {
        using var workspace = new TempWorkspace();
        var store = new HistoryStore(workspace.HistoryFile);
        for (var i = 0; i < 5; i++)
        {
            store.Append(CreateRecord($"run-{i}", new DateTimeOffset(2027, 1, 1, 0, i, 0, TimeSpan.Zero)));
        }

        var removed = store.Prune(2);

        Assert.Equal(3, removed);
        var records = store.ReadAll();
        Assert.Equal(["run-3", "run-4"], records.Select(record => record.RunId).ToArray());
    }

    [Fact]
    public void History_prune_with_zero_keeps_everything()
    {
        using var workspace = new TempWorkspace();
        var store = new HistoryStore(workspace.HistoryFile);
        store.Append(CreateRecord("run-1", new DateTimeOffset(2027, 1, 1, 10, 0, 0, TimeSpan.Zero)));

        Assert.Equal(0, store.Prune(0));
        Assert.Single(store.ReadAll());
    }

    [Fact]
    public void Settings_load_returns_defaults_when_missing()
    {
        using var workspace = new TempWorkspace();
        var store = new SettingsStore(Path.Combine(workspace.ConfigDirectory, "config.json"));

        var loaded = store.Load();

        Assert.False(loaded.Exists);
        Assert.Null(loaded.Warning);
        Assert.Equal("info", loaded.Settings.LogLevel);
        Assert.Equal(30, loaded.Settings.LogRetentionDays);
        Assert.Equal(0, loaded.Settings.HistoryRetentionRuns);
    }

    [Fact]
    public void Settings_save_and_load_round_trip()
    {
        using var workspace = new TempWorkspace();
        var path = Path.Combine(workspace.ConfigDirectory, "config.json");
        var store = new SettingsStore(path);
        var settings = AppSettings.Defaults();
        settings.LogLevel = "debug";
        settings.LogRetentionDays = 7;
        settings.HistoryRetentionRuns = 100;

        store.Save(settings);
        var loaded = store.Load();

        Assert.True(loaded.Exists);
        Assert.Null(loaded.Warning);
        Assert.Equal("debug", loaded.Settings.LogLevel);
        Assert.Equal(7, loaded.Settings.LogRetentionDays);
        Assert.Equal(100, loaded.Settings.HistoryRetentionRuns);
        Assert.True(File.Exists(path));
    }

    [Fact]
    public void Settings_invalid_file_falls_back_to_defaults_with_a_warning()
    {
        using var workspace = new TempWorkspace();
        var path = Path.Combine(workspace.ConfigDirectory, "config.json");
        Directory.CreateDirectory(workspace.ConfigDirectory);
        File.WriteAllText(path, "{ not json");
        var store = new SettingsStore(path);

        var loaded = store.Load();

        Assert.True(loaded.Exists);
        Assert.NotNull(loaded.Warning);
        Assert.Contains("is invalid", loaded.Warning, StringComparison.Ordinal);
        Assert.Equal("info", loaded.Settings.LogLevel);
    }

    [Fact]
    public void Settings_out_of_range_values_are_rejected()
    {
        using var workspace = new TempWorkspace();
        var path = Path.Combine(workspace.ConfigDirectory, "config.json");
        Directory.CreateDirectory(workspace.ConfigDirectory);
        File.WriteAllText(path, """{ "schemaVersion": 1, "logLevel": "info", "logRetentionDays": -1, "historyRetentionRuns": 0 }""");
        var store = new SettingsStore(path);

        var loaded = store.Load();

        Assert.NotNull(loaded.Warning);
        Assert.Equal(30, loaded.Settings.LogRetentionDays);
    }

    [Fact]
    public void Settings_keys_validate_input()
    {
        var settings = AppSettings.Defaults();

        SettingsKeys.Set(settings, "logLevel", "warn");
        Assert.Equal("warning", settings.LogLevel);
        SettingsKeys.Set(settings, "logRetentionDays", "0");
        Assert.Equal(0, settings.LogRetentionDays);
        SettingsKeys.Set(settings, "historyRetentionRuns", "100000");
        Assert.Equal(100000, settings.HistoryRetentionRuns);

        Assert.Throws<ArgumentException>(() => SettingsKeys.Set(settings, "logLevel", "verbose"));
        Assert.Throws<ArgumentException>(() => SettingsKeys.Set(settings, "logRetentionDays", "-1"));
        Assert.Throws<ArgumentException>(() => SettingsKeys.Set(settings, "logRetentionDays", "3651"));
        Assert.Throws<ArgumentException>(() => SettingsKeys.Set(settings, "historyRetentionRuns", "abc"));
        Assert.Throws<ArgumentException>(() => SettingsKeys.Set(settings, "unknown", "1"));
        Assert.Equal("info", SettingsKeys.Get(AppSettings.Defaults(), "logLevel"));
    }

    [Fact]
    public void Logger_writes_respecting_the_minimum_level()
    {
        using var workspace = new TempWorkspace();
        var directory = workspace.PathOf("home/.local/state/winscrub/logs");
        var logger = new FileLogger(directory, LogLevel.Info, 30);

        logger.Debug("debug message");
        logger.Info("info message");
        logger.Warning("warning message");
        logger.Error("error message");

        var files = Directory.GetFiles(directory, "winscrub-*.log");
        var file = Assert.Single(files);
        var text = File.ReadAllText(file);
        Assert.DoesNotContain("debug message", text, StringComparison.Ordinal);
        Assert.Contains("[INFO] info message", text, StringComparison.Ordinal);
        Assert.Contains("[WARNING] warning message", text, StringComparison.Ordinal);
        Assert.Contains("[ERROR] error message", text, StringComparison.Ordinal);
        Assert.True(logger.IsEnabled(LogLevel.Info));
        Assert.False(logger.IsEnabled(LogLevel.Debug));
    }

    [Fact]
    public void Logger_prunes_old_log_files_only()
    {
        using var workspace = new TempWorkspace();
        var directory = workspace.PathOf("home/.local/state/winscrub/logs");
        Directory.CreateDirectory(directory);
        var oldLog = Path.Combine(directory, "winscrub-20200101.log");
        var newLog = Path.Combine(directory, "winscrub-20990101.log");
        var unrelated = Path.Combine(directory, "other.txt");
        File.WriteAllText(oldLog, "old");
        File.WriteAllText(newLog, "new");
        File.WriteAllText(unrelated, "other");
        File.SetLastWriteTimeUtc(oldLog, DateTime.UtcNow.AddDays(-60));
        var logger = new FileLogger(directory, LogLevel.Info, 30);

        var removed = logger.PruneOldLogs();

        Assert.Equal(1, removed);
        Assert.False(File.Exists(oldLog));
        Assert.True(File.Exists(newLog));
        Assert.True(File.Exists(unrelated));
    }

    [Fact]
    public void Logger_does_not_throw_when_the_directory_is_unusable()
    {
        using var workspace = new TempWorkspace();
        var blocker = workspace.WriteFile("home/blocked", "file");
        var logger = new FileLogger(Path.Combine(blocker, "logs"), LogLevel.Info, 30);

        logger.Info("this cannot be written");

        Assert.Equal(0, logger.PruneOldLogs());
    }
}
