using WinScrub.Linux.Core.Runtime;

namespace WinScrub.Linux.Core.Safety;

/// <summary>
/// Enforces the cleanup boundary: a cleanup root may never be '/', $HOME, an ancestor of
/// $HOME, a pseudo filesystem, or WinScrub's own config/data/state directory. Candidate
/// files are re-checked against the root and against symlinks before every operation.
/// </summary>
public sealed class PathGuard
{
    private static readonly string[] DeniedRoots = ["/proc", "/sys", "/dev"];
    private readonly ExpansionContext _context;
    private readonly string[] _protectedDirectories;

    public PathGuard(ExpansionContext context)
    {
        _context = context;
        var paths = context.AppPaths;
        _protectedDirectories =
        [
            paths.ConfigDirectory,
            paths.DataDirectory,
            paths.StateDirectory,
            Path.Combine(context.XdgCacheHome, "winscrub"),
        ];
    }

    public ExpansionContext Context => _context;

    public static string Normalize(string path) => AppPaths.Trim(Path.GetFullPath(path));

    public static bool IsSameOrDescendant(string candidate, string parent)
    {
        var c = Normalize(candidate);
        var p = Normalize(parent);
        if (string.Equals(c, p, StringComparison.Ordinal))
        {
            return true;
        }

        var prefix = p == "/" ? "/" : p + Path.DirectorySeparatorChar;
        return c.StartsWith(prefix, StringComparison.Ordinal);
    }

    /// <summary>Validates a cleanup root and returns its normalized canonical path. Throws SafetyException when forbidden.</summary>
    public string ValidateRoot(string path)
    {
        var normalized = Normalize(path);
        if (normalized == "/" || normalized.Length == 0 ||
            string.Equals(normalized, Path.GetPathRoot(normalized), StringComparison.Ordinal))
        {
            throw new SafetyException("The filesystem root '/' is never a cleanup root.");
        }

        var info = FileSystemProbe.Probe(normalized);
        if (info.Exists)
        {
            if (info.Kind == FileKind.SymbolicLink)
            {
                throw new SafetyException($"Cleanup root '{normalized}' is a symbolic link.");
            }

            if (info.IsSpecial)
            {
                throw new SafetyException($"Cleanup root '{normalized}' is a special file.");
            }

            if (!info.IsDirectory)
            {
                throw new SafetyException($"Cleanup root '{normalized}' is not a directory.");
            }

            if (OperatingSystem.IsLinux())
            {
                if (_context.IsRoot && LinuxNative.GetEuid() == 0 &&
                    (info.Uid != 0 || info.IsGroupOrWorldWritable))
                {
                    throw new SafetyException(
                        $"Cleanup root '{normalized}' must be owned by root and not group/world writable in root mode.");
                }

                // Canonicalize the existing root. Symlinked base directories such as
                // /home -> /var/home are valid system layouts; the root itself must still not
                // be a symbolic link (checked above), and every component below it is checked
                // again before each file operation.
                var resolved = LinuxNative.TryRealPath(normalized);
                if (resolved is null)
                {
                    throw new SafetyException($"Cleanup root '{normalized}' cannot be resolved.");
                }

                normalized = Normalize(resolved);
            }
        }

        var home = Normalize(_context.Home);
        if (string.Equals(normalized, home, StringComparison.Ordinal))
        {
            throw new SafetyException("$HOME itself is never a cleanup root.");
        }

        if (IsSameOrDescendant(home, normalized))
        {
            throw new SafetyException($"'{normalized}' contains $HOME and is not an allowed cleanup root.");
        }

        foreach (var denied in DeniedRoots)
        {
            if (IsSameOrDescendant(normalized, denied))
            {
                throw new SafetyException($"'{normalized}' is inside a pseudo filesystem and is not allowed.");
            }
        }

        foreach (var protectedDirectory in _protectedDirectories)
        {
            if (IsSameOrDescendant(normalized, protectedDirectory))
            {
                throw new SafetyException($"'{normalized}' is inside WinScrub's own state directory and is protected.");
            }
        }

        return normalized;
    }

