using System;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace WinScrub.Core.Platform;

/// <summary>
/// Creates restore points through the Windows System Restore API (<c>SrClient.dll</c>).
/// </summary>
public sealed class WindowsRestorePointService : IRestorePointService
{
    private const uint BeginSystemChange = 100;
    private const uint ModifySettings = 12;
    private const int MaxDescriptionLength = 255;

    /// <inheritdoc />
    public RestorePointResult TryCreate(string description)
    {
        if (string.IsNullOrWhiteSpace(description))
        {
            description = "WinScrub";
        }

        if (description.Length > MaxDescriptionLength)
        {
            description = description.Substring(0, MaxDescriptionLength);
        }

        if (!IsWindows())
        {
            return RestorePointResult.Failure("Restore points are only available on Windows.");
        }

        try
        {
            var info = new RESTOREPOINTINFOW
            {
                dwEventType = BeginSystemChange,
                dwRestorePtType = ModifySettings,
                llSequenceNumber = 0,
                szDescription = description,
            };
            var status = new STATEMGRSTATUS
            {
                nStatus = 0,
                llSequenceNumber = 0,
            };

            bool ok = SRSetRestorePointW(ref info, ref status);
            if (!ok || status.nStatus != 0)
            {
                int errorCode = status.nStatus != 0 ? unchecked((int)status.nStatus) : Marshal.GetLastWin32Error();
                string message = errorCode != 0
                    ? new Win32Exception(errorCode).Message
                    : "The system refused to create a restore point.";
                return RestorePointResult.Failure(string.Format(
                    System.Globalization.CultureInfo.InvariantCulture,
                    "SRSetRestorePointW failed with error {0}: {1}",
                    errorCode,
                    message));
            }

            return RestorePointResult.Success("Restore point created.");
        }
        catch (Exception ex)
        {
            return RestorePointResult.Failure(ex.Message);
        }
    }

    private static bool IsWindows()
    {
        try
        {
            return Environment.OSVersion.Platform == PlatformID.Win32NT;
        }
        catch (PlatformNotSupportedException)
        {
            return false;
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct RESTOREPOINTINFOW
    {
        public uint dwEventType;
        public uint dwRestorePtType;
        public long llSequenceNumber;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string szDescription;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct STATEMGRSTATUS
    {
        public uint nStatus;
        public long llSequenceNumber;
    }

    [DllImport("SrClient.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SRSetRestorePointW(ref RESTOREPOINTINFOW pRestorePtSpec, ref STATEMGRSTATUS pSMgrStatus);
}
