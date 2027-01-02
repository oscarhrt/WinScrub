namespace WinScrub.Linux.Core.Runtime;

public enum FileKind
{
    Missing,
    Regular,
    Directory,
    SymbolicLink,
    Fifo,
    Socket,
    Device,
    Unknown,
}

public readonly record struct FileEntryInfo(bool Exists, FileKind Kind, uint LinkCount)
{
    public bool IsRegular => Kind == FileKind.Regular;

    public bool IsDirectory => Kind == FileKind.Directory;

    public bool IsSymlink => Kind == FileKind.SymbolicLink;

    public bool IsSpecial => Kind is FileKind.Fifo or FileKind.Socket or FileKind.Device or FileKind.Unknown;
}

/// <summary>Classifies filesystem entries without following symlinks.</summary>
public static class FileSystemProbe
{
    public static FileEntryInfo Probe(string path)
    {
        if (OperatingSystem.IsLinux())
        {
            if (LinuxNative.TryLStat(path, out var kind, out var linkCount))
            {
                return new FileEntryInfo(true, kind, linkCount);
            }

            return new FileEntryInfo(false, FileKind.Missing, 0);
        }

        // Development-host fallback (Windows). The shipped product only targets Linux.
        try
        {
            if (!File.Exists(path) && !Directory.Exists(path))
            {
                return new FileEntryInfo(false, FileKind.Missing, 0);
            }

            var attributes = File.GetAttributes(path);
            if ((attributes & FileAttributes.ReparsePoint) != 0)
            {
                return new FileEntryInfo(true, FileKind.SymbolicLink, 1);
            }

            if ((attributes & FileAttributes.Directory) != 0)
            {
                return new FileEntryInfo(true, FileKind.Directory, 1);
            }

            return new FileEntryInfo(true, FileKind.Regular, 1);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new FileEntryInfo(false, FileKind.Missing, 0);
        }
    }

    public static bool TryGetSize(string path, out long size)
    {
        try
        {
            var info = new FileInfo(path);
            if (info.Exists)
            {
                size = info.Length;
                return true;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }

        size = 0;
        return false;
    }

    public static bool TryGetLastWriteTimeUtc(string path, out DateTime lastWriteTimeUtc)
    {
        try
        {
            var info = new FileInfo(path);
            if (info.Exists)
            {
                lastWriteTimeUtc = info.LastWriteTimeUtc;
                return true;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }

        lastWriteTimeUtc = default;
        return false;
    }
}
