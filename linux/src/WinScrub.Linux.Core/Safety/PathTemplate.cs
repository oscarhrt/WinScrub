using WinScrub.Linux.Core.Runtime;

namespace WinScrub.Linux.Core.Safety;

/// <summary>
/// Parses manifest path templates. Only the allowlisted variables $HOME, $XDG_CACHE_HOME,
/// $XDG_CONFIG_HOME, $XDG_DATA_HOME, $XDG_STATE_HOME and $XDG_RUNTIME_DIR are accepted, and
/// only as the first segment. Literal absolute paths are allowed; '.', '..', empty segments,
/// trailing separators and '~' are rejected.
/// </summary>
public static class PathTemplate
{
    public static readonly IReadOnlyList<string> AllowedVariables =
    [
        "HOME", "XDG_CACHE_HOME", "XDG_CONFIG_HOME", "XDG_DATA_HOME", "XDG_STATE_HOME", "XDG_RUNTIME_DIR",
    ];

    public static bool IsVariableTemplate(string template) => template.StartsWith('$');

    public static string GetVariableName(string template)
    {
        if (!template.StartsWith('$'))
        {
            throw new SafetyException($"Template '{template}' does not start with a variable.");
        }

        var slash = template.IndexOf('/');
        return slash < 0 ? template[1..] : template[1..slash];
    }

    public static IReadOnlyList<string> GetRemainderSegments(string template)
    {
        var slash = template.IndexOf('/');
        if (slash < 0)
        {
            return [];
        }

        return template[(slash + 1)..].Split('/');
    }

    /// <summary>Validates the template syntax and variable allowlist; returns the path segments.</summary>
    public static IReadOnlyList<string> Validate(string template)
    {
        if (string.IsNullOrWhiteSpace(template))
        {
            throw new SafetyException("Path template is empty.");
        }

        if (template.Contains('\0'))
        {
            throw new SafetyException("Path template contains a NUL character.");
        }

        if (template.Contains('\\'))
        {
            throw new SafetyException($"Path template '{template}' must use '/' separators.");
        }

        if (template.StartsWith('~'))
        {
            throw new SafetyException($"Path template '{template}' uses '~'; use an allowlisted variable instead.");
        }

        if (template.EndsWith('/'))
        {
            throw new SafetyException($"Path template '{template}' must not end with '/'.");
        }

        IReadOnlyList<string> segments;
        if (IsVariableTemplate(template))
        {
            var variable = GetVariableName(template);
            if (!AllowedVariables.Contains(variable, StringComparer.Ordinal))
            {
                throw new SafetyException($"Path template '{template}' uses unsupported variable '${variable}'.");
            }

            segments = GetRemainderSegments(template);
        }
        else
        {
            if (!template.StartsWith('/'))
            {
                throw new SafetyException($"Path template '{template}' must be absolute or start with an allowlisted variable.");
            }

            segments = template[1..].Split('/');
        }

        foreach (var segment in segments)
        {
            if (segment.Length == 0)
            {
                throw new SafetyException($"Path template '{template}' contains an empty segment.");
            }

            if (segment is "." or "..")
            {
                throw new SafetyException($"Path template '{template}' contains a relative segment.");
            }

            if (segment.Contains('$'))
            {
                throw new SafetyException($"Path template '{template}' uses a variable outside the first segment.");
            }
        }

        return segments;
    }

    /// <summary>Expands a template to concrete existing paths, expanding wildcard segments without following symlinks.</summary>
    public static IReadOnlyList<string> Expand(string template, ExpansionContext context, List<string>? notes = null)
    {
        var segments = Validate(template);
        string basePath;
        if (IsVariableTemplate(template))
        {
            basePath = context.GetVariable(GetVariableName(template));
        }
        else
        {
            basePath = "/";
        }

        var current = new List<string> { AppPaths.Trim(Path.GetFullPath(basePath)) };
        foreach (var segment in segments)
        {
            var next = new List<string>();
            if (Wildcard.HasWildcard(segment))
            {
                foreach (var directory in current)
                {
                    if (!IsRealDirectory(directory))
                    {
                        continue;
                    }

                    IEnumerable<string> children;
                    try
                    {
                        children = Directory.EnumerateFileSystemEntries(directory);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        continue;
                    }

                    foreach (var child in children)
                    {
                        var name = Path.GetFileName(child);
                        if (!Wildcard.IsMatch(segment, name))
                        {
                            continue;
                        }

                        var info = FileSystemProbe.Probe(child);
                        if (info.Kind == FileKind.SymbolicLink)
                        {
                            notes?.Add($"skipped symbolic link '{AppPaths.Trim(Path.GetFullPath(child))}'");
                            continue;
                        }

                        next.Add(AppPaths.Trim(Path.GetFullPath(child)));
                    }
                }
            }
            else
            {
                foreach (var directory in current)
                {
                    var candidate = AppPaths.Trim(Path.GetFullPath(Path.Combine(directory, segment)));
                    // Never descend through a symbolic link: a literal segment that names
                    // a link is dropped just like a wildcard match would be.
                    if (FileSystemProbe.Probe(candidate).Kind == FileKind.SymbolicLink)
                    {
                        notes?.Add($"skipped symbolic link '{candidate}'");
                        continue;
                    }

                    next.Add(candidate);
                }
            }

            current = next;
            if (current.Count == 0)
            {
                break;
            }
        }

        return current;
    }

    private static bool IsRealDirectory(string path)
    {
        var info = FileSystemProbe.Probe(path);
        if (!info.IsDirectory)
        {
            return false;
        }

        if (!OperatingSystem.IsLinux())
        {
            return true;
        }

        var resolved = LinuxNative.TryRealPath(path);
        return resolved is not null && string.Equals(AppPaths.Trim(resolved), AppPaths.Trim(path), StringComparison.Ordinal);
    }
}
