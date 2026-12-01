namespace MedGraph.Shared;

public static class ReviewRules
{
    /// <summary>Nobody may judge content they wrote or edited.</summary>
    public static void EnsureIndependent(IEnumerable<Guid> contributors, Guid reviewer)
    {
        if (contributors.Contains(reviewer))
        {
            throw AppException.Rule("self_approval_forbidden", "You cannot review content you wrote or edited.");
        }
    }

    public static void RequireStatus<TStatus>(TStatus actual, TStatus expected, string subject, string action)
        where TStatus : struct, Enum
    {
        if (!actual.Equals(expected))
        {
            throw AppException.Conflict("invalid_state_transition", $"A {subject} in status {actual} cannot be {action}.");
        }
    }

    public static string RequireComment(string? comment) =>
        string.IsNullOrWhiteSpace(comment)
            ? throw AppException.Invalid("comment", "Explain your decision to the author.")
            : comment.Trim();
}
