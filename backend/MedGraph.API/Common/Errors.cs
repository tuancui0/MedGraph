using System.Diagnostics;
using MedGraph.Shared;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MedGraph.API.Common;

/// <summary>Turns exceptions into RFC 9457 problem details without leaking internals.</summary>
public class AppExceptionHandler(IProblemDetailsService problems, ILogger<AppExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        var (status, code, title, errors) = Map(exception);
        if (status >= 500) logger.LogError(exception, "Unhandled error");

        context.Response.StatusCode = status;
        if (status == StatusCodes.Status503ServiceUnavailable) context.Response.Headers.RetryAfter = "10";
        var details = new ProblemDetails { Status = status, Title = title, Type = $"https://medgraph/errors/{code}" };
        details.Extensions["code"] = code;
        if (errors is not null) details.Extensions["errors"] = errors;

        return await problems.TryWriteAsync(new ProblemDetailsContext { HttpContext = context, ProblemDetails = details });
    }

    private static (int, string, string, IReadOnlyDictionary<string, string[]>?) Map(Exception exception)
    {
        switch (exception)
        {
            case AppException app:
                return ((int)app.Kind, app.Code, app.Message, app.Errors);
            case DbUpdateConcurrencyException:
                return (412, "stale_version", "The resource was changed by someone else. Reload it and try again.", null);
            case BadHttpRequestException bad:
                return (bad.StatusCode, "bad_request", "The request could not be read.", null);
        }

        if (IsDatabaseUnavailable(exception))
        {
            return (503, "service_unavailable", "The service is temporarily unavailable. Try again shortly.", null);
        }

        // Constraints are the last line of defence against races the services cannot see.
        for (var inner = exception; inner is not null; inner = inner.InnerException)
        {
            if (inner is not PostgresException postgres) continue;
            return postgres.SqlState switch
            {
                PostgresErrorCodes.CharacterNotInRepertoire or PostgresErrorCodes.UntranslatableCharacter =>
                    (400, "invalid_characters", "The text contains a character that cannot be stored.", null),
                PostgresErrorCodes.UniqueViolation => (409, "duplicate", "A record with these values already exists.", null),
                PostgresErrorCodes.ForeignKeyViolation => (409, "reference_conflict", "A related record prevents this change.", null),
                PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected =>
                    (409, "concurrent_change", "Another change happened at the same time. Try again.", null),
                _ => (500, "internal_error", "Something went wrong.", null),
            };
        }

        return (500, "internal_error", "Something went wrong.", null);
    }

    /// <summary>The server could not be reached, is shutting down or has no free connections.</summary>
    private static bool IsDatabaseUnavailable(Exception exception)
    {
        for (var inner = exception; inner is not null; inner = inner.InnerException)
        {
            if (inner is PostgresException postgres)
            {
                return postgres.SqlState is PostgresErrorCodes.AdminShutdown or PostgresErrorCodes.CrashShutdown
                    or PostgresErrorCodes.CannotConnectNow or PostgresErrorCodes.TooManyConnections;
            }
            if (inner is NpgsqlException { IsTransient: true }) return true;
        }
        return false;
    }
}

public static class ProblemDetailsSetup
{
    public static IServiceCollection AddMedGraphProblemDetails(this IServiceCollection services)
    {
        services.AddExceptionHandler<AppExceptionHandler>();
        services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
        {
            var details = context.ProblemDetails;
            details.Extensions["traceId"] = Activity.Current?.Id ?? context.HttpContext.TraceIdentifier;
            if (!details.Extensions.ContainsKey("code"))
            {
                details.Extensions["code"] = details.Status switch
                {
                    400 => "bad_request",
                    401 => "unauthorized",
                    403 => "forbidden",
                    404 => "not_found",
                    405 => "method_not_allowed",
                    415 => "unsupported_media_type",
                    429 => "rate_limited",
                    _ => "error",
                };
            }
        });
        return services;
    }
}
