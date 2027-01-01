using System;
using System.IO;

namespace WinScrub.Core.Storage;

/// <summary>
/// Resolves where WinScrub keeps its settings, history and logs. An installed copy uses
/// <c>%APPDATA%\WinScrub</c>; a portable copy (marked by <c>WinScrub.portable</c> next to
/// the executable) uses the executable directory.
/// </summary>
public sealed class AppPaths
{
    /// <summary>
    /// Name of the marker file that switches WinScrub into portable mode.
    /// </summary>
    public const string PortableMarkerFileName = "WinScrub.portable";

    /// <summary>
    /// Resolves the storage paths for the given executable and application data directories.
    /// </summary>
    public static AppPaths Resolve(string baseDirectory, string appDataDirectory)
    {
        if (baseDirectory is null)
        {
            throw new ArgumentNullException(nameof(baseDirectory));
        }

        if (appDataDirectory is null)
        {
            throw new ArgumentNullException(nameof(appDataDirectory));
        }

        if (string.IsNullOrWhiteSpace(baseDirectory))
        {
            throw new ArgumentException("The base directory must not be empty.", nameof(baseDirectory));
        }

        if (string.IsNullOrWhiteSpace(appDataDirectory))
        {
            throw new ArgumentException("The application data directory must not be empty.", nameof(appDataDirectory));
        }

        if (File.Exists(Path.Combine(baseDirectory, PortableMarkerFileName)))
        {
            return new AppPaths(baseDirectory, isPortable: true);
        }

        return new AppPaths(Path.Combine(appDataDirectory, "WinScrub"), isPortable: false);
    }

    /// <summary>
    /// Creates storage paths for an explicit storage directory.
    /// </summary>
    public AppPaths(string storageDirectory, bool isPortable)
    {
        if (storageDirectory is null)
        {
            throw new ArgumentNullException(nameof(storageDirectory));
        }

        if (string.IsNullOrWhiteSpace(storageDirectory))
        {
            throw new ArgumentException("The storage directory must not be empty.", nameof(storageDirectory));
        }

        StorageDirectory = storageDirectory;
        IsPortable = isPortable;
    }

    /// <summary>
    /// Directory that holds settings, history and logs.
    /// </summary>
    public string StorageDirectory { get; }

    /// <summary>
    /// True when the storage directory is beside the executable (portable copy).
    /// </summary>
    public bool IsPortable { get; }

    /// <summary>
    /// Path of the settings file.
    /// </summary>
    public string SettingsFilePath => Path.Combine(StorageDirectory, "WinScrub.config.json");

    /// <summary>
    /// Path of the append-only history file.
    /// </summary>
    public string HistoryFilePath => Path.Combine(StorageDirectory, "history.jsonl");

    /// <summary>
    /// Directory that holds the daily log files.
    /// </summary>
    public string LogsDirectory => Path.Combine(StorageDirectory, "logs");
}
