using System;
using System.IO;
using System.Security;
using WinScrub.Core.Safety;

namespace WinScrub.Core.Cleaning;

/// <summary>
/// Runtime path re-validation for cleanup handlers. Every candidate path is normalized
/// again with <see cref="Path.GetFullPath(string)"/> at the moment of deletion, checked
/// against the declared root, and rejected when any component from the volume root down
/// to the target is a reparse point (symlink or junction), so deleting cannot be
/// redirected outside the declared root.
/// </summary>
internal static class PathGuard
{
    internal enum PathCheckResult
    {
        Safe,
        Invalid,
        OutsideRoot,
        ReparsePoint,
    }

    public static PathCheckResult Check(string allowedRoot, string candidate, out string normalized)
    {
        normalized = candidate;
        try
        {
            normalized = PathSafety.NormalizeFullPath(candidate);
            var normalizedRoot = PathSafety.NormalizeFullPath(allowedRoot);
            if (!PathSafety.IsWithinRoot(normalizedRoot, normalized))
            {
                return PathCheckResult.OutsideRoot;
            }
        }
        catch (Exception ex) when (ex is ArgumentException or ArgumentNullException or NotSupportedException or PathTooLongException)
        {
            return PathCheckResult.Invalid;
        }

        try
        {
            if (ContainsReparsePoint(normalized))
            {
                return PathCheckResult.ReparsePoint;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            // If the link state cannot be verified, refuse the deletion conservatively.
            return PathCheckResult.ReparsePoint;
        }

        return PathCheckResult.Safe;
    }

    private static bool ContainsReparsePoint(string normalizedPath)
    {
        var volumeRoot = Path.GetPathRoot(normalizedPath);
        if (string.IsNullOrEmpty(volumeRoot))
        {
            return true;
        }

        var remainder = normalizedPath.Substring(volumeRoot.Length);
        var segments = remainder.Split(
            new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
            StringSplitOptions.RemoveEmptyEntries);
        var current = volumeRoot;
        foreach (var segment in segments)
        {
            current = Path.Combine(current, segment);
            FileAttributes attributes;
            try
            {
                attributes = File.GetAttributes(current);
            }
            catch (FileNotFoundException)
            {
                return false;
            }
            catch (DirectoryNotFoundException)
            {
                return false;
            }

            if ((attributes & FileAttributes.ReparsePoint) != 0)
            {
                return true;
            }
        }

        return false;
    }
}
