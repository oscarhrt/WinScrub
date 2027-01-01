using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using WinScrub.Core.Storage;
using WinScrub.Gui.Helpers;
using WinScrub.Gui.Services;

namespace WinScrub.Gui.ViewModels;

/// <summary>
/// View state for the settings page: editable copies of the settings, the custom
/// folder list, log viewer state and save/reset actions.
/// </summary>
public sealed class SettingsViewModel : ObservableObject
{
    private readonly GuiAppServices services;
    private string language;
    private string theme;
    private string cleaningMode;
    private string logLevel;
    private string logDirectory;
    private bool updateCheckEnabled;
    private string updateCheckFrequencyHours;
    private int historyRetentionDays;
    private string historyRetentionText;
    private IReadOnlyList<string> customFolders;
    private string newFolderPath = "";
    private FileLogger? logger;
    private string logText = "";
    private string logFilePathText = "";
    private string logLevelFilter;
    private string warningsText = "";
    private bool restartNeeded;

    public SettingsViewModel(GuiAppServices services)
    {
        this.services = services;
        var settings = this.services.Settings;
        language = settings.UiLanguage;
        theme = settings.Theme;
        cleaningMode = settings.DefaultCleaningMode;
        logLevel = LogLevelKey(settings.LogLevel);
        logDirectory = settings.LogDirectory;
        updateCheckEnabled = settings.UpdateCheckEnabled;
        updateCheckFrequencyHours = settings.UpdateCheckFrequencyHours.ToString(CultureInfo.InvariantCulture);
        historyRetentionDays = settings.HistoryRetentionDays;
        historyRetentionText = historyRetentionDays.ToString(CultureInfo.InvariantCulture);
        customFolders = new List<string>(settings.CustomCleanupFolders);
        logLevelFilter = "";
    }

    public event Action? SettingsSaved;

    public string Language
    {
        get => language;
        set => SetProperty(ref language, value);
    }

    public string Theme
    {
        get => theme;
        set => SetProperty(ref theme, value);
    }

    public string CleaningMode
    {
        get => cleaningMode;
        set => SetProperty(ref cleaningMode, value);
    }

    public string LogLevel
    {
        get => logLevel;
        set => SetProperty(ref logLevel, value);
    }

    public string LogDirectory
    {
        get => logDirectory;
        set => SetProperty(ref logDirectory, value);
    }

    public bool UpdateCheckEnabled
    {
        get => updateCheckEnabled;
        set => SetProperty(ref updateCheckEnabled, value);
    }

    public string UpdateCheckFrequencyHours
    {
        get => updateCheckFrequencyHours;
        set => SetProperty(ref updateCheckFrequencyHours, value);
    }

    public string HistoryRetentionText
    {
        get => historyRetentionText;
        set => SetProperty(ref historyRetentionText, value);
    }

    public IReadOnlyList<string> CustomFolders
    {
        get => customFolders;
        private set => SetProperty(ref customFolders, value);
    }

    public string NewFolderPath
    {
        get => newFolderPath;
        set => SetProperty(ref newFolderPath, value);
    }

    public string LogText
    {
        get => logText;
        private set => SetProperty(ref logText, value);
    }

    public string LogFilePathText
    {
        get => logFilePathText;
        private set => SetProperty(ref logFilePathText, value);
    }

    public string LogLevelFilter
    {
        get => logLevelFilter;
        set => SetProperty(ref logLevelFilter, value);
    }

    public string WarningsText
    {
        get => warningsText;
        private set => SetProperty(ref warningsText, value);
    }

    public bool RestartNeeded
    {
        get => restartNeeded;
        private set => SetProperty(ref restartNeeded, value);
    }

    public static string LogLevelKey(Core.Storage.LogLevel level)
    {
        switch (level)
        {
            case Core.Storage.LogLevel.Error: return "error";
            case Core.Storage.LogLevel.Warning: return "warning";
            case Core.Storage.LogLevel.Debug: return "debug";
            default: return "info";
        }
    }

    public static Core.Storage.LogLevel LogLevelValue(string key)
    {
        switch ((key ?? "").ToLowerInvariant())
        {
            case "error": return Core.Storage.LogLevel.Error;
            case "warning": return Core.Storage.LogLevel.Warning;
            case "debug": return Core.Storage.LogLevel.Debug;
            default: return Core.Storage.LogLevel.Info;
        }
    }

