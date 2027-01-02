namespace WinScrub.Linux.Core.Safety;

/// <summary>Raised when a path or template violates the cleanup safety model.</summary>
public sealed class SafetyException : Exception
{
    public SafetyException(string message) : base(message)
    {
    }
}
