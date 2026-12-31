using System;
using System.Collections.Generic;
using System.Text;

namespace WinScrub.Core.Manifest;

/// <summary>
/// Expands and validates manifest path templates such as
/// <c>%LOCALAPPDATA%\Microsoft\Windows\Explorer</c>.
/// </summary>
public static class PathTemplate
{
    /// <summary>
    /// Environment variables a path template is allowed to reference.
    /// </summary>
    public static IReadOnlyList<string> AllowedVariables { get; } = new[]
    {
        "LOCALAPPDATA",
        "APPDATA",
        "WINDIR",
        "SYSTEMDRIVE",
        "PROGRAMDATA",
        "TEMP",
        "USERPROFILE",
        "PROGRAMFILES",
        "PROGRAMFILES(X86)",
        "PUBLIC",
        "ALLUSERSPROFILE",
    };

    /// <summary>
    /// Checks a path template and returns the first problem found, or null when valid.
    /// </summary>
    public static string? Validate(string? template, bool locatorRelative)
    {
        if (string.IsNullOrWhiteSpace(template))
        {
            return "path must not be empty";
        }

        if (template!.IndexOf('\0') >= 0)
        {
            return "path must not contain a null character";
        }

        if (template.IndexOf('/') >= 0)
        {
            return "path must use backslash separators";
        }

        foreach (var segment in template.Split('\\'))
        {
            if (segment.Length == 0)
            {
                return "path must not contain empty segments";
            }

            if (segment == "." || segment == "..")
            {
                return "path must not contain '.' or '..' segments";
            }
        }

        if (locatorRelative)
        {
            if (template.Length >= 2 && template[1] == ':')
            {
                return "locator-relative path must not start with a drive letter";
            }

            if (template.StartsWith("\\", StringComparison.Ordinal))
            {
                return "locator-relative path must not be rooted";
            }
        }
        else if (!template.StartsWith("%", StringComparison.Ordinal))
        {
            return "path must start with an allowed %VARIABLE%";
        }

        var allowed = new HashSet<string>(AllowedVariables, StringComparer.OrdinalIgnoreCase);
        var index = 0;
        while (index < template.Length)
        {
            var open = template.IndexOf('%', index);
            if (open < 0)
            {
                break;
            }

            var close = template.IndexOf('%', open + 1);
            if (close < 0)
            {
                return "path contains an unterminated %VARIABLE%";
            }

            var name = template.Substring(open + 1, close - open - 1);
            if (name.Length == 0)
            {
                return "path contains an empty %VARIABLE%";
            }

            if (!allowed.Contains(name))
            {
                return $"path uses unsupported variable %{name}%";
            }

            if (locatorRelative)
            {
                return "locator-relative path must not contain %VARIABLE%";
            }

            index = close + 1;
        }

        if (locatorRelative && template.IndexOf('%') >= 0)
        {
            return "locator-relative path must not contain '%'";
        }

        return null;
    }

    /// <summary>
    /// Expands allowed variables using <paramref name="lookup"/>; an unknown or missing
    /// value is left as written so callers can decide how to report it.
    /// </summary>
    public static string Expand(string template, Func<string, string?> lookup)
    {
        if (template is null)
        {
            throw new ArgumentNullException(nameof(template));
        }

        if (lookup is null)
        {
            throw new ArgumentNullException(nameof(lookup));
        }

        var builder = new StringBuilder(template.Length);
        var index = 0;
        while (index < template.Length)
        {
            var open = template.IndexOf('%', index);
            if (open < 0)
            {
                builder.Append(template, index, template.Length - index);
                break;
            }

            builder.Append(template, index, open - index);
            var close = template.IndexOf('%', open + 1);
            if (close < 0)
            {
                builder.Append(template, open, template.Length - open);
                break;
            }

            var name = template.Substring(open + 1, close - open - 1);
            var value = lookup(name);
            if (value is null)
            {
                builder.Append('%').Append(name).Append('%');
            }
            else
            {
                builder.Append(value);
            }

            index = close + 1;
        }

        return builder.ToString();
    }
}
