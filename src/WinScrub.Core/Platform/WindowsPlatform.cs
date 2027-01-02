using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace WinScrub.Core.Platform;

/// <summary>
/// The real machine implementation of <see cref="IPlatform"/> for Windows hosts.
/// </summary>
public sealed class WindowsPlatform : IPlatform
{
    private const string SteamLocator = "steam";

    private static readonly TimeSpan OutputDrainTimeout = TimeSpan.FromSeconds(5);

    /// <inheritdoc />
    public string? GetEnvironmentVariable(string name)
    {
        return Environment.GetEnvironmentVariable(name);
    }

    /// <inheritdoc />
    public bool IsAdministrator
    {
        get
        {
            if (!IsWindows)
            {
                return false;
            }

            try
            {
                using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
                {
                    var principal = new WindowsPrincipal(identity);
                    return principal.IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch (Exception ex) when (ex is PlatformNotSupportedException
                                           || ex is UnauthorizedAccessException
                                           || ex is SecurityException
                                           || ex is InvalidOperationException)
            {
                return false;
            }
        }
    }

    /// <inheritdoc />
    public bool IsWindows
    {
        get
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
    }

    /// <inheritdoc />
    public string? ResolveLocator(string locator)
    {
        if (locator is null || !IsWindows || !string.Equals(locator, SteamLocator, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        string? steamPath = ReadRegistryString(Registry.CurrentUser, @"Software\Valve\Steam", "SteamPath")
            ?? ReadRegistryString(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath")
            ?? ReadRegistryString(Registry.LocalMachine, @"SOFTWARE\Valve\Steam", "InstallPath");

        if (string.IsNullOrWhiteSpace(steamPath))
        {
            return null;
        }

        return steamPath!.Replace('/', '\\');
    }

    /// <inheritdoc />
    public DriveSpace? GetDrive(string driveLetter)
    {
        string? letter = NormalizeDriveLetter(driveLetter);
        if (letter is null || !IsWindows)
        {
            return null;
        }

        try
        {
            var driveInfo = new DriveInfo(letter + ":\\");
            if (!driveInfo.IsReady)
            {
                return null;
            }

            return new DriveSpace(letter, driveInfo.TotalSize, driveInfo.AvailableFreeSpace, driveInfo.VolumeLabel);
        }
        catch (Exception ex) when (ex is ArgumentException
                                       || ex is IOException
                                       || ex is UnauthorizedAccessException
                                       || ex is SecurityException
                                       || ex is NotSupportedException)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public RecycleBinState QueryRecycleBin(string driveRoot)
    {
        if (!IsWindows)
        {
            return RecycleBinState.Failure("The Recycle Bin is only available on Windows.");
        }

        if (string.IsNullOrWhiteSpace(driveRoot))
        {
            return RecycleBinState.Failure("A drive root such as C:\\ is required.");
        }

        try
        {
            var info = new SHQUERYRBINFO
            {
                cbSize = Marshal.SizeOf(typeof(SHQUERYRBINFO)),
                i64Size = 0,
                i64NumItems = 0,
            };

            int hr = SHQueryRecycleBinW(driveRoot, ref info);
            if (hr != 0)
            {
                string message = new Win32Exception(hr).Message;
                return RecycleBinState.Failure(string.Format(
                    CultureInfo.InvariantCulture,
                    "SHQueryRecycleBinW failed with HRESULT 0x{0:X8}: {1}",
                    hr,
                    message));
            }

            return RecycleBinState.Success(info.i64Size, info.i64NumItems);
        }
        catch (Exception ex)
        {
            return RecycleBinState.Failure(ex.Message);
        }
    }

    /// <inheritdoc />
    public RecycleBinEmptyResult EmptyRecycleBin(string driveRoot)
    {
        if (!IsWindows)
        {
            return RecycleBinEmptyResult.Failure("The Recycle Bin is only available on Windows.");
        }

        if (string.IsNullOrWhiteSpace(driveRoot))
        {
            return RecycleBinEmptyResult.Failure("A drive root such as C:\\ is required.");
        }

        try
        {
            // SHERB_NOCONFIRMATION | SHERB_NOPROGRESSUI | SHERB_NOSOUND
            const uint flags = 0x00000001 | 0x00000002 | 0x00000004;
            int hr = SHEmptyRecycleBinW(IntPtr.Zero, driveRoot, flags);

            // S_OK (0) and S_FALSE (1) both mean the Recycle Bin was emptied.
            if (hr != 0 && hr != 1)
            {
                string message = new Win32Exception(hr).Message;

                // 0x80070003 (path not found) and 0x8000FFFF (catastrophic
                // failure) are what SHEmptyRecycleBinW returns for drives that
                // have no Recycle Bin at all — SUBST, RAM and similar volumes.
                // Nothing was deleted, so this is a note, not a failure.
                bool noBin = hr == unchecked((int)0x80070003) || hr == unchecked((int)0x8000FFFF);
                return RecycleBinEmptyResult.Failure(
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "SHEmptyRecycleBinW failed with HRESULT 0x{0:X8}: {1}",
                        hr,
                        message),
                    noBin);
            }

            return RecycleBinEmptyResult.Success();
        }
        catch (Exception ex)
        {
            return RecycleBinEmptyResult.Failure(ex.Message);
        }
    }

    /// <inheritdoc />
    public ProcessResult RunProcess(string fileName, string arguments, TimeSpan timeout, CancellationToken cancellationToken)
    {
        if (fileName is null)
        {
            throw new ArgumentNullException(nameof(fileName));
        }

        if (arguments is null)
        {
            throw new ArgumentNullException(nameof(arguments));
        }

        return Task.Run(() => RunProcessCoreAsync(fileName, arguments, timeout, cancellationToken))
            .GetAwaiter()
            .GetResult();
    }

    private static string? NormalizeDriveLetter(string driveLetter)
    {
        if (string.IsNullOrEmpty(driveLetter))
        {
            return null;
        }

        char letter = driveLetter[0];
        if (!IsAsciiLetter(letter))
        {
            return null;
        }

        if (driveLetter.Length == 1)
        {
            return Upper(letter);
        }

        if (driveLetter[1] != ':')
        {
            return null;
        }

        if (driveLetter.Length == 2)
        {
            return Upper(letter);
        }

        if (driveLetter.Length == 3 && (driveLetter[2] == '\\' || driveLetter[2] == '/'))
        {
            return Upper(letter);
        }

        return null;
    }

    private static bool IsAsciiLetter(char value)
    {
        return (value >= 'A' && value <= 'Z') || (value >= 'a' && value <= 'z');
    }

    private static string Upper(char letter)
    {
        return char.ToUpperInvariant(letter).ToString(CultureInfo.InvariantCulture);
    }

    private static string? ReadRegistryString(RegistryKey root, string subKeyPath, string valueName)
    {
        try
        {
            using (RegistryKey? key = root.OpenSubKey(subKeyPath, false))
            {
                if (key is null)
                {
                    return null;
                }

                return key.GetValue(valueName) as string;
            }
        }
        catch (Exception ex) when (ex is SecurityException
                                       || ex is UnauthorizedAccessException
                                       || ex is IOException
                                       || ex is ObjectDisposedException
                                       || ex is PlatformNotSupportedException)
        {
            return null;
        }
    }

    private static async Task<ProcessResult> RunProcessCoreAsync(
        string fileName,
        string arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var startInfo = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };

        var process = new Process { StartInfo = startInfo };
        try
        {
            try
            {
                if (!process.Start())
                {
                    return new ProcessResult(false, -1, string.Empty, "The process could not be started.");
                }
            }
            catch (Exception ex)
            {
                return new ProcessResult(false, -1, string.Empty, ex.Message);
            }

            Task<string> outputTask = process.StandardOutput.ReadToEndAsync();
            Task<string> errorTask = process.StandardError.ReadToEndAsync();
            Task exitTask = Task.Run(() => process.WaitForExit());

            using (cancellationToken.Register(() => KillProcess(process)))
            {
                bool timedOut = false;

                if (timeout != Timeout.InfiniteTimeSpan)
                {
                    Task delayTask = Task.Delay(timeout, cancellationToken);
                    Task finished = await Task.WhenAny(exitTask, delayTask).ConfigureAwait(false);
                    if (!ReferenceEquals(finished, exitTask))
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        timedOut = true;
                        KillProcess(process);
                        await Task.WhenAny(exitTask, Task.Delay(OutputDrainTimeout)).ConfigureAwait(false);
                    }
                }
                else
                {
                    await exitTask.ConfigureAwait(false);
                }

                cancellationToken.ThrowIfCancellationRequested();

                if (timedOut)
                {
                    await Task.WhenAny(Task.WhenAll(outputTask, errorTask), Task.Delay(OutputDrainTimeout))
                        .ConfigureAwait(false);
                    return new ProcessResult(
                        true,
                        -1,
                        CompletedOutput(outputTask),
                        CompletedOutput(errorTask),
                        timedOut: true);
                }

                string output = await outputTask.ConfigureAwait(false);
                string error = await errorTask.ConfigureAwait(false);
                int exitCode = process.ExitCode;
                return new ProcessResult(true, exitCode, output, error);
            }
        }
        finally
        {
            process.Dispose();
        }
    }

    private static string CompletedOutput(Task<string> task)
    {
        return task.Status == TaskStatus.RanToCompletion ? task.Result : string.Empty;
    }

    private static void KillProcess(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill();
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException
                                       || ex is Win32Exception
                                       || ex is NotSupportedException
                                       || ex is ObjectDisposedException)
        {
            // The process already exited or cannot be signalled; there is nothing to clean up.
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SHQUERYRBINFO
    {
        public int cbSize;
        public long i64Size;
        public long i64NumItems;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHQueryRecycleBinW")]
    private static extern int SHQueryRecycleBinW(string pszRootPath, ref SHQUERYRBINFO pSHQueryRBInfo);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHEmptyRecycleBinW")]
    private static extern int SHEmptyRecycleBinW(IntPtr hwnd, string? pszRootPath, uint dwFlags);
}
