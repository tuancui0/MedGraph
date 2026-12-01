namespace MedGraph.Modules.Specialties.Contracts;

public record SpecialtyRef(Guid Id, string Name, string Slug);

public interface ISpecialtyLookup
{
    /// <summary>Returns the live specialties among the ids.</summary>
    Task<IReadOnlyDictionary<Guid, SpecialtyRef>> FindAsync(IEnumerable<Guid> ids, CancellationToken ct);
}
