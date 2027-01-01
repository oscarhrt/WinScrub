namespace WinScrub.Tests;

using System;
using System.Collections.Generic;
using WinScrub.Core.Safety;

[TestClass]
public sealed class WildcardTests
{
    [TestMethod]
    public void Matches_ExactName_IgnoresCase()
    {
        Assert.IsTrue(Wildcard.Matches("readme.txt", "README.TXT"));
        Assert.IsTrue(Wildcard.Matches("README.TXT", "readme.txt"));
        Assert.IsFalse(Wildcard.Matches("readme.txt", "readme.md"));
    }

    [TestMethod]
    public void Matches_Star_MatchesAnySequenceIncludingEmpty()
    {
        Assert.IsTrue(Wildcard.Matches("*.tmp", "a.tmp"));
        Assert.IsTrue(Wildcard.Matches("*.tmp", ".tmp"));
        Assert.IsTrue(Wildcard.Matches("a*", "a"));
        Assert.IsTrue(Wildcard.Matches("*a*", "banana"));
        Assert.IsTrue(Wildcard.Matches("*", ""));
        Assert.IsFalse(Wildcard.Matches("*.tmp", "a.tmp.bak"));
    }

    [TestMethod]
    public void Matches_QuestionMark_MatchesExactlyOneCharacter()
    {
        Assert.IsTrue(Wildcard.Matches("file?.log", "file1.LOG"));
        Assert.IsFalse(Wildcard.Matches("file?.log", "file12.log"));
        Assert.IsFalse(Wildcard.Matches("file?.log", "file.log"));
    }

    [TestMethod]
    public void Matches_MultipleStarsAndBacktracking_Works()
    {
        Assert.IsTrue(Wildcard.Matches("a*b*c", "axxbyyc"));
        Assert.IsTrue(Wildcard.Matches("*.log.*", "app.log.1"));
        Assert.IsTrue(Wildcard.Matches("**a**", "a"));
        Assert.IsTrue(Wildcard.Matches("a*b?", "ab1"));
        Assert.IsTrue(Wildcard.Matches("a*b", "abbb"));
    }

    [TestMethod]
    public void Matches_OtherCharactersAreLiteral()
    {
        Assert.IsTrue(Wildcard.Matches("file[1].txt", "file[1].TXT"));
        Assert.IsFalse(Wildcard.Matches("file[1].txt", "file1.txt"));
        Assert.IsTrue(Wildcard.Matches("a.b", "a.b"));
        Assert.IsFalse(Wildcard.Matches("a.b", "axb"));
        Assert.IsTrue(Wildcard.Matches("", ""));
        Assert.IsFalse(Wildcard.Matches("", "x"));
    }

    [TestMethod]
    public void Matches_NullArguments_Throw()
    {
        Assert.Throws<ArgumentNullException>(() => Wildcard.Matches(null!, "a"));
        Assert.Throws<ArgumentNullException>(() => Wildcard.Matches("*", null!));
    }

    [TestMethod]
    public void MatchesAny_ReturnsTrueWhenAnyPatternMatches()
    {
        var patterns = new List<string> { "*.tmp", "*.log", "Thumbs.db" };

        Assert.IsTrue(Wildcard.MatchesAny(patterns, "cache.TMP"));
        Assert.IsTrue(Wildcard.MatchesAny(patterns, "thumbs.DB"));
        Assert.IsFalse(Wildcard.MatchesAny(patterns, "notes.txt"));
    }

    [TestMethod]
    public void MatchesAny_EmptyList_MatchesNothing()
    {
        Assert.IsFalse(Wildcard.MatchesAny(Array.Empty<string>(), "anything"));
    }

    [TestMethod]
    public void MatchesAny_NullArgumentsOrNullElement_Throw()
    {
        Assert.Throws<ArgumentNullException>(() => Wildcard.MatchesAny(null!, "a"));
        Assert.Throws<ArgumentNullException>(() => Wildcard.MatchesAny(new[] { "*" }, null!));
        Assert.Throws<ArgumentNullException>(() => Wildcard.MatchesAny(new string[] { null! }, "a"));
    }
}

