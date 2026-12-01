namespace MedGraph.Modules.References.Contracts;

public record CitationInput(Guid ReferenceId, string? Locator, string? Note);

public record Citation(Guid ReferenceId, string Type, string Title, IReadOnlyList<string> Authors,
    string? ContainerTitle, string? Publisher, int? PublicationYear, string? Edition, string? Doi, string? Isbn,
    string? Url, DateOnly? AccessedOn, string? LicenseName, string? LicenseUrl, bool IsVerified,
    string? Locator, string? Note);

public interface ICitationService
{
    /// <summary>Replaces the citations of a version. Changes are saved by the caller.</summary>
    Task SetForVersionAsync(Guid knowledgeVersionId, IReadOnlyList<CitationInput> citations, CancellationToken ct);

    Task CopyAsync(Guid fromVersionId, Guid toVersionId, CancellationToken ct);

    Task<IReadOnlyList<Citation>> GetForVersionAsync(Guid knowledgeVersionId, CancellationToken ct);

    /// <summary>Live sources by id, without a location.</summary>
    Task<IReadOnlyDictionary<Guid, Citation>> GetSourcesAsync(IReadOnlyCollection<Guid> referenceIds, CancellationToken ct);

    /// <summary>Citations of a concept's published version; empty when it has none.</summary>
    Task<IReadOnlyList<Citation>> GetForPublishedItemAsync(Guid knowledgeItemId, CancellationToken ct);

    /// <summary>True when the version cites at least one source that has not been removed.</summary>
    Task<bool> HasCitationAsync(Guid knowledgeVersionId, CancellationToken ct);
}
