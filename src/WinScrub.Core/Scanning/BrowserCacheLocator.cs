using System;
using System.Collections.Generic;
using System.IO;
using WinScrub.Core.Manifest;
using WinScrub.Core.Platform;

namespace WinScrub.Core.Scanning;

/// <summary>
/// Internal record for a browser cache location to scan.
/// </summary>
internal sealed class BrowserLocation
{
    public BrowserLocation(string path, bool isFile, bool recursive, IReadOnlyList<string> patterns, IReadOnlyList<string> excludes)
    {
        Path = path ?? throw new ArgumentNullException(nameof(path));
        IsFile = isFile;
        Recursive = recursive;
        Patterns = patterns ?? throw new ArgumentNullException(nameof(patterns));
        Excludes = excludes ?? throw new ArgumentNullException(nameof(excludes));
    }

    public string Path { get; }
    public bool IsFile { get; }
    public bool Recursive { get; }
    public IReadOnlyList<string> Patterns { get; }
    public IReadOnlyList<string> Excludes { get; }
}

/// <summary>
/// Builds browser cache locations for scanning.
/// </summary>
internal static class BrowserCacheLocator
{
    /// <summary>
    /// Gets all browser cache/cookie locations for the given parameters.
    /// </summary>
    public static IEnumerable<BrowserLocation> GetLocations(BrowserCacheParameters parameters, IPlatform platform)
    {
        if (parameters is null)
        {
            throw new ArgumentNullException(nameof(parameters));
        }
        if (platform is null)
        {
            throw new ArgumentNullException(nameof(platform));
        }

        foreach (var provider in parameters.Providers)
        {
            switch (provider)
            {
                case BrowserProvider.WinInet:
                    foreach (var loc in GetWinInetLocations(parameters.Target, platform))
                    {
                        yield return loc;
                    }
                    break;

                case BrowserProvider.Chrome:
                    foreach (var loc in GetChromeLocations(parameters.Target, platform))
                    {
                        yield return loc;
                    }
                    break;

                case BrowserProvider.Edge:
                    foreach (var loc in GetEdgeLocations(parameters.Target, platform))
                    {
                        yield return loc;
                    }
                    break;

                case BrowserProvider.Firefox:
                    foreach (var loc in GetFirefoxLocations(parameters.Target, platform))
                    {
                        yield return loc;
                    }
                    break;
            }
        }
    }

    private static IEnumerable<BrowserLocation> GetWinInetLocations(BrowserCacheTarget target, IPlatform platform)
    {
        var localAppData = platform.GetEnvironmentVariable("LOCALAPPDATA");
        if (!string.IsNullOrEmpty(localAppData))
        {
            if (target == BrowserCacheTarget.Cache)
            {
                // WinINET cache
                var inetCache = Path.Combine(localAppData, @"Microsoft\Windows\INetCache");
                yield return new BrowserLocation(inetCache, false, true, Array.Empty<string>(), Array.Empty<string>());
            }
            else if (target == BrowserCacheTarget.Cookies)
            {
                // WinINET cookies
                var inetCookies = Path.Combine(localAppData, @"Microsoft\Windows\INetCookies");
                yield return new BrowserLocation(inetCookies, false, true, Array.Empty<string>(), Array.Empty<string>());

                // Legacy cookies location
                var appData = platform.GetEnvironmentVariable("APPDATA");
                if (!string.IsNullOrEmpty(appData))
                {
                    var legacyCookies = Path.Combine(appData, @"Microsoft\Windows\Cookies");
                    yield return new BrowserLocation(legacyCookies, false, true, Array.Empty<string>(), Array.Empty<string>());
                }
            }
        }
    }

