using System.Globalization;
using WinScrub.Gui.Helpers;

namespace WinScrub.Gui.Services;

/// <summary>
/// Internal bridge so view models under Services can reach UiStrings without extra
/// using directives in every file.
/// </summary>
public static class UiStringsBridge
{
    public static string Get(string key)
    {
        return UiStrings.Get(key);
    }

    public static string? TryGet(string key)
    {
        return UiStrings.TryGet(key);
    }

    public static string Format(string key, params object[] args)
    {
        return UiStrings.Format(key, args);
    }

    public static string Bytes(long bytes)
    {
        return Helpers.ByteFormat.Format(bytes);
    }
}
