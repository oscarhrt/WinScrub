namespace WinScrub.Linux.Core.Runtime;

/// <summary>Resolved values for the allowlisted manifest path variables.</summary>
public sealed class ExpansionContext
{
    private ExpansionContext(
        AppPaths appPaths,
        string home,
        string xdgCacheHome,
        string xdgConfigHome,
        string xdgDataHome,
        string xdgStateHome,
        string? xdgRuntimeDir,
        bool isRoot)
    {
        AppPaths = appPaths;
        Home = home;
        XdgCacheHome = xdgCacheHome;
        XdgConfigHome = xdgConfigHome;
        XdgDataHome = xdgDataHome;
        XdgStateHome = xdgStateHome;
        XdgRuntimeDir = xdgRuntimeDir;
        IsRoot = isRoot;
    }

    public AppPaths AppPaths { get; }

    public bool IsRoot { get; }

    public string Home { get; }

    public string XdgCacheHome { get; }

    public string XdgConfigHome { get; }

    public string XdgDataHome { get; }

    public string XdgStateHome { get; }

    public string? XdgRuntimeDir { get; }

    public static ExpansionContext Create(IRuntimeEnvironment env)
    {
        var paths = AppPaths.Resolve(env);
        var home = paths.Home;
        if (env.IsRoot)
        {
            // Root mode ignores XDG_* and WINSCRUB_*_DIR; only the account home is trusted.
            return new ExpansionContext(
                paths,
                home,
                AppPaths.Canonicalize(Path.Combine(home, ".cache")),
                AppPaths.Canonicalize(Path.Combine(home, ".config")),
                AppPaths.Canonicalize(Path.Combine(home, ".local", "share")),
                AppPaths.Canonicalize(Path.Combine(home, ".local", "state")),
                null,
                true);
        }

        return new ExpansionContext(
            paths,
            home,
            AppPaths.Absolute(env, "XDG_CACHE_HOME") ?? Path.Combine(home, ".cache"),
            AppPaths.Absolute(env, "XDG_CONFIG_HOME") ?? Path.Combine(home, ".config"),
            AppPaths.Absolute(env, "XDG_DATA_HOME") ?? Path.Combine(home, ".local", "share"),
            AppPaths.Absolute(env, "XDG_STATE_HOME") ?? Path.Combine(home, ".local", "state"),
            AppPaths.Absolute(env, "XDG_RUNTIME_DIR"),
            false);
    }

    public string GetVariable(string name)
    {
        return name switch
        {
            "HOME" => Home,
            "XDG_CACHE_HOME" => XdgCacheHome,
            "XDG_CONFIG_HOME" => XdgConfigHome,
            "XDG_DATA_HOME" => XdgDataHome,
            "XDG_STATE_HOME" => XdgStateHome,
            "XDG_RUNTIME_DIR" => XdgRuntimeDir
                ?? throw new Safety.SafetyException("XDG_RUNTIME_DIR is not set."),
            _ => throw new Safety.SafetyException($"Unsupported path variable '${name}'."),
        };
    }
}