    /// <summary>
    /// Writes the edited values back to the settings store. Returns true on success;
    /// on failure WarningsText explains the first validation problem.
    /// </summary>
    public bool Save()
    {
        if (!int.TryParse(HistoryRetentionText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var retention) || retention < 0)
        {
            WarningsText = UiStringsBridge.Get("Settings.InvalidRetention");
            return false;
        }

        if (!int.TryParse(UpdateCheckFrequencyHours, NumberStyles.Integer, CultureInfo.InvariantCulture, out var frequency) || frequency <= 0)
        {
            WarningsText = UiStringsBridge.Get("Settings.InvalidUpdateFrequency");
            return false;
        }

        var settings = services.Settings;
        var restart = false;
        restart |= settings.UiLanguage != Language;
        restart |= settings.Theme != Theme;

        settings.UiLanguage = Language;
        settings.Theme = Theme;
        settings.DefaultCleaningMode = CleaningMode;
        settings.LogLevel = LogLevelValue(LogLevel);
        settings.LogDirectory = LogDirectory;
        settings.UpdateCheckEnabled = UpdateCheckEnabled;
        settings.UpdateCheckFrequencyHours = frequency;
        settings.HistoryRetentionDays = retention;
        settings.CustomCleanupFolders = new List<string>(customFolders);

        try
        {
            services.SettingsStore.Save(settings);
        }
        catch (Exception ex)
        {
            WarningsText = UiStringsBridge.Format("Settings.SaveFailed", ex.Message);
            return false;
        }

        WarningsText = UiStringsBridge.Get("Settings.Saved");
        RestartNeeded = restart;
        services.ReloadSettings();
        SettingsSaved?.Invoke();
        return true;
    }

    /// <summary>
    /// Restores defaults for every editable field; nothing is written until Save.
    /// </summary>
    public void ResetToDefaults()
    {
        var defaults = SettingsStore.CreateDefaults();
        Language = defaults.UiLanguage;
        Theme = defaults.Theme;
        CleaningMode = defaults.DefaultCleaningMode;
        LogLevel = LogLevelKey(defaults.LogLevel);
        LogDirectory = defaults.LogDirectory;
        UpdateCheckEnabled = defaults.UpdateCheckEnabled;
        UpdateCheckFrequencyHours = defaults.UpdateCheckFrequencyHours.ToString(CultureInfo.InvariantCulture);
        HistoryRetentionText = defaults.HistoryRetentionDays.ToString(CultureInfo.InvariantCulture);
        CustomFolders = new List<string>(defaults.CustomCleanupFolders);
    }

    public void AddFolder(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        var trimmed = path.Trim();
        if (customFolders.Contains(trimmed, StringComparer.OrdinalIgnoreCase))
        {
            return;
        }

        var updated = new List<string>(customFolders) { trimmed };
        CustomFolders = updated;
        NewFolderPath = "";
    }

    public void RemoveFolder(string path)
    {
        var updated = new List<string>(customFolders);
        updated.RemoveAll(f => string.Equals(f, path, StringComparison.OrdinalIgnoreCase));
        CustomFolders = updated;
    }

    /// <summary>
    /// Loads the current log file into the viewer, applying the level filter.
    /// </summary>
    public void RefreshLog()
    {
        logger ??= services.CreateLogger();
        LogFilePathText = string.Format(
            CultureInfo.CurrentCulture, UiStringsBridge.Get("Settings.LogViewer.File"), logger.CurrentLogFilePath);
        var filter = string.IsNullOrWhiteSpace(LogLevelFilter)
            ? (string?)null
            : LogLevelFilter.Trim().ToLowerInvariant();
        try
        {
            var lines = ReadLogLines(logger.CurrentLogFilePath ?? "", filter, 500);
            if (lines.Count == 0)
            {
                LogText = UiStringsBridge.Get("Settings.LogViewer.NoLog");
            }
            else
            {
                LogText = string.Join(Environment.NewLine, lines);
            }
        }
        catch (Exception ex)
        {
            LogText = UiStringsBridge.Format("Settings.SaveFailed", ex.Message);
        }
    }

    private static IReadOnlyList<string> ReadLogLines(string path, string? levelFilter, int maxLines)
    {
        var lines = new List<string>();
        if (string.IsNullOrEmpty(path) || !System.IO.File.Exists(path))
        {
            return lines;
        }

        foreach (var line in System.IO.File.ReadLines(path))
        {
            if (levelFilter is not null && !line.Contains("[" + levelFilter + "]", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            lines.Add(line);
            if (lines.Count >= maxLines)
            {
                break;
            }
        }

        return lines;
    }

    public void OpenLogFolder()
    {
        logger ??= services.CreateLogger();
        try
        {
            System.Diagnostics.Process.Start("explorer.exe", "\"" + logger.CurrentLogFilePath + "\"");
        }
        catch
        {
            // Explorer may be unavailable; ignore.
        }
    }

    /// <summary>
    /// Re-applies localized texts after a language change.
    /// </summary>
    public void RefreshTexts()
    {
        Raise(nameof(LogLevel));
        Raise(nameof(Theme));
        Raise(nameof(Language));
        Raise(nameof(CleaningMode));
        RefreshLog();
    }
}
