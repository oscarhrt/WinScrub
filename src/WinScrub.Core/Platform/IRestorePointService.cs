using System;

namespace WinScrub.Core.Platform;

/// <summary>
/// Creates a Windows system restore point before a cleanup run.
/// </summary>
public interface IRestorePointService
{
    /// <summary>
    /// Attempts to create a system restore point with the given description.
    /// Never throws for expected platform or permission failures; the outcome is
    /// reported through <see cref="RestorePointResult"/>.
    /// </summary>
    /// <param name="description">Description stored with the restore point.</param>
    RestorePointResult TryCreate(string description);
}

/// <summary>
/// Outcome of a restore point creation attempt.
/// </summary>
public sealed class RestorePointResult
{
    private RestorePointResult(bool succeeded, string message)
    {
        Succeeded = succeeded;
        Message = message ?? throw new ArgumentNullException(nameof(message));
    }

    public static RestorePointResult Success(string message)
    {
        return new RestorePointResult(true, message);
    }

    public static RestorePointResult Failure(string message)
    {
        return new RestorePointResult(false, message);
    }

    public bool Succeeded { get; }

    public string Message { get; }
}
