using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace WinScrub.Linux.Core.Runtime;

/// <summary>Abstraction over the process environment so commands and tests can run hermetically.</summary>
public interface IRuntimeEnvironment
{
    string? GetEnvironmentVariable(string name);
    bool IsRoot { get; }

    /// <summary>
    /// The account home directory used when running as root. In root mode this value is
    /// trusted instead of HOME/XDG_* environment variables.
    /// </summary>
    string? RootHome { get; }

    DateTimeOffset Now { get; }
    string OsDescription { get; }
    string Architecture { get; }
    ICommandRunner CommandRunner { get; }

    /// <summary>
    /// Resolves an allowlisted external program to a fixed absolute path without using
    /// PATH. Returns null when the program is not available.
    /// </summary>
    string? FindExecutable(string name);
}

/// <summary>Runs external programs without a shell. The CLI never invokes sudo.</summary>
public interface ICommandRunner
{
    CommandResult Run(string fileName, IReadOnlyList<string> arguments);
}

public sealed record CommandResult(int ExitCode, string StandardOutput, string StandardError, bool Started);

public sealed class SystemRuntimeEnvironment : IRuntimeEnvironment
{
    public static SystemRuntimeEnvironment Instance { get; } = new();

    public string? GetEnvironmentVariable(string name) => Environment.GetEnvironmentVariable(name);

    public bool IsRoot => OperatingSystem.IsLinux() && LinuxNative.GetEuid() == 0;

    public string? RootHome
    {
        get
        {
            if (!OperatingSystem.IsLinux())
            {
                return null;
            }

            try
            {
                foreach (var line in File.ReadLines("/etc/passwd"))
                {
                    var fields = line.Split(':');
                    if (fields.Length >= 6 && fields[2] == "0" && fields[5].StartsWith('/'))
                    {
                        return fields[5];
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }

            return "/root";
        }
    }

    public DateTimeOffset Now => DateTimeOffset.Now;

    public string OsDescription => RuntimeInformation.OSDescription;

    public string Architecture => RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant();

    public ICommandRunner CommandRunner { get; } = new ProcessCommandRunner();

    public string? FindExecutable(string name)
    {
        var candidates = name switch
        {
            "journalctl" => new[]
            {
                "/usr/bin/journalctl", "/bin/journalctl", "/usr/sbin/journalctl",
                "/run/current-system/sw/bin/journalctl",
            },
            "apt-get" => new[] { "/usr/bin/apt-get", "/bin/apt-get" },
            "dnf" => new[] { "/usr/bin/dnf", "/bin/dnf" },
            "pacman" => new[] { "/usr/bin/pacman", "/bin/pacman" },
            _ => [],
        };

        foreach (var candidate in candidates)
        {
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }
}

public sealed class ProcessCommandRunner : ICommandRunner
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(10);

    public CommandResult Run(string fileName, IReadOnlyList<string> arguments)
    {
        var startInfo = new ProcessStartInfo(fileName)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        try
        {
            using var process = Process.Start(startInfo);
            if (process is null)
            {
                return new CommandResult(-1, string.Empty, $"Failed to start '{fileName}'.", false);
            }

            var standardOutput = process.StandardOutput.ReadToEndAsync();
            var standardError = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(Timeout))
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (InvalidOperationException)
                {
                }

                return new CommandResult(-1, standardOutput.GetAwaiter().GetResult(),
                    $"'{fileName}' timed out after {Timeout.TotalMinutes:0} minutes.", true);
            }

            process.WaitForExit();
            return new CommandResult(process.ExitCode, standardOutput.GetAwaiter().GetResult(),
                standardError.GetAwaiter().GetResult(), true);
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException)
        {
            return new CommandResult(-1, string.Empty, ex.Message, false);
        }
    }
}