[TestClass]
public sealed class PathSafetyTests
{
    [TestMethod]
    public void NormalizeDrive_ValidDesignators_ReturnUppercaseLetter()
    {
        Assert.AreEqual("C", PathSafety.NormalizeDrive("c"));
        Assert.AreEqual("C", PathSafety.NormalizeDrive("C"));
        Assert.AreEqual("C", PathSafety.NormalizeDrive("c:"));
        Assert.AreEqual("C", PathSafety.NormalizeDrive("C:\\"));
        Assert.AreEqual("C", PathSafety.NormalizeDrive("c:/"));
        Assert.AreEqual("D", PathSafety.NormalizeDrive("d"));
    }

    [TestMethod]
    public void NormalizeDrive_InvalidDesignators_ThrowArgumentException()
    {
        Assert.Throws<ArgumentException>(() => PathSafety.NormalizeDrive(""));
        Assert.Throws<ArgumentException>(() => PathSafety.NormalizeDrive("1"));
        Assert.Throws<ArgumentException>(() => PathSafety.NormalizeDrive("CC"));
        Assert.Throws<ArgumentException>(() => PathSafety.NormalizeDrive("C:\\Windows"));
        Assert.Throws<ArgumentException>(() => PathSafety.NormalizeDrive("C:foo"));
        Assert.Throws<ArgumentException>(() => PathSafety.NormalizeDrive(":"));
        Assert.Throws<ArgumentException>(() => PathSafety.NormalizeDrive("C::"));
    }

