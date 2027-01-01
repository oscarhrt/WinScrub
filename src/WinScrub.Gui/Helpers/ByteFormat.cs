using System;
using System.Globalization;

namespace WinScrub.Gui.Helpers;

/// <summary>
/// Formats byte counts for display, for example <c>1.23 GB</c>.
/// </summary>
public static class ByteFormat
{
    private static readonly string[] UnitKeys =
    {
        "Unit.Bytes", "Unit.KB", "Unit.MB", "Unit.GB", "Unit.TB", "Unit.PB",
    };

    public static string Format(long bytes)
    {
        if (bytes < 0)
        {
            bytes = 0;
        }

        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < UnitKeys.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        var unitText = UiStrings.Get(UnitKeys[unit]);
        if (unit == 0)
        {
            return string.Format(CultureInfo.CurrentCulture, "{0:N0} {1}", value, unitText);
        }

        return string.Format(CultureInfo.CurrentCulture, "{0:0.##} {1}", value, unitText);
    }
}