    private static IEnumerable<BrowserLocation> GetChromeLocations(BrowserCacheTarget target, IPlatform platform)
    {
        var localAppData = platform.GetEnvironmentVariable("LOCALAPPDATA");
        if (string.IsNullOrEmpty(localAppData))
        {
            yield break;
        }

        var userDataRoot = Path.Combine(localAppData, @"Google\Chrome\User Data");
        if (!Directory.Exists(userDataRoot))
        {
            yield break;
        }

        // Profile directories: Default, Profile *, Guest Profile
        string[] profileDirs;
        try
        {
            profileDirs = Directory.GetDirectories(userDataRoot);
        }
        catch
        {
            yield break;
        }

        foreach (var profileDir in profileDirs)
        {
            var profileName = Path.GetFileName(profileDir);
            if (!IsChromeProfileDirectory(profileName))
            {
                continue;
            }

            if (target == BrowserCacheTarget.Cache)
            {
                // Per-profile cache directories
                var cacheDirs = new[]
                {
                    Path.Combine(profileDir, "Cache"),
                    Path.Combine(profileDir, "Code Cache"),
                    Path.Combine(profileDir, "GPUCache"),
                    Path.Combine(profileDir, "ShaderCache"),
                    Path.Combine(profileDir, "GrShaderCache"),
                    Path.Combine(profileDir, "DawnGraphiteCache"),
                    Path.Combine(profileDir, "DawnWebGPUCache"),
                    Path.Combine(profileDir, "GraphiteDawnCache"),
                    Path.Combine(profileDir, "Service Worker", "CacheStorage"),
                    Path.Combine(profileDir, "Service Worker", "ScriptCache"),
                    Path.Combine(profileDir, "Media Cache"),
                    Path.Combine(profileDir, "Shared Dictionary"),
                };

                foreach (var cacheDir in cacheDirs)
                {
                    yield return new BrowserLocation(cacheDir, false, true, Array.Empty<string>(), Array.Empty<string>());
                }
            }
            else if (target == BrowserCacheTarget.Cookies)
            {
                // Cookies files (new Network\Cookies, legacy Cookies)
                var cookiesNew = Path.Combine(profileDir, "Network", "Cookies");
                var cookiesOld = Path.Combine(profileDir, "Cookies");
                yield return new BrowserLocation(cookiesNew, true, false, Array.Empty<string>(), Array.Empty<string>());
                yield return new BrowserLocation(cookiesOld, true, false, Array.Empty<string>(), Array.Empty<string>());
            }
        }

        // User Data root-level cache directories (not profile-specific)
        if (target == BrowserCacheTarget.Cache)
        {
            var rootCacheDirs = new[]
            {
                Path.Combine(userDataRoot, "ShaderCache"),
                Path.Combine(userDataRoot, "GrShaderCache"),
                Path.Combine(userDataRoot, "DawnCache"),
                Path.Combine(userDataRoot, "DawnGraphiteCache"),
                Path.Combine(userDataRoot, "DawnWebGPUCache"),
                Path.Combine(userDataRoot, "GraphiteDawnCache"),
                Path.Combine(userDataRoot, "component_crx_cache"),
                Path.Combine(userDataRoot, "extensions_crx_cache"),
            };

            foreach (var cacheDir in rootCacheDirs)
            {
                yield return new BrowserLocation(cacheDir, false, true, Array.Empty<string>(), Array.Empty<string>());
            }
        }
    }