    /// <summary>
    /// Validates a --path filter. The filter narrows which files are scanned or cleaned; it
    /// must exist, must not be '/', $HOME, an ancestor of $HOME, a protected directory or a
    /// symbolic link, and on Linux it must resolve to itself (no symbolic-link component).
    /// </summary>
    public string ValidateFilter(string path)
    {
        var normalized = Normalize(path);
        if (normalized == "/" || normalized.Length == 0 ||
            string.Equals(normalized, Path.GetPathRoot(normalized), StringComparison.Ordinal))
        {
            throw new SafetyException("The filesystem root '/' is never a valid --path filter.");
        }

        var info = FileSystemProbe.Probe(normalized);
        if (!info.Exists)
        {
            throw new SafetyException($"--path '{normalized}' does not exist.");
        }

        if (info.Kind == FileKind.SymbolicLink)
        {
            throw new SafetyException($"--path '{normalized}' is a symbolic link.");
        }

        if (info.IsSpecial)
        {
            throw new SafetyException($"--path '{normalized}' is a special file.");
        }

        if (OperatingSystem.IsLinux())
        {
            // Allow symlinked base directories (for example /home -> /var/home); the filter
            // itself must not be a link, and is canonicalized before the boundary checks.
            var resolved = LinuxNative.TryRealPath(normalized);
            if (resolved is null)
            {
                throw new SafetyException($"--path '{normalized}' cannot be resolved.");
            }

            normalized = Normalize(resolved);
        }

        var home = Normalize(_context.Home);
        if (string.Equals(normalized, home, StringComparison.Ordinal) || IsSameOrDescendant(home, normalized))
        {
            throw new SafetyException($"'{normalized}' contains $HOME and is not a valid --path filter.");
        }

        foreach (var denied in DeniedRoots)
        {
            if (IsSameOrDescendant(normalized, denied))
            {
                throw new SafetyException($"'{normalized}' is inside a pseudo filesystem and is not allowed.");
            }
        }

        if (IsProtectedPath(normalized))
        {
            throw new SafetyException($"'{normalized}' is inside WinScrub's own state directory and is protected.");
        }

        return normalized;
    }

    public bool IsProtectedPath(string path)
    {
        foreach (var protectedDirectory in _protectedDirectories)
        {
            if (IsSameOrDescendant(path, protectedDirectory))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Verifies that a candidate path is inside the root, is not protected, and that no
    /// component below the root is a symbolic link. Returns false with a reason otherwise.
    /// </summary>
    public bool TryValidateCandidate(string root, string candidate, out string normalized, out string reason)
    {
        normalized = Normalize(candidate);
        reason = string.Empty;

        if (!IsSameOrDescendant(normalized, root))
        {
            reason = "path escapes the allowed root";
            return false;
        }

        if (IsProtectedPath(normalized))
        {
            reason = "path is inside WinScrub's own state directory";
            return false;
        }

        // Re-check the root itself before every operation: it must still be a real
        // directory. Its canonical form is used for the containment comparison so that a
        // symlinked base directory (for example /home -> /var/home) works.
        var rootInfo = FileSystemProbe.Probe(root);
        if (!rootInfo.Exists || !rootInfo.IsDirectory)
        {
            reason = "allowed root is missing or is not a real directory";
            return false;
        }

        if (OperatingSystem.IsLinux() && _context.IsRoot && LinuxNative.GetEuid() == 0 &&
            (rootInfo.Uid != 0 || rootInfo.IsGroupOrWorldWritable))
        {
            reason = "allowed root is not owned by root or is group/world writable";
            return false;
        }

        string? canonicalRoot = null;
        if (OperatingSystem.IsLinux())
        {
            var resolvedRoot = LinuxNative.TryRealPath(root);
            if (resolvedRoot is null)
            {
                reason = "allowed root cannot be resolved";
                return false;
            }

            canonicalRoot = Normalize(resolvedRoot);
        }

        // Check every component from the root down to the candidate. lstat does not follow
        // symbolic links, so a link at any level is caught before the file is touched.
        var relative = normalized.Length == root.Length
            ? string.Empty
            : normalized[(root.Length + 1)..];
        var current = root;
        var components = relative.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < components.Length; i++)
        {
            current = Path.Combine(current, components[i]);
            var info = FileSystemProbe.Probe(current);
            if (!info.Exists)
            {
                if (i == components.Length - 1)
                {
                    // The candidate vanished; the caller reports it as skipped.
                    return true;
                }

                reason = "path component does not exist";
                return false;
            }

            if (info.Kind == FileKind.SymbolicLink)
            {
                reason = "path contains a symbolic link";
                return false;
            }
        }

        if (OperatingSystem.IsLinux())
        {
            var resolvedCandidate = LinuxNative.TryRealPath(normalized);
            if (resolvedCandidate is null || canonicalRoot is null ||
                !IsSameOrDescendant(resolvedCandidate, canonicalRoot))
            {
                reason = "resolved path escapes the allowed root";
                return false;
            }
        }

        return true;
    }
}
