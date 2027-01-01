using System;
using System.Runtime.InteropServices;

public static class ElevCheck
{
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool OpenProcessToken(IntPtr h, uint access, out IntPtr tok);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool GetTokenInformation(IntPtr tok, int cls, out int info, int len, out int ret);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr h);

    public static string Check(int pid)
    {
        IntPtr h = OpenProcess(0x1000, false, pid);
        if (h == IntPtr.Zero)
        {
            return "OpenProcess failed " + Marshal.GetLastWin32Error();
        }

        IntPtr tok;
        if (!OpenProcessToken(h, 0x8, out tok))
        {
            CloseHandle(h);
            return "OpenToken failed " + Marshal.GetLastWin32Error();
        }

        int info;
        int ret;
        bool ok = GetTokenInformation(tok, 20, out info, 4, out ret);
        CloseHandle(tok);
        CloseHandle(h);
        return ok ? (info == 1 ? "Elevated" : "Not elevated") : "GetInfo failed " + Marshal.GetLastWin32Error();
    }
}
