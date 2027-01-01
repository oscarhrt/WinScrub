using System;
using System.Collections.Generic;
using System.IO;
using WinScrub.Core.Manifest;
using WinScrub.Core.Platform;
using WinScrub.Core.Storage;

namespace WinScrub.Gui.Services;

/// <summary>
/// Composition root for the GUI: resolves storage paths, loads settings once at startup
/// and hands out store instances. One instance lives for the whole app lifetime.
/// </summary>
public sealed class GuiAppServices
{
    private GuiAppServices(AppPaths appPaths, AppSettings settings, IReadOnlyList<string> settingsWarnings)
    {
        AppPaths = appPaths;
        Settings = settings;
        SettingsWarnings = settingsWarnings;
        SettingsStore = new SettingsStore(appPaths.SettingsFilePath);
        HistoryStore = new HistoryStore(appPaths.HistoryFilePath);
        RestorePointService = new WindowsRestorePointService();
    }

    public AppPaths AppPaths { get; }

    public AppSettings Settings { get; private set; }

    public IReadOnlyList<string> SettingsWarnings { get; private set; }

    public SettingsStore SettingsStore { get; }

    public HistoryStore HistoryStore { get; }

    public IRestorePointService RestorePointService { get; }

    public CleanupManifest Manifest { get; private set; } = ManifestLoader.LoadDefault();

    /// <summary>
    /// Creates the services for the running executable. Throws when the manifest cannot be
    /// loaded; the caller shows a fatal dialog.
    /// </summary>
    public static GuiAppServices Create()
    {
        var appPaths = AppPaths.Resolve(AppContext.BaseDirectory, Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));
        var store = new SettingsStore(appPaths.SettingsFilePath);
        var settings = store.Load();
        var services = new GuiAppServices(appPaths, settings, new List<string>(store.LastWarnings));
        services.Manifest = ManifestLoader.LoadDefault();
        return services;
    }

    /// <summary>
    /// Reloads the settings from disk, for example after the settings page saved them.
    /// </summary>
    public void ReloadSettings()
    {
        Settings = SettingsStore.Load();
        SettingsWarnings = new List<string>(SettingsStore.LastWarnings);
    }

    /// <summary>
    /// Returns the log directory to use: the setting when set, otherwise the default.
    /// </summary>
    public string ResolveLogDirectory()
    {
        if (!string.IsNullOrWhiteSpace(Settings.LogDirectory))
        {
            return Settings.LogDirectory;
        }

        return AppPaths.LogsDirectory;
    }

    /// <summary>
    /// Creates a file logger for the configured directory and level.
    /// </summary>
    public FileLogger CreateLogger()
    {
        return new FileLogger(ResolveLogDirectory(), Settings.LogLevel);
    }
}
