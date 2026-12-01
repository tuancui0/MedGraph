namespace MedGraph.Modules.Knowledge.Contracts;

public record NodeInfo(Guid Id, string Slug, string Label, string TypeCode, string Summary, bool IsPublished,
    IReadOnlyList<Guid> SpecialtyIds);

public record NodeFilter(IReadOnlyCollection<string>? TypeCodes = null, Guid? SpecialtyId = null);

/// <summary>Read-only access to concepts as graph nodes.</summary>
public interface IGraphNodes
{
    /// <summary>
    /// Ids of non-archived concepts matching the filter, composable into a larger query. Unless
    /// <paramref name="includeUnpublished"/> is set, only concepts with published content are returned.
    /// </summary>
    IQueryable<Guid> VisibleIds(bool includeUnpublished, NodeFilter? filter = null);

    Task<IReadOnlyDictionary<Guid, NodeInfo>> GetAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct);

    /// <summary>Concepts matching the term, best name matches first.</summary>
    Task<IReadOnlyList<Guid>> SearchAsync(string term, bool includeUnpublished, NodeFilter filter, int limit,
        CancellationToken ct);
}

/// <summary>Concepts waiting for medical review that an administrator currently lets signed-in users read.</summary>
public interface IUnreviewedContent
{
    /// <summary>Throws "not found" while unreviewed material is switched off.</summary>
    Task EnsureEnabledAsync(CancellationToken ct);

    /// <summary>Ids of never-published concepts that are submitted or under review, composable into a query.</summary>
    IQueryable<Guid> WaitingIds();
}

public enum ReviewTargetKind { Relation, Quiz }

public enum ReviewStep { Claimed, ChangesRequested, Rejected, Approved, Published, Reopened, Retired }

/// <summary>Writes the permanent review record for content owned by other modules.</summary>
public interface IReviewLog
{
    void Record(ReviewTargetKind kind, Guid targetId, Guid reviewerId, ReviewStep step, string? comment = null);

    Task<IReadOnlyList<ReviewEntry>> ListAsync(ReviewTargetKind kind, Guid targetId, CancellationToken ct);
}

public record ReviewEntry(string Decision, string? Comment, Guid ReviewerId, DateTimeOffset At);
