namespace WinScrub.Tests;

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using WinScrub.Core.Storage;

[TestClass]
public sealed class StorageTests
{
    private static string CreateTempDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), "WinScrubTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }

    private static void DeleteDirectory(string directory)
    {
        try
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static string ReadTextWithoutBom(string path)
    {
        var bytes = File.ReadAllBytes(path);
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            Assert.Fail("The file starts with a UTF-8 byte order mark.");
        }

        return Encoding.UTF8.GetString(bytes);
    }

    // ---------------------------------------------------------------- AppPaths

    [TestMethod]
    public void AppPaths_PortableMarker_ResolvesToBaseDirectory()
    {
        var root = CreateTempDirectory();
        try
        {
            var baseDirectory = Path.Combine(root, "app");
            var appData = Path.Combine(root, "appdata");
            Directory.CreateDirectory(baseDirectory);
            File.WriteAllText(Path.Combine(baseDirectory, AppPaths.PortableMarkerFileName), "");

            var paths = AppPaths.Resolve(baseDirectory, appData);

            Assert.IsTrue(paths.IsPortable);
            Assert.AreEqual(baseDirectory, paths.StorageDirectory);
            Assert.AreEqual(Path.Combine(baseDirectory, "WinScrub.config.json"), paths.SettingsFilePath);
            Assert.AreEqual(Path.Combine(baseDirectory, "history.jsonl"), paths.HistoryFilePath);
            Assert.AreEqual(Path.Combine(baseDirectory, "logs"), paths.LogsDirectory);
        }
        finally
        {
            DeleteDirectory(root);
        }
    }

    [TestMethod]
    public void AppPaths_WithoutMarker_ResolvesToAppDataWinScrub()
    {
        var root = CreateTempDirectory();
        try
        {
            var baseDirectory = Path.Combine(root, "app");
            var appData = Path.Combine(root, "appdata");
            Directory.CreateDirectory(baseDirectory);

            var paths = AppPaths.Resolve(baseDirectory, appData);

            Assert.IsFalse(paths.IsPortable);
            Assert.AreEqual(Path.Combine(appData, "WinScrub"), paths.StorageDirectory);
        }
        finally
        {
            DeleteDirectory(root);
        }
    }

    [TestMethod]
    public void AppPaths_RejectsNullAndEmptyArguments()
    {
        Assert.Throws<ArgumentNullException>(() => AppPaths.Resolve(null!, "C:\\data"));
        Assert.Throws<ArgumentNullException>(() => AppPaths.Resolve("C:\\app", null!));
        Assert.Throws<ArgumentException>(() => AppPaths.Resolve("", "C:\\data"));
        Assert.Throws<ArgumentException>(() => AppPaths.Resolve("C:\\app", ""));
        Assert.Throws<ArgumentException>(() => AppPaths.Resolve("   ", "C:\\data"));
        Assert.Throws<ArgumentNullException>(() => new AppPaths(null!, true));
        Assert.Throws<ArgumentException>(() => new AppPaths("", false));
    }

    [TestMethod]
    public void AppPaths_ExplicitStorageDirectory_ExposesExpectedFilePaths()
    {
        var storage = Path.Combine(Path.GetTempPath(), "WinScrubTests-explicit");
        var paths = new AppPaths(storage, isPortable: true);

        Assert.AreEqual(storage, paths.StorageDirectory);
        Assert.IsTrue(paths.IsPortable);
        Assert.AreEqual(Path.Combine(storage, "WinScrub.config.json"), paths.SettingsFilePath);
        Assert.AreEqual(Path.Combine(storage, "history.jsonl"), paths.HistoryFilePath);
        Assert.AreEqual(Path.Combine(storage, "logs"), paths.LogsDirectory);
    }

    // ------------------------------------------------------------- SettingsStore

    [TestMethod]
    public void SettingsStore_MissingFile_ReturnsDefaultsWithoutWarnings()
    {
        var root = CreateTempDirectory();
        try
        {
            var store = new SettingsStore(Path.Combine(root, "WinScrub.config.json"));
            var settings = store.Load();

            AssertDefaults(settings);
            Assert.AreEqual(0, store.LastWarnings.Count);
        }
        finally
        {
            DeleteDirectory(root);
        }
    }

    [TestMethod]
    public void SettingsStore_SaveThenLoad_RoundTripsAllFields()
    {
        var root = CreateTempDirectory();
        try
        {
            var file = Path.Combine(root, "nested", "WinScrub.config.json");
            var store = new SettingsStore(file);
            var settings = new AppSettings
            {
                UiLanguage = "en-US",
                Theme = "dark",
                DefaultCleaningMode = "oneClick",
                LogLevel = LogLevel.Debug,
                LogDirectory = Path.Combine(root, "mylogs"),
                UpdateCheckEnabled = false,
                UpdateCheckFrequencyHours = 12,
                CustomCleanupFolders = new List<string> { Path.Combine(root, "a"), Path.Combine(root, "b") },
                HistoryRetentionDays = 30,
                TelemetryEnabled = true,
                TelemetryEndpoint = "https://example.invalid/telemetry",
            };

            store.Save(settings);
            var loaded = store.Load();

            Assert.AreEqual(0, store.LastWarnings.Count);
            Assert.AreEqual("en-US", loaded.UiLanguage);
            Assert.AreEqual("dark", loaded.Theme);
            Assert.AreEqual("oneClick", loaded.DefaultCleaningMode);
            Assert.AreEqual(LogLevel.Debug, loaded.LogLevel);
            Assert.AreEqual(settings.LogDirectory, loaded.LogDirectory);
            Assert.IsFalse(loaded.UpdateCheckEnabled);
            Assert.AreEqual(12, loaded.UpdateCheckFrequencyHours);
            Assert.AreEqual(2, loaded.CustomCleanupFolders.Count);
            Assert.AreEqual(settings.CustomCleanupFolders[0], loaded.CustomCleanupFolders[0]);
            Assert.AreEqual(settings.CustomCleanupFolders[1], loaded.CustomCleanupFolders[1]);
            Assert.AreEqual(30, loaded.HistoryRetentionDays);
            Assert.IsTrue(loaded.TelemetryEnabled);
            Assert.AreEqual("https://example.invalid/telemetry", loaded.TelemetryEndpoint);
        }
        finally
        {
            DeleteDirectory(root);
        }
    }

    [TestMethod]
    public void SettingsStore_Save_WritesCamelCaseFieldsAndLowercaseLogLevelWithoutBom()
    {
        var root = CreateTempDirectory();
        try
        {
            var file = Path.Combine(root, "WinScrub.config.json");
            var store = new SettingsStore(file);

            store.Save(new AppSettings { LogLevel = LogLevel.Warning });

            var json = ReadTextWithoutBom(file);
            StringAssert.Contains(json, "\"uiLanguage\"");
            StringAssert.Contains(json, "\"defaultCleaningMode\"");
            StringAssert.Contains(json, "\"logLevel\": \"warning\"");
            StringAssert.Contains(json, "\"customCleanupFolders\"");
            StringAssert.Contains(json, "\"telemetryEndpoint\"");
            StringAssert.Contains(json, "\n");
            Assert.IsFalse(json.Contains("\"LogLevel\""));

            using var document = JsonDocument.Parse(json);
            Assert.AreEqual("warning", document.RootElement.GetProperty("logLevel").GetString());
            Assert.AreEqual("system", document.RootElement.GetProperty("uiLanguage").GetString());
        }
        finally
        {
            DeleteDirectory(root);
        }
    }

    [TestMethod]
    public void SettingsStore_CorruptJson_ReturnsDefaultsAndRecordsWarning()
    {
        var root = CreateTempDirectory();
        try
        {
            var file = Path.Combine(root, "WinScrub.config.json");
            File.WriteAllText(file, "{ not valid json", new UTF8Encoding(false));
            var store = new SettingsStore(file);

            var settings = store.Load();

            AssertDefaults(settings);
            Assert.IsTrue(store.LastWarnings.Count > 0);
        }
        finally
        {
            DeleteDirectory(root);
        }
    }

    [TestMethod]
    public void SettingsStore_InvalidFieldType_ReturnsDefaultsAndRecordsWarning()
    {
        var root = CreateTempDirectory();
        try
        {
            var file = Path.Combine(root, "WinScrub.config.json");
            File.WriteAllText(file, "{\"updateCheckFrequencyHours\": \"many\"}", new UTF8Encoding(false));
            var store = new SettingsStore(file);

            var settings = store.Load();

            AssertDefaults(settings);
            Assert.IsTrue(store.LastWarnings.Count > 0);
        }
        finally
        {
            DeleteDirectory(root);
        }
    }

    [TestMethod]
    public void SettingsStore_UnknownProperties_AreIgnored()
    {
        var root = CreateTempDirectory();
        try
        {
            var file = Path.Combine(root, "WinScrub.config.json");
            File.WriteAllText(
                file,
                "{\"futureSetting\": 42, \"theme\": \"light\", \"uiLanguage\": \"de-DE\"}",
                new UTF8Encoding(false));
            var store = new SettingsStore(file);

            var settings = store.Load();

            Assert.AreEqual(0, store.LastWarnings.Count);
            Assert.AreEqual("light", settings.Theme);
            Assert.AreEqual("de-DE", settings.UiLanguage);
            Assert.AreEqual(LogLevel.Info, settings.LogLevel);
        }
        finally
        {
            DeleteDirectory(root);
        }
    }

    [TestMethod]
    public void SettingsStore_LogLevel_IsCaseInsensitive()
    {
        var root = CreateTempDirectory();
        try
        {
            var file = Path.Combine(root, "WinScrub.config.json");
            File.WriteAllText(file, "{\"logLevel\": \"DEBUG\"}", new UTF8Encoding(false));
            var store = new SettingsStore(file);

            var settings = store.Load();

            Assert.AreEqual(LogLevel.Debug, settings.LogLevel);
            Assert.AreEqual(0, store.LastWarnings.Count);
        }
        finally
        {
            DeleteDirectory(root);
        }
    }

    [TestMethod]
    public void SettingsStore_SaveNull_Throws()
    {
        var root = CreateTempDirectory();
        try
        {
            var store = new SettingsStore(Path.Combine(root, "WinScrub.config.json"));
            Assert.Throws<ArgumentNullException>(() => store.Save(null!));
        }
        finally
        {
            DeleteDirectory(root);
        }
    }

    [TestMethod]
    public void SettingsStore_CreateDefaults_ReturnsFreshInstance()
    {
        var first = SettingsStore.CreateDefaults();
        var second = SettingsStore.CreateDefaults();

        Assert.AreNotSame(first, second);
        AssertDefaults(first);
        first.CustomCleanupFolders.Add("C:\\temp");
        Assert.AreEqual(0, second.CustomCleanupFolders.Count);
    }

    private static void AssertDefaults(AppSettings settings)
    {
        Assert.AreEqual("system", settings.UiLanguage);
        Assert.AreEqual("system", settings.Theme);
        Assert.AreEqual("standard", settings.DefaultCleaningMode);
        Assert.AreEqual(LogLevel.Info, settings.LogLevel);
        Assert.AreEqual("", settings.LogDirectory);
        Assert.IsTrue(settings.UpdateCheckEnabled);
        Assert.AreEqual(24, settings.UpdateCheckFrequencyHours);
        Assert.AreEqual(0, settings.CustomCleanupFolders.Count);
        Assert.AreEqual(0, settings.HistoryRetentionDays);
        Assert.IsFalse(settings.TelemetryEnabled);
        Assert.AreEqual("", settings.TelemetryEndpoint);
    }

    // ------------------------------------------------- TryGetProperty / SetProperty

    [TestMethod]
    public void AppSettings_TryGetProperty_ReadsAllKeysInCamelCaseAndKebabCase()
    {
        var settings = new AppSettings
        {
            UiLanguage = "en-US",
            Theme = "dark",
            DefaultCleaningMode = "oneClick",
            LogLevel = LogLevel.Warning,
            LogDirectory = "C:\\logs",
            UpdateCheckEnabled = false,
            UpdateCheckFrequencyHours = 6,
            CustomCleanupFolders = new List<string> { "C:\\a", "D:\\b" },
            HistoryRetentionDays = 14,
            TelemetryEnabled = true,
            TelemetryEndpoint = "https://example.invalid/t",
        };

        Assert.IsTrue(AppSettings.TryGetProperty(settings, "uiLanguage", out var uiLanguage));
        Assert.AreEqual("en-US", uiLanguage);
        Assert.IsTrue(AppSettings.TryGetProperty(settings, "UI-LANGUAGE", out var uiLanguageAlias));
        Assert.AreEqual("en-US", uiLanguageAlias);
        Assert.IsTrue(AppSettings.TryGetProperty(settings, "theme", out var theme));
        Assert.AreEqual("dark", theme);
        Assert.IsTrue(AppSettings.TryGetProperty(settings, "default-cleaning-mode", out var mode));
        Assert.AreEqual("oneClick", mode);
        Assert.IsTrue(AppSettings.TryGetProperty(settings, "logLevel", out var logLevel));
        Assert.AreEqual("warning", logLevel);
        Assert.IsTrue(AppSettings.TryGetProperty(settings, "log-directory", out var logDirectory));
        Assert.AreEqual("C:\\logs", logDirectory);
        Assert.IsTrue(AppSettings.TryGetProperty(settings, "updateCheckEnabled", out var updateCheck));
        Assert.AreEqual("false", updateCheck);
        Assert.IsTrue(AppSettings.TryGetProperty(settings, "update-check-frequency-hours", out var frequency));
        Assert.AreEqual("6", frequency);
        Assert.IsTrue(AppSettings.TryGetProperty(settings, "custom-cleanup-folders", out var folders));
        Assert.AreEqual("C:\\a;D:\\b", folders);
        Assert.IsTrue(AppSettings.TryGetProperty(settings, "historyRetentionDays", out var retention));
        Assert.AreEqual("14", retention);
        Assert.IsTrue(AppSettings.TryGetProperty(settings, "telemetryEnabled", out var telemetry));
        Assert.AreEqual("true", telemetry);
        Assert.IsTrue(AppSettings.TryGetProperty(settings, "telemetry-endpoint", out var endpoint));
        Assert.AreEqual("https://example.invalid/t", endpoint);
        Assert.IsTrue(AppSettings.TryGetProperty(settings, "TELEMETRY_ENDPOINT", out var endpointAlias));
        Assert.AreEqual("https://example.invalid/t", endpointAlias);
    }

    [TestMethod]
    public void AppSettings_TryGetProperty_UnknownKey_ReturnsFalseWithEmptyValue()
    {
        var settings = SettingsStore.CreateDefaults();

        Assert.IsFalse(AppSettings.TryGetProperty(settings, "no-such-setting", out var value));
        Assert.AreEqual("", value);
        Assert.Throws<ArgumentNullException>(() => AppSettings.TryGetProperty(null!, "theme", out _));
    }

    [TestMethod]
    public void AppSettings_TryGetProperty_EmptyList_ReturnsEmptyString()
    {
        var settings = SettingsStore.CreateDefaults();

        Assert.IsTrue(AppSettings.TryGetProperty(settings, "customCleanupFolders", out var value));
        Assert.AreEqual("", value);
    }

    [TestMethod]
    public void SettingsStore_SetProperty_ParsesAndNormalizesValues()
    {
        var settings = SettingsStore.CreateDefaults();

        SettingsStore.SetProperty(settings, "ui-language", "fr-FR");
        SettingsStore.SetProperty(settings, "THEME", "LIGHT");
        SettingsStore.SetProperty(settings, "defaultCleaningMode", "ONECLICK");
        SettingsStore.SetProperty(settings, "logLevel", "Debug");
        SettingsStore.SetProperty(settings, "logDirectory", "");
        SettingsStore.SetProperty(settings, "updateCheckEnabled", "FALSE");
        SettingsStore.SetProperty(settings, "updateCheckFrequencyHours", "12");
        SettingsStore.SetProperty(settings, "custom-cleanup-folders", " C:\\a ; ; D:\\b ");
        SettingsStore.SetProperty(settings, "historyRetentionDays", "0");
        SettingsStore.SetProperty(settings, "telemetryEnabled", "True");
        SettingsStore.SetProperty(settings, "telemetryEndpoint", "https://example.invalid/t");

        Assert.AreEqual("fr-FR", settings.UiLanguage);
        Assert.AreEqual("light", settings.Theme);
        Assert.AreEqual("oneClick", settings.DefaultCleaningMode);
        Assert.AreEqual(LogLevel.Debug, settings.LogLevel);
        Assert.AreEqual("", settings.LogDirectory);
        Assert.IsFalse(settings.UpdateCheckEnabled);
        Assert.AreEqual(12, settings.UpdateCheckFrequencyHours);
        CollectionAssert.AreEqual(new[] { "C:\\a", "D:\\b" }, settings.CustomCleanupFolders);
        Assert.AreEqual(0, settings.HistoryRetentionDays);
        Assert.IsTrue(settings.TelemetryEnabled);
        Assert.AreEqual("https://example.invalid/t", settings.TelemetryEndpoint);
    }

    [TestMethod]
    public void SettingsStore_SetProperty_RoundTripsThroughTryGetProperty()
    {
        var settings = SettingsStore.CreateDefaults();

        SettingsStore.SetProperty(settings, "logLevel", "error");
        SettingsStore.SetProperty(settings, "customCleanupFolders", "C:\\x;D:\\y");

        Assert.IsTrue(AppSettings.TryGetProperty(settings, "logLevel", out var level));
        Assert.AreEqual("error", level);
        Assert.IsTrue(AppSettings.TryGetProperty(settings, "customCleanupFolders", out var folders));
        Assert.AreEqual("C:\\x;D:\\y", folders);
    }

    [TestMethod]
    public void SettingsStore_SetProperty_InvalidKeyOrValue_ThrowsArgumentException()
    {
        var settings = SettingsStore.CreateDefaults();

        Assert.Throws<ArgumentNullException>(() => SettingsStore.SetProperty(null!, "theme", "light"));
        Assert.Throws<ArgumentException>(() => SettingsStore.SetProperty(settings, "no-such-setting", "x"));
        Assert.Throws<ArgumentException>(() => SettingsStore.SetProperty(settings, "theme", "blue"));
        Assert.Throws<ArgumentException>(() => SettingsStore.SetProperty(settings, "defaultCleaningMode", "turbo"));
        Assert.Throws<ArgumentException>(() => SettingsStore.SetProperty(settings, "logLevel", "trace"));
        Assert.Throws<ArgumentException>(() => SettingsStore.SetProperty(settings, "updateCheckEnabled", "yes"));
        Assert.Throws<ArgumentException>(() => SettingsStore.SetProperty(settings, "updateCheckFrequencyHours", "0"));
        Assert.Throws<ArgumentException>(() => SettingsStore.SetProperty(settings, "updateCheckFrequencyHours", "-1"));
        Assert.Throws<ArgumentException>(() => SettingsStore.SetProperty(settings, "updateCheckFrequencyHours", "abc"));
        Assert.Throws<ArgumentException>(() => SettingsStore.SetProperty(settings, "historyRetentionDays", "-1"));
        Assert.Throws<ArgumentException>(() => SettingsStore.SetProperty(settings, "historyRetentionDays", "abc"));
        Assert.Throws<ArgumentException>(() => SettingsStore.SetProperty(settings, "uiLanguage", "  "));
    }

    // -------------------------------------------------------------- HistoryStore

    private static CleanHistoryRecord CreateRecord(string runId, string timestampUtc)
    {
        return new CleanHistoryRecord
        {
            RunId = runId,
            TimestampUtc = timestampUtc,
            Mode = "standard",
            Elevated = true,
            RestorePoint = new RestorePointHistory { Attempted = true, Succeeded = true, Message = "ok" },
            Bytes = 1024,
            Files = 2,
            Succeeded = 1,
            Skipped = 1,
            Failed = 0,
            Items = new List<CleanHistoryItem>
            {
                new CleanHistoryItem
                {
                    Id = "browser-cache",
                    Title = "Browser cache",
                    Bytes = 1024,
                    FilesCleaned = 1,
                    FilesSkipped = 1,
                    Status = "Completed",
                    Notes = new List<string> { "note" },
                },
            },
            FileEntries = new List<CleanHistoryFile>
            {
                new CleanHistoryFile { Path = "C:\\temp\\a.bin", Bytes = 1024, Status = "deleted" },
                new CleanHistoryFile { Path = "C:\\temp\\b.bin", Bytes = 0, Status = "skipped", Reason = "in use" },
            },
        };
    }

    [TestMethod]
    public void HistoryStore_AppendThenReadAll_PreservesOrder()
    {
        var root = CreateTempDirectory();
        try
        {
            var store = new HistoryStore(Path.Combine(root, "nested", "history.jsonl"));
            var now = new DateTime(2026, 12, 31, 12, 0, 0, DateTimeKind.Utc);
            store.Append(CreateRecord("run-1", now.AddDays(-10).ToString("o")));
            store.Append(CreateRecord("run-2", now.AddDays(-1).ToString("o")));
            store.Append(CreateRecord("run-3", now.ToString("o")));

            var records = store.ReadAll();

            Assert.AreEqual(3, records.Count);
            Assert.AreEqual("run-1", records[0].RunId);
            Assert.AreEqual("run-2", records[1].RunId);
            Assert.AreEqual("run-3", records[2].RunId);
            Assert.AreEqual("browser-cache", records[0].Items[0].Id);
            Assert.AreEqual("Browser cache", records[0].Items[0].Title);
            Assert.AreEqual(2, records[0].FileEntries.Count);
            Assert.AreEqual("in use", records[0].FileEntries[1].Reason);
            Assert.IsTrue(records[0].RestorePoint.Attempted);
            Assert.IsTrue(records[0].RestorePoint.Succeeded);

            var lines = ReadTextWithoutBom(store.FilePath).Split('\n');
            Assert.AreEqual(4, lines.Length);
            Assert.AreEqual("", lines[3]);
        }
        finally
        {
            DeleteDirectory(root);
        }
    }

    [TestMethod]
    public void HistoryStore_MissingFile_ReturnsEmpty()
    {
        var root = CreateTempDirectory();
        try
        {
            var store = new HistoryStore(Path.Combine(root, "history.jsonl"));
            Assert.AreEqual(0, store.ReadAll().Count);
        }
        finally
        {
            DeleteDirectory(root);
        }
    }

    [TestMethod]
    public void HistoryStore_CorruptLines_AreSkipped()
    {
        var root = CreateTempDirectory();
        try
        {
            var file = Path.Combine(root, "history.jsonl");
            var store = new HistoryStore(file);
            var now = new DateTime(2026, 12, 31, 12, 0, 0, DateTimeKind.Utc);
            store.Append(CreateRecord("run-1", now.ToString("o")));
            File.AppendAllText(file, "{ this is not json\n", new UTF8Encoding(false));
            File.AppendAllText(file, "\n", new UTF8Encoding(false));
            store.Append(CreateRecord("run-2", now.ToString("o")));

            var records = store.ReadAll();

            Assert.AreEqual(2, records.Count);
            Assert.AreEqual("run-1", records[0].RunId);
            Assert.AreEqual("run-2", records[1].RunId);
        }
        finally
        {
            DeleteDirectory(root);
        }
    }

    [TestMethod]
    public void HistoryStore_AppendNull_Throws()
    {
        var root = CreateTempDirectory();
        try
        {
            var store = new HistoryStore(Path.Combine(root, "history.jsonl"));
            Assert.Throws<ArgumentNullException>(() => store.Append(null!));
        }
        finally
        {
            DeleteDirectory(root);
        }
    }

    [TestMethod]
    public void HistoryStore_ExportJson_IsIndentedAndParsable()
    {
        var record = CreateRecord("run-1", new DateTime(2026, 12, 31, 12, 0, 0, DateTimeKind.Utc).ToString("o"));
        var store = new HistoryStore(Path.Combine(Path.GetTempPath(), "WinScrubTests-unused.jsonl"));

        var json = store.ExportJson(record);

        StringAssert.Contains(json, "\n");
        using var document = JsonDocument.Parse(json);
        Assert.AreEqual("run-1", document.RootElement.GetProperty("runId").GetString());
        Assert.AreEqual("standard", document.RootElement.GetProperty("mode").GetString());
        Assert.AreEqual(1024, document.RootElement.GetProperty("bytes").GetInt64());
        Assert.AreEqual(2, document.RootElement.GetProperty("files").GetInt64());
        Assert.AreEqual(2, document.RootElement.GetProperty("fileEntries").GetArrayLength());
        Assert.AreEqual("browser-cache", document.RootElement.GetProperty("items")[0].GetProperty("id").GetString());
    }

    [TestMethod]
    public void HistoryStore_ExportCsv_EscapesCommasQuotesAndNewlines()
    {
        var record = CreateRecord("run-1", new DateTime(2026, 12, 31, 12, 0, 0, DateTimeKind.Utc).ToString("o"));
        record.FileEntries = new List<CleanHistoryFile>
        {
            new CleanHistoryFile { Path = "C:\\temp\\a,b.txt", Bytes = 5, Status = "deleted" },
            new CleanHistoryFile { Path = "C:\\temp\\say \"hi\".txt", Bytes = 6, Status = "failed", Reason = "line1\nline2" },
        };
        var store = new HistoryStore(Path.Combine(Path.GetTempPath(), "WinScrubTests-unused.jsonl"));

        var csv = store.ExportCsv(record);

        StringAssert.StartsWith(csv, "path,bytes,status,reason\n");
        StringAssert.Contains(csv, "\"C:\\temp\\a,b.txt\",5,deleted,\n");
        StringAssert.Contains(csv, "\"C:\\temp\\say \"\"hi\"\".txt\",6,failed,\"line1\nline2\"\n");
    }

    [TestMethod]
    public void HistoryStore_ExportCsv_WithoutFiles_HasOnlyHeader()
    {
        var record = CreateRecord("run-1", new DateTime(2026, 12, 31, 12, 0, 0, DateTimeKind.Utc).ToString("o"));
        record.FileEntries = new List<CleanHistoryFile>();
        var store = new HistoryStore(Path.Combine(Path.GetTempPath(), "WinScrubTests-unused.jsonl"));

        Assert.AreEqual("path,bytes,status,reason\n", store.ExportCsv(record));
    }

    [TestMethod]
    public void HistoryStore_Prune_RemovesOldRecordsKeepsNewAndUnparsable()
    {
        var root = CreateTempDirectory();
        try
        {
            var store = new HistoryStore(Path.Combine(root, "history.jsonl"));
            var now = new DateTime(2026, 12, 31, 12, 0, 0, DateTimeKind.Utc);
            store.Append(CreateRecord("old", now.AddDays(-10).ToString("o")));
            store.Append(CreateRecord("boundary-old", now.AddDays(-7).AddMinutes(-1).ToString("o")));
            store.Append(CreateRecord("new", now.AddDays(-1).ToString("o")));
            store.Append(CreateRecord("no-timestamp", "not a date"));

            var removed = store.Prune(7, now);

            Assert.AreEqual(2, removed);
            var records = store.ReadAll();
            Assert.AreEqual(2, records.Count);
            Assert.AreEqual("new", records[0].RunId);
            Assert.AreEqual("no-timestamp", records[1].RunId);
        }
        finally
        {
            DeleteDirectory(root);
        }
    }

    [TestMethod]
    public void HistoryStore_PruneZeroOrNegative_DoesNothing()
    {
        var root = CreateTempDirectory();
        try
        {
            var store = new HistoryStore(Path.Combine(root, "history.jsonl"));
            var now = new DateTime(2026, 12, 31, 12, 0, 0, DateTimeKind.Utc);
            store.Append(CreateRecord("old", now.AddDays(-100).ToString("o")));

            Assert.AreEqual(0, store.Prune(0, now));
            Assert.AreEqual(0, store.Prune(-5, now));
            Assert.AreEqual(1, store.ReadAll().Count);
        }
        finally
        {
            DeleteDirectory(root);
        }
    }

    // ---------------------------------------------------------------- FileLogger

    [TestMethod]
    public void FileLogger_BelowMinimumLevel_DoesNotWrite()
    {
        var root = CreateTempDirectory();
        try
        {
            var directory = Path.Combine(root, "logs");
            var logger = new FileLogger(directory, LogLevel.Warning);
            var currentPath = logger.CurrentLogFilePath;

            Assert.IsNotNull(currentPath);
            StringAssert.StartsWith(Path.GetFileName(currentPath), "winscrub-");
            Assert.IsFalse(File.Exists(currentPath));

            logger.Info("ignored");
            logger.Debug("ignored");

            Assert.IsFalse(File.Exists(currentPath));
            Assert.IsFalse(Directory.Exists(directory));
        }
        finally
        {
            DeleteDirectory(root);
        }
    }

    [TestMethod]
    public void FileLogger_Log_WritesLineWithLevelAndMessage()
    {
        var root = CreateTempDirectory();
        try
        {
            var directory = Path.Combine(root, "logs");
            var logger = new FileLogger(directory, LogLevel.Info);

            logger.Info("hello world");

            var path = logger.CurrentLogFilePath!;
            Assert.IsTrue(File.Exists(path));
            var content = ReadTextWithoutBom(path);
            StringAssert.Contains(content, "[INFO] hello world");
            StringAssert.Contains(content, "Z ");
            Assert.IsTrue(content.EndsWith("\n", StringComparison.Ordinal));
        }
        finally
        {
            DeleteDirectory(root);
        }
    }

    [TestMethod]
    public void FileLogger_AllLevels_WriteExpectedTags()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new FileLogger(Path.Combine(root, "logs"), LogLevel.Debug);

            logger.Error("e");
            logger.Warning("w");
            logger.Info("i");
            logger.Debug("d");

            var content = ReadTextWithoutBom(logger.CurrentLogFilePath!);
            StringAssert.Contains(content, "[ERROR] e");
            StringAssert.Contains(content, "[WARNING] w");
            StringAssert.Contains(content, "[INFO] i");
            StringAssert.Contains(content, "[DEBUG] d");
        }
        finally
        {
            DeleteDirectory(root);
        }
    }

    [TestMethod]
    public void FileLogger_CleanupOldFiles_DeletesOldAndKeepsNew()
    {
        var root = CreateTempDirectory();
        try
        {
            var directory = Path.Combine(root, "logs");
            Directory.CreateDirectory(directory);
            var now = new DateTime(2026, 12, 31, 12, 0, 0, DateTimeKind.Utc);
            var oldPath = Path.Combine(directory, "winscrub-20260101.log");
            var recentPath = Path.Combine(directory, "winscrub-" + now.AddDays(-2).ToString("yyyyMMdd") + ".log");
            var todayPath = Path.Combine(directory, "winscrub-" + now.ToString("yyyyMMdd") + ".log");
            File.WriteAllText(oldPath, "old");
            File.WriteAllText(recentPath, "recent");
            File.WriteAllText(todayPath, "today");

            var logger = new FileLogger(directory, LogLevel.Info);
            var deleted = logger.CleanupOldFiles(30, now);

            Assert.AreEqual(1, deleted);
            Assert.IsFalse(File.Exists(oldPath));
            Assert.IsTrue(File.Exists(recentPath));
            Assert.IsTrue(File.Exists(todayPath));
        }
        finally
        {
            DeleteDirectory(root);
        }
    }

    [TestMethod]
    public void FileLogger_CleanupOldFiles_MissingDirectory_ReturnsZero()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new FileLogger(Path.Combine(root, "missing"), LogLevel.Info);
            Assert.AreEqual(0, logger.CleanupOldFiles());
        }
        finally
        {
            DeleteDirectory(root);
        }
    }

    [TestMethod]
    public void FileLogger_CurrentLogFilePath_UsesUtcDate()
    {
        var root = CreateTempDirectory();
        try
        {
            var directory = Path.Combine(root, "logs");
            var logger = new FileLogger(directory, LogLevel.Info);
            var expected = Path.Combine(
                directory,
                "winscrub-" + DateTime.UtcNow.ToString("yyyyMMdd") + ".log");

            Assert.AreEqual(expected, logger.CurrentLogFilePath);
        }
        finally
        {
            DeleteDirectory(root);
        }
    }
}
