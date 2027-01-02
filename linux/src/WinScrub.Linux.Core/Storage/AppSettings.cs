using System.Text.Json;
using System.Text.Json.Serialization;

namespace WinScrub.Linux.Core.Storage;

public enum LogLevel
{
    Error = 0,
    Warning = 1,
    Info = 2,
    Debug = 3,
}

public static class LogLevels
{
    public static string ToText(LogLevel level) => level switch
    {
        LogLevel.Error => "error",
        LogLevel.Warning => "warning",
        LogLevel.Info => "info",
        LogLevel.Debug => "debug",
        _ => throw new ArgumentOutOfRangeException(nameof(level)),
    };

    public static bool TryParse(string? text, out LogLevel level)
    {
        switch (text?.ToLowerInvariant())
        {
            case "error":
                level = LogLevel.Error;
                return true;
            case "warning":
            case "warn":
                level = LogLevel.Warning;
                return true;
            case "info":
                level = LogLevel.Info;
                return true;
            case "debug":
                level = LogLevel.Debug;
                return true;
            default:
                level = LogLevel.Info;
                return false;
        }
    }
}

/// <summary>User settings stored in config.json under the XDG config directory.</summary>
public sealed class AppSettings
{
    public const int CurrentSchemaVersion = 1;

    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    [JsonPropertyName("logLevel")]
    public string LogLevel { get; set; } = "info";

    [JsonPropertyName("logRetentionDays")]
    public int LogRetentionDays { get; set; } = 30;

    [JsonPropertyName("historyRetentionRuns")]
    public int HistoryRetentionRuns { get; set; } = 0;

    public static AppSettings Defaults() => new();

    public AppSettings Clone() => new()
    {
        SchemaVersion = SchemaVersion,
        LogLevel = LogLevel,
        LogRetentionDays = LogRetentionDays,
        HistoryRetentionRuns = HistoryRetentionRuns,
    };

    public LogLevel ParsedLogLevel() => LogLevels.TryParse(LogLevel, out var level) ? level : Storage.LogLevel.Info;
}

public sealed class SettingsLoadResult
{
    public required AppSettings Settings { get; init; }

    public string? Warning { get; init; }

    public bool Exists { get; init; }
}

public static class SettingsKeys
{
    public static readonly IReadOnlyList<string> All = ["logLevel", "logRetentionDays", "historyRetentionRuns"];

    public static string Get(AppSettings settings, string key) => key switch
    {
        "logLevel" => settings.LogLevel,
        "logRetentionDays" => settings.LogRetentionDays.ToString(System.Globalization.CultureInfo.InvariantCulture),
        "historyRetentionRuns" => settings.HistoryRetentionRuns.ToString(System.Globalization.CultureInfo.InvariantCulture),
        _ => throw new ArgumentException($"Unknown setting '{key}'. Valid keys: {string.Join(", ", All)}."),
    };

    public static void Set(AppSettings settings, string key, string value)
    {
        switch (key)
        {
            case "logLevel":
                if (!LogLevels.TryParse(value, out var level))
                {
                    throw new ArgumentException("logLevel must be one of: error, warning, info, debug.");
                }

                settings.LogLevel = LogLevels.ToText(level);
                break;
            case "logRetentionDays":
                settings.LogRetentionDays = ParseRange(value, key, 0, 3650);
                break;
            case "historyRetentionRuns":
                settings.HistoryRetentionRuns = ParseRange(value, key, 0, 100000);
                break;
            default:
                throw new ArgumentException($"Unknown setting '{key}'. Valid keys: {string.Join(", ", All)}.");
        }
    }

    private static int ParseRange(string value, string key, int min, int max)
    {
        if (!int.TryParse(value, System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out var number) || number < min || number > max)
        {
            throw new ArgumentException($"{key} must be an integer between {min} and {max}.");
        }

        return number;
    }
}

public static class SettingsValidation
{
    public static string? Validate(AppSettings settings)
    {
        if (settings.SchemaVersion != AppSettings.CurrentSchemaVersion)
        {
            return $"Unsupported settings schemaVersion {settings.SchemaVersion}.";
        }

        if (!LogLevels.TryParse(settings.LogLevel, out _))
        {
            return $"Invalid logLevel '{settings.LogLevel}'.";
        }

        if (settings.LogRetentionDays is < 0 or > 3650)
        {
            return $"Invalid logRetentionDays {settings.LogRetentionDays}.";
        }

        if (settings.HistoryRetentionRuns is < 0 or > 100000)
        {
            return $"Invalid historyRetentionRuns {settings.HistoryRetentionRuns}.";
        }

        return null;
    }
}

public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Disallow,
        AllowTrailingCommas = false,
    };

    private readonly string _path;

    public SettingsStore(string path)
    {
        _path = path;
    }

    public string Path => _path;

    public SettingsLoadResult Load()
    {
        if (!File.Exists(_path))
        {
            return new SettingsLoadResult { Settings = AppSettings.Defaults(), Exists = false };
        }

        try
        {
            var json = File.ReadAllText(_path);
            var settings = JsonSerializer.Deserialize<AppSettings>(json, SerializerOptions);
            if (settings is null)
            {
                return Invalid("settings file is empty");
            }

            var error = SettingsValidation.Validate(settings);
            if (error is not null)
            {
                return Invalid(error);
            }

            settings.LogLevel = LogLevels.ToText(settings.ParsedLogLevel());
            return new SettingsLoadResult { Settings = settings, Exists = true };
        }
        catch (JsonException ex)
        {
            return Invalid(ex.Message);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Invalid(ex.Message);
        }

        SettingsLoadResult Invalid(string reason)
        {
            return new SettingsLoadResult
            {
                Settings = AppSettings.Defaults(),
                Warning = $"Settings file '{_path}' is invalid ({reason}); using defaults.",
                Exists = true,
            };
        }
    }

    public void Save(AppSettings settings)
    {
        var error = SettingsValidation.Validate(settings);
        if (error is not null)
        {
            throw new InvalidOperationException(error);
        }

        var directory = System.IO.Path.GetDirectoryName(_path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var json = JsonSerializer.Serialize(settings, SerializerOptions) + Environment.NewLine;
        var temp = _path + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllText(temp, json);
            File.Move(temp, _path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp))
            {
                try
                {
                    File.Delete(temp);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                }
            }
        }
    }
}
