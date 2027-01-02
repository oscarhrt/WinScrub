namespace WinScrub.Linux.Core.Runtime;

/// <summary>
/// XDG locations for WinScrub's own settings, history and logs. The paths are configurable
/// with WINSCRUB_*_DIR (a WinScrub-specific directory, used as-is) or the standard XDG
/// variables; relative values are ignored per the XDG Base Directory specification.
/// </summary>
public sealed class AppPaths
{
    private AppPaths(string home, string configDirectory, string dataDirectory, string stateDirectory)
    {
        Home = home;
        ConfigDirectory = configDirectory;
        DataDirectory = dataDirectory;
        StateDirectory = stateDirectory;
    }

    public string Home { get; }

    public string ConfigDirectory { get; }

    public string DataDirectory { get; }

    public string StateDirectory { get; }

    public string ConfigFile => Path.Combine(ConfigDirectory, "config.json");

    public string HistoryFile => Path.Combine(DataDirectory, "history.jsonl");

    public string DefaultLogDirectory => Path.Combine(StateDirectory, "logs");

    public static AppPaths Resolve(IRuntimeEnvironment env)
    {
        var home = Absolute(env, "HOME")
            ?? throw new InvalidOperationException("HOME is not set to an absolute path.");

        var configBase = Absolute(env, "WINSCRUB_CONFIG_DIR")
            ?? Absolute(env, "XDG_CONFIG_HOME")
            ?? Path.Combine(home, ".config");
        var dataBase = Absolute(env, "WINSCRUB_DATA_DIR")
            ?? Absolute(env, "XDG_DATA_HOME")
            ?? Path.Combine(home, ".local", "share");
        var stateBase = Absolute(env, "WINSCRUB_STATE_DIR")
            ?? Absolute(env, "XDG_STATE_HOME")
            ?? Path.Combine(home, ".local", "state");

        var configDirectory = Absolute(env, "WINSCRUB_CONFIG_DIR") ?? Path.Combine(configBase, "winscrub");
        var dataDirectory = Absolute(env, "WINSCRUB_DATA_DIR") ?? Path.Combine(dataBase, "winscrub");
        var stateDirectory = Absolute(env, "WINSCRUB_STATE_DIR") ?? Path.Combine(stateBase, "winscrub");

        return new AppPaths(home, Trim(configDirectory), Trim(dataDirectory), Trim(stateDirectory));
    }

    internal static string? Absolute(IRuntimeEnvironment env, string name)
    {
        var value = env.GetEnvironmentVariable(name);
        if (string.IsNullOrWhiteSpace(value) || !Path.IsPathRooted(value))
        {
            return null;
        }

        return Trim(Path.GetFullPath(value));
    }

    internal static string Trim(string path) => Path.TrimEndingDirectorySeparator(path);
}
