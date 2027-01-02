using System.Text;
using System.Text.RegularExpressions;

namespace WinScrub.Linux.Core.Safety;

/// <summary>
/// Glob matching for manifest patterns. '/' is the separator; '*' and '?' never cross a
/// separator, '**' crosses directories, and character classes are supported.
/// </summary>
public static class Wildcard
{
    private static readonly Dictionary<string, Regex> Cache = new(StringComparer.Ordinal);

    public static bool HasWildcard(string pattern) =>
        pattern.IndexOfAny(['*', '?', '[']) >= 0;

    public static bool IsMatch(string pattern, string text)
    {
        Regex regex;
        lock (Cache)
        {
            if (!Cache.TryGetValue(pattern, out regex!))
            {
                regex = ToRegex(pattern);
                Cache[pattern] = regex;
            }
        }

        return regex.IsMatch(text);
    }

    /// <summary>Matches a manifest file pattern against a path relative to the location root.</summary>
    public static bool IsMatchFilePattern(string pattern, string relativePath)
    {
        var normalized = relativePath.Replace('\\', '/');
        // A pattern without a separator is a file-name glob: match the name at any depth.
        var text = pattern.Contains('/') ? normalized : normalized[(normalized.LastIndexOf('/') + 1)..];
        return IsMatch(pattern, text);
    }

    public static Regex ToRegex(string pattern)
    {
        var builder = new StringBuilder("^");
        for (var i = 0; i < pattern.Length; i++)
        {
            var c = pattern[i];
            switch (c)
            {
                case '*':
                    if (i + 1 < pattern.Length && pattern[i + 1] == '*')
                    {
                        i++;
                        if (i + 1 < pattern.Length && pattern[i + 1] == '/')
                        {
                            i++;
                            builder.Append("(?:.*/)?");
                        }
                        else
                        {
                            builder.Append(".*");
                        }
                    }
                    else
                    {
                        builder.Append("[^/]*");
                    }

                    break;
                case '?':
                    builder.Append("[^/]");
                    break;
                case '[':
                    {
                        var end = pattern.IndexOf(']', i + 1);
                        if (end < 0)
                        {
                            builder.Append("\\[");
                            break;
                        }

                        var body = pattern[(i + 1)..end];
                        if (body.StartsWith('!'))
                        {
                            body = "^" + body[1..];
                        }

                        builder.Append('[').Append(body).Append(']');
                        i = end;
                        break;
                    }
                default:
                    builder.Append(Regex.Escape(c.ToString()));
                    break;
            }
        }

        builder.Append('$');
        return new Regex(builder.ToString(), RegexOptions.CultureInvariant | RegexOptions.Compiled);
    }
}
