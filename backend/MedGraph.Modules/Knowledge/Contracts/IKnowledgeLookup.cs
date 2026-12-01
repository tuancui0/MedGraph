namespace MedGraph.Modules.Knowledge.Contracts;

/// <summary>Title and summary are set only when the concept has published content.</summary>
public record KnowledgeRef(Guid Id, string Slug, string Name, bool IsPublished, string? Title, string? Summary);

/// <summary>What learners can currently read.</summary>
public interface IPublishedCatalogue
{
    IQueryable<Guid> PublishedIds();

    /// <summary>Concept id to published version id, for every published, non-archived concept.</summary>
    Task<IReadOnlyDictionary<Guid, Guid>> PublishedVersionsAsync(CancellationToken ct);

    Task<Guid?> PublishedVersionAsync(Guid knowledgeItemId, CancellationToken ct);

    Task<IReadOnlyList<Guid>> VersionIdsAsync(Guid knowledgeItemId, CancellationToken ct);
}

public interface IKnowledgeLookup
{
    /// <summary>Returns the concepts among the ids that exist and are not archived.</summary>
    Task<IReadOnlyDictionary<Guid, KnowledgeRef>> FindAsync(IEnumerable<Guid> ids, CancellationToken ct);
}
