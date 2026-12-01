namespace MedGraph.Shared;

public enum ErrorKind
{
    Validation = 400,
    Unauthorized = 401,
    Forbidden = 403,
    NotFound = 404,
    Conflict = 409,
    PreconditionFailed = 412,
    Rule = 422,
    PreconditionRequired = 428,
}

/// <summary>An expected failure that the API turns into a problem-details response.</summary>
public class AppException(
    ErrorKind kind,
    string code,
    string message,
    IReadOnlyDictionary<string, string[]>? errors = null) : Exception(message)
{
    public ErrorKind Kind { get; } = kind;
    public string Code { get; } = code;
    public IReadOnlyDictionary<string, string[]>? Errors { get; } = errors;

    public static AppException NotFound(string what) => new(ErrorKind.NotFound, "not_found", $"{what} was not found.");
    public static AppException Conflict(string code, string message) => new(ErrorKind.Conflict, code, message);
    public static AppException Rule(string code, string message) => new(ErrorKind.Rule, code, message);
    public static AppException Forbidden(string message = "You are not allowed to do this.") =>
        new(ErrorKind.Forbidden, "forbidden", message);

    public static AppException Invalid(string field, string message) =>
        new(ErrorKind.Validation, "validation_failed", "One or more fields are invalid.",
            new Dictionary<string, string[]> { [field] = [message] });
}

public static class Concurrency
{
    /// <summary>Rejects a write made against a stale copy of the resource.</summary>
    public static void Ensure(IVersioned entity, uint expected)
    {
        if (entity.Version != expected)
        {
            throw new AppException(ErrorKind.PreconditionFailed, "stale_version",
                "The resource was changed by someone else. Reload it and try again.");
        }
    }
}
