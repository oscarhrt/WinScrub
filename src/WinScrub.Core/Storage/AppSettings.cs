using System;
using System.Collections.Generic;
using System.Globalization;

namespace WinScrub.Core.Storage;

/// <summary>
/// Severity of a log entry. The numeric order runs from most severe to least severe.
/// </summary>
public enum LogLevel
{
    Error,
    Warning,
    Info,
    Debug,
}

/// <summary>
/// User-configurable settings persisted in <c>WinScrub.config.json</c>.
/// </summary>
public sealed class AppSettings
{
    /// <summary>
    /// Reads one setting as a string suitable for writing back through
    /// <see cref="SettingsStore.SetProperty"/>. Keys are case-insensitive and accept both
    /// camelCase names (for example <c>uiLanguage</c>) and kebab-case aliases (for example
    /// <c>ui-language</c>).
    /// </summary>
    public static bool TryGetProperty(AppSettings settings, string key, out string value)
    {
        if (settings is null)
        {
            throw new ArgumentNullException(nameof(settings));
        }

        var canonical = SettingsKey.Normalize(key);
        switch (canonical)
        {
            case "uilanguage":
                value = settings.UiLanguage ?? "";
                return true;
            case "theme":
                value = settings.Theme ?? "";
                return true;
            case "defaultcleaningmode":
                value = settings.DefaultCleaningMode ?? "";
                return true;
            case "loglevel":
                value = settings.LogLevel.ToString().ToLowerInvariant();
                return true;
            case "logdirectory":
                value = settings.LogDirectory ?? "";
                return true;
            case "updatecheckenabled":
                value = settings.UpdateCheckEnabled ? "true" : "false";
                return true;
            case "updatecheckfrequencyhours":
                value = settings.UpdateCheckFrequencyHours.ToString(CultureInfo.InvariantCulture);
                return true;
            case "customcleanupfolders":
                value = settings.CustomCleanupFolders is null
                    ? ""
                    : string.Join(";", settings.CustomCleanupFolders);
                return true;
            case "historyretentiondays":
                value = settings.HistoryRetentionDays.ToString(CultureInfo.InvariantCulture);
                return true;
            case "telemetryenabled":
                value = settings.TelemetryEnabled ? "true" : "false";
                return true;
            case "telemetryendpoint":
                value = settings.TelemetryEndpoint ?? "";
                return true;
            default:
                value = "";
                return false;
        }
    }

    /// <summary>
    /// UI language: <c>system</c> or a language tag such as <c>en-US</c>.
    /// </summary>
    public string UiLanguage { get; set; } = "system";

    /// <summary>
    /// Theme: <c>system</c>, <c>light</c> or <c>dark</c>.
    /// </summary>
    public string Theme { get; set; } = "system";

    /// <summary>
    /// Default cleaning mode: <c>standard</c> or <c>oneClick</c>.
    /// </summary>
    public string DefaultCleaningMode { get; set; } = "standard";

    /// <summary>
    /// Minimum level written to the log files.
    /// </summary>
    public LogLevel LogLevel { get; set; } = LogLevel.Info;

    /// <summary>
    /// Custom log directory. An empty string means the default <c>logs</c> directory.
    /// </summary>
    public string LogDirectory { get; set; } = "";

    /// <summary>
    /// Whether update checks are enabled.
    /// </summary>
    public bool UpdateCheckEnabled { get; set; } = true;

    /// <summary>
    /// Minimum hours between automatic update checks.
    /// </summary>
    public int UpdateCheckFrequencyHours { get; set; } = 24;

    /// <summary>
    /// Additional folders the user added as cleanup targets.
    /// </summary>
    public List<string> CustomCleanupFolders { get; set; } = new List<string>();

    /// <summary>
    /// History retention in days. Zero keeps all history.
    /// </summary>
    public int HistoryRetentionDays { get; set; } = 0;

    /// <summary>
    /// Whether optional telemetry is enabled. Off by default.
    /// </summary>
    public bool TelemetryEnabled { get; set; } = false;

    /// <summary>
    /// Telemetry upload endpoint. An empty string means no upload.
    /// </summary>
    public string TelemetryEndpoint { get; set; } = "";
}

/// <summary>
/// Normalizes setting keys so camelCase and kebab-case spellings resolve to the same name.
/// </summary>
internal static class SettingsKey
{
    internal static string Normalize(string? key)
    {
        if (key is null)
        {
            return "";
        }

        var buffer = new System.Text.StringBuilder(key.Length);
        foreach (var ch in key)
        {
            if (ch == '-' || ch == '_' || char.IsWhiteSpace(ch))
            {
                continue;
            }

            buffer.Append(char.ToLowerInvariant(ch));
        }

        return buffer.ToString();
    }
}
