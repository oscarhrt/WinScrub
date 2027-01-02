namespace WinScrub.Linux.Core;

/// <summary>Product identity used by the CLI and the release artifacts.</summary>
public static class CoreInfo
{
    public const string ProductName = "WinScrub Linux CLI";
    public const string ExecutableName = "winscrub";

    public static string Version { get; } = ResolveVersion();

    private static string ResolveVersion()
    {
        var attribute = typeof(CoreInfo).Assembly
            .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>()
            .FirstOrDefault();
        var version = attribute?.InformationalVersion;
        if (string.IsNullOrWhiteSpace(version))
        {
            return "0.0.0";
        }

        var plus = version.IndexOf('+');
        return plus >= 0 ? version[..plus] : version;
    }
}

/// <summary>
/// Stable process exit codes. They are part of the CLI contract and documented in the
/// README and architecture document.
/// </summary>
public static class ExitCodes
{
    public const int Success = 0;
    public const int GeneralFailure = 1;
    public const int InvalidArguments = 2;
    public const int AdministratorRequired = 3;
    public const int UserCancelled = 4;
}

/// <summary>Thrown for invalid command-line arguments or selections.</summary>
public sealed class CliUsageException : Exception
{
    public CliUsageException(string message) : base(message)
    {
    }
}

/// <summary>Thrown when a selected cleanup item requires root privileges.</summary>
public sealed class AdministratorRequiredException : Exception
{
    public AdministratorRequiredException(string message) : base(message)
    {
    }
}

/// <summary>Thrown when manifest validation fails; carries every validation error.</summary>
public sealed class ManifestValidationException : Exception
{
    public ManifestValidationException(IReadOnlyList<string> errors)
        : base("Manifest validation failed:\n  - " + string.Join("\n  - ", errors))
    {
        Errors = errors;
    }

    public IReadOnlyList<string> Errors { get; }
}