    [TestMethod]
    public void NormalizeDrive_Null_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => PathSafety.NormalizeDrive(null!));
    }

    [TestMethod]
    public void GetDriveLetter_AbsoluteDrivePath_ReturnsUppercaseLetter()
    {
        Assert.AreEqual("C", PathSafety.GetDriveLetter("C:\\Windows"));
        Assert.AreEqual("C", PathSafety.GetDriveLetter("c:\\"));
        Assert.AreEqual("D", PathSafety.GetDriveLetter("d:/temp/file.txt"));
    }

    [TestMethod]
    public void GetDriveLetter_RelativeOrUncPath_ReturnsNull()
    {
        Assert.IsNull(PathSafety.GetDriveLetter("Windows"));
        Assert.IsNull(PathSafety.GetDriveLetter("..\\somewhere"));
        Assert.IsNull(PathSafety.GetDriveLetter("\\\\server\\share"));
        Assert.IsNull(PathSafety.GetDriveLetter("\\\\server\\share\\dir"));
        Assert.IsNull(PathSafety.GetDriveLetter("C:relative"));
    }

    [TestMethod]
    public void GetDriveLetter_Null_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => PathSafety.GetDriveLetter(null!));
    }

    [TestMethod]
    public void IsWithinRoot_PathInsideRoot_ReturnsTrue()
    {
        Assert.IsTrue(PathSafety.IsWithinRoot("C:\\foo", "C:\\foo\\bar"));
        Assert.IsTrue(PathSafety.IsWithinRoot("C:\\foo", "C:\\foo\\sub\\file.txt"));
    }

    [TestMethod]
    public void IsWithinRoot_RootItself_ReturnsTrue()
    {
        Assert.IsTrue(PathSafety.IsWithinRoot("C:\\foo", "C:\\foo"));
        Assert.IsTrue(PathSafety.IsWithinRoot("C:\\foo\\", "C:\\foo"));
        Assert.IsTrue(PathSafety.IsWithinRoot("C:\\", "C:\\"));
        Assert.IsTrue(PathSafety.IsWithinRoot("C:\\", "C:\\Windows"));
    }

    [TestMethod]
    public void IsWithinRoot_CaseInsensitiveAndTrailingSeparators_Ignored()
    {
        Assert.IsTrue(PathSafety.IsWithinRoot("C:\\Foo", "c:\\foo\\bar\\"));
        Assert.IsTrue(PathSafety.IsWithinRoot("c:\\FOO\\", "C:\\foo\\BAR"));
        Assert.IsTrue(PathSafety.IsWithinRoot("C:/foo", "C:\\foo\\bar"));
    }

    [TestMethod]
    public void IsWithinRoot_DirectoryBoundary_NotConfusedByPrefix()
    {
        Assert.IsFalse(PathSafety.IsWithinRoot("C:\\foo", "C:\\foobar"));
        Assert.IsFalse(PathSafety.IsWithinRoot("C:\\foo\\", "C:\\foobar\\baz"));
        Assert.IsFalse(PathSafety.IsWithinRoot("C:\\foo", "C:\\foo.txt"));
    }

    [TestMethod]
    public void IsWithinRoot_DotDotEscape_ReturnsFalse()
    {
        Assert.IsFalse(PathSafety.IsWithinRoot("C:\\foo", "C:\\foo\\..\\bar"));
        Assert.IsFalse(PathSafety.IsWithinRoot("C:\\foo\\bar", "C:\\foo\\bar\\..\\..\\Windows"));
        Assert.IsFalse(PathSafety.IsWithinRoot("C:\\foo", "C:\\foo\\.."));
    }

    [TestMethod]
    public void IsWithinRoot_DotDotThatStaysInside_ReturnsTrue()
    {
        Assert.IsTrue(PathSafety.IsWithinRoot("C:\\foo", "C:\\foo\\bar\\..\\baz"));
    }

    [TestMethod]
    public void IsWithinRoot_DifferentRoots_ReturnFalse()
    {
        Assert.IsFalse(PathSafety.IsWithinRoot("C:\\foo", "D:\\foo"));
        Assert.IsFalse(PathSafety.IsWithinRoot("C:\\", "D:\\"));
    }

    [TestMethod]
    public void IsWithinRoot_NullArguments_ThrowArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => PathSafety.IsWithinRoot(null!, "C:\\foo"));
        Assert.Throws<ArgumentNullException>(() => PathSafety.IsWithinRoot("C:\\foo", null!));
    }

    [TestMethod]
    public void IsWithinRoot_EmptyPath_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => PathSafety.IsWithinRoot("", "C:\\foo"));
        Assert.Throws<ArgumentException>(() => PathSafety.IsWithinRoot("C:\\foo", ""));
    }

    [TestMethod]
    public void NormalizeFullPath_TrimsTrailingSeparators()
    {
        Assert.AreEqual("C:\\foo", PathSafety.NormalizeFullPath("C:\\foo\\"));
        Assert.AreEqual("C:\\foo", PathSafety.NormalizeFullPath("C:\\foo\\\\"));
        Assert.AreEqual("C:\\foo", PathSafety.NormalizeFullPath("C:/foo/"));
        Assert.AreEqual("C:\\foo\\bar", PathSafety.NormalizeFullPath("C:\\foo\\bar"));
    }

    [TestMethod]
    public void NormalizeFullPath_KeepsDriveRootBackslash()
    {
        Assert.AreEqual("C:\\", PathSafety.NormalizeFullPath("C:\\"));
        Assert.AreEqual("C:\\", PathSafety.NormalizeFullPath("C:/"));
        Assert.AreEqual("c:\\", PathSafety.NormalizeFullPath("c:\\"));
    }

    [TestMethod]
    public void NormalizeFullPath_ResolvesDotDotAndCurrentDirectory()
    {
        Assert.AreEqual("C:\\bar", PathSafety.NormalizeFullPath("C:\\foo\\..\\bar"));
        Assert.AreEqual("C:\\", PathSafety.NormalizeFullPath("C:\\foo\\.."));
        Assert.AreEqual("C:\\foo", PathSafety.NormalizeFullPath("C:\\foo\\."));
    }

    [TestMethod]
    public void NormalizeFullPath_EmptyOrNull_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => PathSafety.NormalizeFullPath(null!));
        Assert.Throws<ArgumentException>(() => PathSafety.NormalizeFullPath(""));
    }

    [TestMethod]
    public void NormalizeFullPath_InvalidCharacters_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => PathSafety.NormalizeFullPath("C:\\foo\0bar"));
    }
}
