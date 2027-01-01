using System;
using System.IO;

namespace WinScrub.Core.Safety;

/// <summary>
/// Pure helpers for normalizing drives and full paths and for containment checks.
/// </summary>
public static class PathSafety
{
    /// <summary>
    /// Normalizes a drive designator to its uppercase single-letter form, for example
    /// <c>"c"</c>, <c>"C:"</c>, <c>"c:\"</c>, <c>"C:/"</c>, <c>"d\\"</c> or <c>"D:/"</c> all become <c>"C"</c> / <c>"D"</c>.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="drive"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="drive"/> is not a valid drive designator.</exception>
    public static string NormalizeDrive(string drive)
    {
        if (drive is null)
        {
            throw new ArgumentNullException(nameof(drive));
        }

        var value = drive.Trim();
        var letter = value.Length > 0 ? value[0] : '\0';

        if (!IsAsciiLetter(letter))
        {
            throw new ArgumentException(
                $"'{drive}' is not a valid drive designator. Expected a letter, optionally followed by ':' and a directory separator.",
                nameof(drive));
        }

        // Valid patterns:
        // "C" (single letter)
        // "C:" (letter + colon)
        // "C:\" or "C:/" (letter + colon + directory separator)
        // "C\\" or "C/" (letter + directory separator, implies colon)
        var isValid = false;

        if (value.Length == 1)
        {
            // Single letter
            isValid = true;
        }
        else if (value.Length >= 2)
        {
            var second = value[1];
            if (second == ':')
            {
                // "C:" or "C:\" or "C:/"
                if (value.Length == 2)
                {
                    isValid = true; // "C:"
                }
                else if (value.Length == 3 && IsDirectorySeparator(value[2]))
                {
                    isValid = true; // "C:\" or "C:/"
                }
            }
            else if (IsDirectorySeparator(second))
            {
                // "C\" or "C/" - implies "C:"
                if (value.Length == 2)
                {
                    isValid = true; // "C\" or "C/"
                }
            }
        }

        if (!isValid)
        {
            throw new ArgumentException(
                $"'{drive}' is not a valid drive designator. Expected a letter, optionally followed by ':' and a directory separator.",
                nameof(drive));
        }

        return char.ToUpperInvariant(letter).ToString();
    }

    /// <summary>
    /// Returns the uppercase drive letter of an absolute drive path such as
    /// <c>"C:\Windows"</c>. Relative paths (including drive-relative paths such as
    /// <c>"C:foo"</c>) and UNC paths return <see langword="null"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    public static string? GetDriveLetter(string path)
    {
        if (path is null)
        {
            throw new ArgumentNullException(nameof(path));
        }

        if (path.Length == 0 || !Path.IsPathRooted(path))
        {
            return null;
        }

        var root = Path.GetPathRoot(path);

        if (root is null
            || root.Length < 3
            || !IsAsciiLetter(root[0])
            || root[1] != ':'
            || !IsDirectorySeparator(root[2]))
        {
            return null;
        }

        return char.ToUpperInvariant(root[0]).ToString();
    }

    /// <summary>
    /// Returns whether <paramref name="path"/> is the same directory as
    /// <paramref name="root"/> or is located beneath it. Both paths are normalized with
    /// <see cref="Path.GetFullPath(string)"/>, trailing separators are ignored, the
    /// comparison is case-insensitive, and directory boundaries are respected (so
    /// <c>C:\foo</c> does not contain <c>C:\foobar</c>).
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="root"/> or <paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentException">Either path is empty or invalid.</exception>
    public static bool IsWithinRoot(string root, string path)
    {
        if (root is null)
        {
            throw new ArgumentNullException(nameof(root));
        }

        if (path is null)
        {
            throw new ArgumentNullException(nameof(path));
        }

        var normalizedRoot = NormalizeFullPath(root);
        var normalizedPath = NormalizeFullPath(path);

        if (string.Equals(normalizedRoot, normalizedPath, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var prefix = EndsWithSeparator(normalizedRoot)
            ? normalizedRoot
            : normalizedRoot + Path.DirectorySeparatorChar;

        return normalizedPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Returns the fully qualified form of <paramref name="path"/> with any trailing
    /// directory separator removed. A drive root such as <c>C:\</c> keeps its separator.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty or invalid.</exception>
    public static string NormalizeFullPath(string path)
    {
        if (path is null)
        {
            throw new ArgumentNullException(nameof(path));
        }

        if (path.Length == 0)
        {
            throw new ArgumentException("Path must not be empty.", nameof(path));
        }

        var fullPath = Path.GetFullPath(path);

        return TrimTrailingSeparators(fullPath);
    }

    private static string TrimTrailingSeparators(string fullPath)
    {
        var root = Path.GetPathRoot(fullPath);

        if (root is not null && string.Equals(root, fullPath, StringComparison.OrdinalIgnoreCase))
        {
            return fullPath;
        }

        var end = fullPath.Length;

        while (end > 0 && IsDirectorySeparator(fullPath[end - 1]))
        {
            end--;
        }

        return end == 0 || end == fullPath.Length
            ? fullPath
            : fullPath.Substring(0, end);
    }

    private static bool EndsWithSeparator(string value)
    {
        return value.Length > 0 && IsDirectorySeparator(value[value.Length - 1]);
    }

    private static bool IsDirectorySeparator(char value)
    {
        return value == '\\' || value == '/';
    }

    private static bool IsAsciiLetter(char value)
    {
        return (value >= 'A' && value <= 'Z') || (value >= 'a' && value <= 'z');
    }
}
