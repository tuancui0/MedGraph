using System.Data;

namespace MedGraph.Shared;

public interface ICurrentUser
{
    Guid? UserId { get; }
    bool IsInRole(string role);
    bool IsMedicalReviewer { get; }
    string? IpAddress { get; }
    string TraceId { get; }
}

public static class CurrentUserExtensions
{
    public static Guid RequireUserId(this ICurrentUser user) =>
        user.UserId ?? throw new AppException(ErrorKind.Unauthorized, "unauthorized", "Authentication is required.");

    public static bool IsAdmin(this ICurrentUser user) => user.IsInRole(Roles.Admin);

    public static bool IsAuthor(this ICurrentUser user) => user.IsInRole(Roles.Teacher) || user.IsInRole(Roles.Admin);
}

/// <summary>Runs work in one database transaction.</summary>
public interface ITransactionRunner
{
    Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken ct,
        IsolationLevel isolation = IsolationLevel.ReadCommitted);

    /// <summary>
    /// Runs "create if missing" work, running it once more if a simultaneous request created the row first.
    /// The work must read the current state itself and must not run inside an outer transaction.
    /// </summary>
    Task<T> RetryOnDuplicateAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken ct);
}
