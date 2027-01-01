using System;
using System.Collections.Generic;

namespace WinScrub.Core.Safety;

/// <summary>
/// Case-insensitive file-name wildcard matching. Only <c>*</c> (any sequence of
/// characters, including none) and <c>?</c> (one character) are special; every other
/// character matches itself literally.
/// </summary>
public static class Wildcard
{
    /// <summary>
    /// Returns true when <paramref name="name"/> matches <paramref name="pattern"/>,
    /// ignoring case.
    /// </summary>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="pattern"/> or <paramref name="name"/> is null.
    /// </exception>
    public static bool Matches(string pattern, string name)
    {
        if (pattern is null)
        {
            throw new ArgumentNullException(nameof(pattern));
        }

        if (name is null)
        {
            throw new ArgumentNullException(nameof(name));
        }

        var patternIndex = 0;
        var nameIndex = 0;
        var lastStar = -1;
        var starMatchStart = 0;

        while (nameIndex < name.Length)
        {
            if (patternIndex < pattern.Length
                && (pattern[patternIndex] == '?' || CharactersEqual(pattern[patternIndex], name[nameIndex])))
            {
                patternIndex++;
                nameIndex++;
            }
            else if (patternIndex < pattern.Length && pattern[patternIndex] == '*')
            {
                lastStar = patternIndex;
                patternIndex++;
                starMatchStart = nameIndex;
            }
            else if (lastStar >= 0)
            {
                // Let the most recent star consume one more character and retry.
                patternIndex = lastStar + 1;
                nameIndex = ++starMatchStart;
            }
            else
            {
                return false;
            }
        }

        while (patternIndex < pattern.Length && pattern[patternIndex] == '*')
        {
            patternIndex++;
        }

        return patternIndex == pattern.Length;
    }

    /// <summary>
    /// Returns true when <paramref name="name"/> matches at least one of
    /// <paramref name="patterns"/>. An empty list matches nothing.
    /// </summary>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="patterns"/> or <paramref name="name"/> is null, or an element of
    /// <paramref name="patterns"/> is null.
    /// </exception>
    public static bool MatchesAny(IReadOnlyList<string> patterns, string name)
    {
        if (patterns is null)
        {
            throw new ArgumentNullException(nameof(patterns));
        }

        if (name is null)
        {
            throw new ArgumentNullException(nameof(name));
        }

        for (var i = 0; i < patterns.Count; i++)
        {
            if (Matches(patterns[i], name))
            {
                return true;
            }
        }

        return false;
    }

    private static bool CharactersEqual(char left, char right)
    {
        return char.ToUpperInvariant(left) == char.ToUpperInvariant(right);
    }
}
