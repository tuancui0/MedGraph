namespace MedGraph.Modules.References.Contracts;

/// <summary>Implemented by modules, other than knowledge versions, whose records cite sources.</summary>
public interface IReferenceUsage
{
    Task<bool> IsCitedAsync(Guid referenceId, CancellationToken ct);
    Task<bool> IsVisibleToLearnersAsync(Guid referenceId, CancellationToken ct);
}

/// <summary>Implemented by the module that owns the citing content.</summary>
public interface IVersionVisibility
{
    Task<bool> AnyVisibleToLearnersAsync(IReadOnlyCollection<Guid> versionIds, CancellationToken ct);
    Task<Guid?> PublishedVersionOfAsync(Guid knowledgeItemId, CancellationToken ct);
}