    private static IEnumerable<BrowserLocation> GetEdgeLocations(BrowserCacheTarget target, IPlatform platform)
    {
        var localAppData = platform.GetEnvironmentVariable("LOCALAPPDATA");
        if (string.IsNullOrEmpty(localAppData))
        {
            yield break;
        }

        var userDataRoot = Path.Combine(localAppData, @"Microsoft\Edge\User Data");
        if (!Directory.Exists(userDataRoot))
        {
            yield break;
        }

        // Same profile structure as Chrome
        string[] profileDirs;
        try
        {
            profileDirs = Directory.GetDirectories(userDataRoot);
        }
        catch
        {
            yield break;
        }

        foreach (var profileDir in profileDirs)
        {
            var profileName = Path.GetFileName(profileDir);
            if (!IsChromeProfileDirectory(profileName)) // Edge uses same naming
            {
                continue;
            }

            if (target == BrowserCacheTarget.Cache)
            {
                var cacheDirs = new[]
                {
                    Path.Combine(profileDir, "Cache"),
                    Path.Combine(profileDir, "Code Cache"),
                    Path.Combine(profileDir, "GPUCache"),
                    Path.Combine(profileDir, "ShaderCache"),
                    Path.Combine(profileDir, "GrShaderCache"),
                    Path.Combine(profileDir, "DawnGraphiteCache"),
                    Path.Combine(profileDir, "DawnWebGPUCache"),
                    Path.Combine(profileDir, "GraphiteDawnCache"),
                    Path.Combine(profileDir, "Service Worker", "CacheStorage"),
                    Path.Combine(profileDir, "Service Worker", "ScriptCache"),
                    Path.Combine(profileDir, "Media Cache"),
                    Path.Combine(profileDir, "Shared Dictionary"),
                };

                foreach (var cacheDir in cacheDirs)
                {
                    yield return new BrowserLocation(cacheDir, false, true, Array.Empty<string>(), Array.Empty<string>());
                }
            }
            else if (target == BrowserCacheTarget.Cookies)
            {
                var cookiesNew = Path.Combine(profileDir, "Network", "Cookies");
                var cookiesOld = Path.Combine(profileDir, "Cookies");
                yield return new BrowserLocation(cookiesNew, true, false, Array.Empty<string>(), Array.Empty<string>());
                yield return new BrowserLocation(cookiesOld, true, false, Array.Empty<string>(), Array.Empty<string>());
            }
        }

        // User Data root-level
        if (target == BrowserCacheTarget.Cache)
        {
            var rootCacheDirs = new[]
            {
                Path.Combine(userDataRoot, "ShaderCache"),
                Path.Combine(userDataRoot, "GrShaderCache"),
                Path.Combine(userDataRoot, "DawnCache"),
                Path.Combine(userDataRoot, "DawnGraphiteCache"),
                Path.Combine(userDataRoot, "DawnWebGPUCache"),
                Path.Combine(userDataRoot, "GraphiteDawnCache"),
            };

            foreach (var cacheDir in rootCacheDirs)
            {
                yield return new BrowserLocation(cacheDir, false, true, Array.Empty<string>(), Array.Empty<string>());
            }
        }
    }

    private static IEnumerable<BrowserLocation> GetFirefoxLocations(BrowserCacheTarget target, IPlatform platform)
    {
        // Firefox profiles are in %APPDATA%\Mozilla\Firefox\Profiles
        // Cache is in %LOCALAPPDATA%\Mozilla\Firefox\Profiles\<profile>\cache2
        // Also startupCache in LOCALAPPDATA

        var appData = platform.GetEnvironmentVariable("APPDATA");
        var localAppData = platform.GetEnvironmentVariable("LOCALAPPDATA");

        if (string.IsNullOrEmpty(appData) || string.IsNullOrEmpty(localAppData))
        {
            yield break;
        }

        var profilesRootAppData = Path.Combine(appData, @"Mozilla\Firefox\Profiles");
        var profilesRootLocal = Path.Combine(localAppData, @"Mozilla\Firefox\Profiles");

        if (!Directory.Exists(profilesRootAppData) && !Directory.Exists(profilesRootLocal))
        {
            yield break;
        }

        var profileDirs = new List<string>();

        if (Directory.Exists(profilesRootAppData))
        {
            try
            {
                profileDirs.AddRange(Directory.GetDirectories(profilesRootAppData));
            }
            catch { }
        }

        if (Directory.Exists(profilesRootLocal))
        {
            try
            {
                profileDirs.AddRange(Directory.GetDirectories(profilesRootLocal));
            }
            catch { }
        }

        foreach (var profileDir in profileDirs)
        {
            if (target == BrowserCacheTarget.Cache)
            {
                // cache2 directory
                var cache2 = Path.Combine(profileDir, "cache2");
                yield return new BrowserLocation(cache2, false, true, Array.Empty<string>(), Array.Empty<string>());

                // startupCache
                var startupCache = Path.Combine(profileDir, "startupCache");
                yield return new BrowserLocation(startupCache, false, true, Array.Empty<string>(), Array.Empty<string>());
            }
            else if (target == BrowserCacheTarget.Cookies)
            {
                // cookies.sqlite
                var cookiesSqlite = Path.Combine(profileDir, "cookies.sqlite");
                yield return new BrowserLocation(cookiesSqlite, true, false, Array.Empty<string>(), Array.Empty<string>());
            }
        }
    }

    private static bool IsChromeProfileDirectory(string name)
    {
        if (string.Equals(name, "Default", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        if (string.Equals(name, "Guest Profile", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        if (name.StartsWith("Profile ", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        return false;
    }
}