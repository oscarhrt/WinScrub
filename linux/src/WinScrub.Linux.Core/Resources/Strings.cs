using System.Globalization;
using System.Resources;

namespace WinScrub.Linux.Core.Resources;

/// <summary>Reads item strings from the embedded neutral .resx resource.</summary>
public static class Strings
{
    private static readonly ResourceManager Manager = new(
        "WinScrub.Linux.Core.Resources.Strings",
        typeof(Strings).Assembly);

    public static string Get(string key)
    {
        return Manager.GetString(key, CultureInfo.InvariantCulture) ?? key;
    }

    public static string ItemTitle(string id) => Get($"Item.{id}.Title");

    public static string ItemDescription(string id) => Get($"Item.{id}.Description");
}
