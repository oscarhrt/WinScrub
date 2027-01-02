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
        if (env.IsRoot)
        {
            // Root mode never trusts HOME, XDG_* or WINSCRUB_*_DIR. The account home is read
            // from the password database (RootHome), and all WinScrub state is fixed under it.
            var rootHome = env.RootHome;
            if (string.IsNullOrWhiteSpace(rootHome) || !Path.IsPathRooted(rootHome))
            {
                rootHome = "/root";
            }

            var canonicalRootHome = Canonicalize(rootHome);
            return new AppPaths(
                Trim(canonicalRootHome),
                Trim(Path.Combine(canonicalRootHome, ".config", "winscrub")),
                Trim(Path.Combine(canonicalRootHome, ".local", "share", "winscrub")),
                Trim(Path.Combine(canonicalRootHome, ".local", "state", "winscrub")));
        }

        var home = Absolute(env, "HOME")
            ?? throw new InvalidOperationException("HOME is not set to an absolute path.");

        var configOverride = Absolute(env, "WINSCRUB_CONFIG_DIR");
        var dataOverride = Absolute(env, "WINSCRUB_DATA_DIR");
        var stateOverride = Absolute(env, "WINSCRUB_STATE_DIR");
        var configBase = Absolute(env, "XDG_CONFIG_HOME") ?? Path.Combine(home, ".config");
        var dataBase = Absolute(env, "XDG_DATA_HOME") ?? Path.Combine(home, ".local", "share");
        var stateBase = Absolute(env, "XDG_STATE_HOME") ?? Path.Combine(home, ".local", "state");

        var configDirectory = configOverride ?? Path.Combine(configBase, "winscrub");
        var dataDirectory = dataOverride ?? Path.Combine(dataBase, "winscrub");
        var stateDirectory = stateOverride ?? Path.Combine(stateBase, "winscrub");

        return new AppPaths(Trim(home), Trim(configDirectory), Trim(dataDirectory), Trim(stateDirectory));
    }

    internal static string? Absolute(IRuntimeEnvironment env, string name)
    {
        var value = env.GetEnvironmentVariable(name);
        if (string.IsNullOrWhiteSpace(value) || !Path.IsPathRooted(value))
        {
            return null;
        }

        return Canonicalize(value);
    }

    /// <summary>
    /// Resolves symlinked base directories (for example /home -> /var/home) once, at the
    /// boundary. PathGuard then validates roots and candidates against these canonical bases.
    /// </summary>
    internal static string Canonicalize(string path)
    {
        var normalized = Trim(Path.GetFullPath(path));
        if (!OperatingSystem.IsLinux())
        {
            return normalized;
        }

        var resolved = LinuxNative.TryRealPath(normalized);
        return resolved is null ? normalized : Trim(resolved);
    }

    internal static string Trim(string path) => Path.TrimEndingDirectorySeparator(path);
}
