using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;

namespace WinScrub.Core.Storage;

/// <summary>
/// Loads and saves <see cref="AppSettings"/> as a camelCase JSON document. An unreadable or
/// invalid file is reported through <see cref="LastWarnings"/> and replaced by the defaults
/// instead of throwing.
/// </summary>
public sealed class SettingsStore
{
    private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    private readonly object gate = new object();
    private List<string> lastWarnings = new List<string>();

    /// <summary>
    /// Creates a store for the given settings file path.
    /// </summary>
    public SettingsStore(string filePath)
    {
        if (filePath is null)
        {
            throw new ArgumentNullException(nameof(filePath));
        }

        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ArgumentException("The settings file path must not be empty.", nameof(filePath));
        }

        FilePath = filePath;
    }

    /// <summary>
    /// Path of the settings file.
    /// </summary>
    public string FilePath { get; }

    /// <summary>
    /// Warnings collected during the last <see cref="Load"/> call.
    /// </summary>
    public IReadOnlyList<string> LastWarnings
    {
        get
        {
            lock (gate)
            {
                return lastWarnings.ToArray();
            }
        }
    }

    /// <summary>
    /// Returns a fresh settings object with the default values.
    /// </summary>
    public static AppSettings CreateDefaults() => new AppSettings();

    /// <summary>
    /// Sets one setting from its string form. Keys follow the same rules as
    /// <see cref="AppSettings.TryGetProperty"/>. An unknown key or an unparsable value
    /// throws <see cref="ArgumentException"/>.
    /// </summary>
    public static void SetProperty(AppSettings settings, string key, string value)
    {
        if (settings is null)
        {
            throw new ArgumentNullException(nameof(settings));
        }

        var canonical = SettingsKey.Normalize(key);
        var text = value ?? "";

        switch (canonical)
        {
            case "uilanguage":
                if (text.Trim().Length == 0)
                {
                    throw new ArgumentException($"The setting '{key}' must not be empty.", nameof(value));
                }

                settings.UiLanguage = text.Trim();
                return;
            case "theme":
                var theme = text.Trim().ToLowerInvariant();
                if (theme != "system" && theme != "light" && theme != "dark")
                {
                    throw new ArgumentException(
                        $"The setting '{key}' must be one of system, light, dark.", nameof(value));
                }

                settings.Theme = theme;
                return;
            case "defaultcleaningmode":
                if (string.Equals(text.Trim(), "standard", StringComparison.OrdinalIgnoreCase))
                {
                    settings.DefaultCleaningMode = "standard";
                    return;
                }

                if (string.Equals(text.Trim(), "oneclick", StringComparison.OrdinalIgnoreCase))
                {
                    settings.DefaultCleaningMode = "oneClick";
                    return;
                }

                throw new ArgumentException(
                    $"The setting '{key}' must be one of standard, oneClick.", nameof(value));
            case "loglevel":
                if (!Enum.TryParse<LogLevel>(text.Trim(), ignoreCase: true, out var level)
                    || !Enum.IsDefined(typeof(LogLevel), level)
                    || int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
                {
                    throw new ArgumentException(
                        $"The setting '{key}' must be one of error, warning, info, debug.", nameof(value));
                }

                settings.LogLevel = level;
                return;
            case "logdirectory":
                settings.LogDirectory = text;
                return;
            case "updatecheckenabled":
                settings.UpdateCheckEnabled = ParseBool(text, key);
                return;
            case "updatecheckfrequencyhours":
                var frequency = ParseInt(text, key);
                if (frequency <= 0)
                {
                    throw new ArgumentException(
                        $"The setting '{key}' must be a positive integer.", nameof(value));
                }

                settings.UpdateCheckFrequencyHours = frequency;
                return;
            case "customcleanupfolders":
                var folders = new List<string>();
                foreach (var part in text.Split(';'))
                {
                    var trimmed = part.Trim();
                    if (trimmed.Length > 0)
                    {
                        folders.Add(trimmed);
                    }
                }

                settings.CustomCleanupFolders = folders;
                return;
            case "historyretentiondays":
                var retention = ParseInt(text, key);
                if (retention < 0)
                {
                    throw new ArgumentException(
                        $"The setting '{key}' must not be negative.", nameof(value));
                }

                settings.HistoryRetentionDays = retention;
                return;
            case "telemetryenabled":
                settings.TelemetryEnabled = ParseBool(text, key);
                return;
            case "telemetryendpoint":
                settings.TelemetryEndpoint = text;
                return;
            default:
                throw new ArgumentException($"Unknown setting '{key}'.", nameof(key));
        }
    }

    private static bool ParseBool(string text, string key)
    {
        if (string.Equals(text.Trim(), "true", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (string.Equals(text.Trim(), "false", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        throw new ArgumentException($"The setting '{key}' must be true or false.", nameof(text));
    }

    private static int ParseInt(string text, string key)
    {
        if (!int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var result))
        {
            throw new ArgumentException($"The setting '{key}' must be an integer.", nameof(text));
        }

        return result;
    }

    /// <summary>
    /// Loads the settings file. A missing file yields the defaults without warnings; an
    /// invalid file yields the defaults plus one or more warnings.
    /// </summary>
    public AppSettings Load()
    {
        lock (gate)
        {
            lastWarnings = new List<string>();

            if (!File.Exists(FilePath))
            {
                return CreateDefaults();
            }

            string json;
            try
            {
                json = File.ReadAllText(FilePath, Encoding.UTF8);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                lastWarnings.Add("The settings file could not be read: " + ex.Message);
                return CreateDefaults();
            }

            try
            {
                return Parse(json);
            }
            catch (JsonException ex)
            {
                lastWarnings.Add("The settings file is not valid JSON and was reset to defaults: " + ex.Message);
                return CreateDefaults();
            }
        }
    }

    /// <summary>
    /// Writes the settings as indented UTF-8 JSON without a byte order mark.
    /// </summary>
    public void Save(AppSettings settings)
    {
        if (settings is null)
        {
            throw new ArgumentNullException(nameof(settings));
        }

        var json = Serialize(settings);
        var directory = Path.GetDirectoryName(FilePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(FilePath, json, Utf8NoBom);
    }

    /// <summary>
    /// Serializes settings as indented camelCase JSON.
    /// </summary>
    internal static string Serialize(AppSettings settings)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteString("uiLanguage", settings.UiLanguage ?? "");
            writer.WriteString("theme", settings.Theme ?? "");
            writer.WriteString("defaultCleaningMode", settings.DefaultCleaningMode ?? "");
            writer.WriteString("logLevel", settings.LogLevel.ToString().ToLowerInvariant());
            writer.WriteString("logDirectory", settings.LogDirectory ?? "");
            writer.WriteBoolean("updateCheckEnabled", settings.UpdateCheckEnabled);
            writer.WriteNumber("updateCheckFrequencyHours", settings.UpdateCheckFrequencyHours);
            writer.WriteStartArray("customCleanupFolders");
            if (settings.CustomCleanupFolders is not null)
            {
                foreach (var folder in settings.CustomCleanupFolders)
                {
                    writer.WriteStringValue(folder ?? "");
                }
            }

            writer.WriteEndArray();
            writer.WriteNumber("historyRetentionDays", settings.HistoryRetentionDays);
            writer.WriteBoolean("telemetryEnabled", settings.TelemetryEnabled);
            writer.WriteString("telemetryEndpoint", settings.TelemetryEndpoint ?? "");
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static AppSettings Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new JsonException("The settings root must be a JSON object.");
        }

        var settings = CreateDefaults();

        if (root.TryGetProperty("uiLanguage", out var uiLanguage))
        {
            settings.UiLanguage = ReadString(uiLanguage, "uiLanguage", allowEmpty: false);
        }

        if (root.TryGetProperty("theme", out var theme))
        {
            var value = ReadString(theme, "theme", allowEmpty: false);
            if (value != "system" && value != "light" && value != "dark")
            {
                throw new JsonException($"The setting 'theme' value '{value}' is not one of system, light, dark.");
            }

            settings.Theme = value;
        }

        if (root.TryGetProperty("defaultCleaningMode", out var mode))
        {
            var value = ReadString(mode, "defaultCleaningMode", allowEmpty: false);
            if (value != "standard" && value != "oneClick")
            {
                throw new JsonException(
                    $"The setting 'defaultCleaningMode' value '{value}' is not one of standard, oneClick.");
            }

            settings.DefaultCleaningMode = value;
        }

        if (root.TryGetProperty("logLevel", out var logLevel))
        {
            var value = ReadString(logLevel, "logLevel", allowEmpty: false);
            if (!Enum.TryParse<LogLevel>(value, ignoreCase: true, out var parsed) || !Enum.IsDefined(typeof(LogLevel), parsed)
                || int.TryParse(value, out _))
            {
                throw new JsonException($"The setting 'logLevel' value '{value}' is not one of error, warning, info, debug.");
            }

            settings.LogLevel = parsed;
        }

        if (root.TryGetProperty("logDirectory", out var logDirectory))
        {
            settings.LogDirectory = ReadString(logDirectory, "logDirectory", allowEmpty: true);
        }

        if (root.TryGetProperty("updateCheckEnabled", out var updateCheckEnabled))
        {
            settings.UpdateCheckEnabled = ReadBool(updateCheckEnabled, "updateCheckEnabled");
        }

        if (root.TryGetProperty("updateCheckFrequencyHours", out var frequency))
        {
            var value = ReadInt(frequency, "updateCheckFrequencyHours");
            if (value < 1)
            {
                throw new JsonException("The setting 'updateCheckFrequencyHours' must be at least 1.");
            }

            settings.UpdateCheckFrequencyHours = value;
        }

        if (root.TryGetProperty("customCleanupFolders", out var folders))
        {
            if (folders.ValueKind != JsonValueKind.Array)
            {
                throw new JsonException("The setting 'customCleanupFolders' must be an array of strings.");
            }

            var list = new List<string>();
            foreach (var entry in folders.EnumerateArray())
            {
                if (entry.ValueKind != JsonValueKind.String)
                {
                    throw new JsonException("The setting 'customCleanupFolders' must contain only strings.");
                }

                var folder = entry.GetString();
                if (string.IsNullOrWhiteSpace(folder))
                {
                    throw new JsonException("The setting 'customCleanupFolders' must contain only non-empty strings.");
                }

                list.Add(folder!);
            }

            settings.CustomCleanupFolders = list;
        }

        if (root.TryGetProperty("historyRetentionDays", out var retention))
        {
            var value = ReadInt(retention, "historyRetentionDays");
            if (value < 0)
            {
                throw new JsonException("The setting 'historyRetentionDays' must not be negative.");
            }

            settings.HistoryRetentionDays = value;
        }

        if (root.TryGetProperty("telemetryEnabled", out var telemetryEnabled))
        {
            settings.TelemetryEnabled = ReadBool(telemetryEnabled, "telemetryEnabled");
        }

        if (root.TryGetProperty("telemetryEndpoint", out var endpoint))
        {
            settings.TelemetryEndpoint = ReadString(endpoint, "telemetryEndpoint", allowEmpty: true);
        }

        // Unknown properties are intentionally ignored for forward compatibility.
        return settings;
    }

    private static string ReadString(JsonElement element, string name, bool allowEmpty)
    {
        if (element.ValueKind != JsonValueKind.String)
        {
            throw new JsonException($"The setting '{name}' must be a string.");
        }

        var value = element.GetString() ?? "";
        if (!allowEmpty && value.Length == 0)
        {
            throw new JsonException($"The setting '{name}' must not be empty.");
        }

        return value;
    }

    private static bool ReadBool(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.True && element.ValueKind != JsonValueKind.False)
        {
            throw new JsonException($"The setting '{name}' must be true or false.");
        }

        return element.GetBoolean();
    }

    private static int ReadInt(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Number || !element.TryGetInt32(out var value))
        {
            throw new JsonException($"The setting '{name}' must be an integer.");
        }

        return value;
    }
}
