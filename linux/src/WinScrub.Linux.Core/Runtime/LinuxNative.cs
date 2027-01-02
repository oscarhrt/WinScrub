using System.Runtime.InteropServices;

namespace WinScrub.Linux.Core.Runtime;

/// <summary>
/// Thin libc bindings used on Linux. The stat buffer is read with the field offsets of
/// glibc on x86_64 and aarch64; only the file type and link count are needed.
/// </summary>
internal static class LinuxNative
{
    private const int StatBufferSize = 512;

    [DllImport("libc", EntryPoint = "geteuid")]
    private static extern uint GetEuidNative();

    [DllImport("libc", SetLastError = true, EntryPoint = "lstat")]
    private static extern int LStatNative([MarshalAs(UnmanagedType.LPUTF8Str)] string path, byte[] buffer);

    [DllImport("libc", SetLastError = true, EntryPoint = "realpath")]
    private static extern IntPtr RealPathNative([MarshalAs(UnmanagedType.LPUTF8Str)] string path, IntPtr resolved);

    [DllImport("libc", EntryPoint = "free")]
    private static extern void FreeNative(IntPtr pointer);

    public static uint GetEuid() => GetEuidNative();

    public static bool TryLStat(string path, out FileKind kind, out uint linkCount, out uint uid, out uint mode)
    {
        kind = FileKind.Unknown;
        linkCount = 1;
        uid = uint.MaxValue;
        mode = 0;
        if (!OperatingSystem.IsLinux())
        {
            return false;
        }

        var buffer = new byte[StatBufferSize];
        if (LStatNative(path, buffer) != 0)
        {
            return false;
        }

        switch (RuntimeInformation.ProcessArchitecture)
        {
            case Architecture.X64:
                // glibc x86_64: st_dev(8) st_ino(8) st_nlink(8) st_mode(4) st_uid(4)
                mode = BitConverter.ToUInt32(buffer, 24);
                uid = BitConverter.ToUInt32(buffer, 28);
                linkCount = (uint)BitConverter.ToUInt64(buffer, 16);
                break;
            case Architecture.Arm64:
                // glibc aarch64: st_dev(8) st_ino(8) st_mode(4) st_nlink(4) st_uid(4)
                mode = BitConverter.ToUInt32(buffer, 16);
                linkCount = BitConverter.ToUInt32(buffer, 20);
                uid = BitConverter.ToUInt32(buffer, 24);
                break;
            default:
                return false;
        }

        kind = (mode & 0xF000) switch
        {
            0x8000 => FileKind.Regular,
            0x4000 => FileKind.Directory,
            0xA000 => FileKind.SymbolicLink,
            0x1000 => FileKind.Fifo,
            0xC000 => FileKind.Socket,
            0x2000 or 0x6000 => FileKind.Device,
            _ => FileKind.Unknown,
        };
        return true;
    }

    public static string? TryRealPath(string path)
    {
        if (!OperatingSystem.IsLinux())
        {
            return null;
        }

        var pointer = RealPathNative(path, IntPtr.Zero);
        if (pointer == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            return Marshal.PtrToStringUTF8(pointer);
        }
        finally
        {
            FreeNative(pointer);
        }
    }
}
