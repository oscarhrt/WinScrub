using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace WinScrub.Linux.Core.Runtime;

/// <summary>Abstraction over the process environment so commands and tests can run hermetically.</summary>
public interface IRuntimeEnvironment
{
    string? GetEnvironmentVariable(string name);
    bool IsRoot { get; }
    DateTimeOffset Now { get; }
    string OsDescription { get; }
    string Architecture { get; }
    ICommandRunner CommandRunner { get; }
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

    public DateTimeOffset Now => DateTimeOffset.Now;

    public string OsDescription => RuntimeInformation.OSDescription;

    public string Architecture => RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant();

    public ICommandRunner CommandRunner { get; } = new ProcessCommandRunner();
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
