using MedGraph.Modules.References.Contracts;
using MedGraph.Modules.References.Domain;
using MedGraph.Shared;
using Microsoft.EntityFrameworkCore;

namespace MedGraph.Modules.References.Application;

public class CitationService(IReferencesDbContext db, IVersionVisibility versions) : ICitationService
{
    public async Task<IReadOnlyDictionary<Guid, Citation>> GetSourcesAsync(IReadOnlyCollection<Guid> referenceIds,
        CancellationToken ct)
    {
        var sources = await db.ReferenceSources.AsNoTracking().Where(s => referenceIds.Contains(s.Id)).ToListAsync(ct);
        return sources.ToDictionary(s => s.Id, s => ToCitation(s, null, null));
    }

    public async Task<IReadOnlyList<Citation>> GetForPublishedItemAsync(Guid knowledgeItemId, CancellationToken ct) =>
        await versions.PublishedVersionOfAsync(knowledgeItemId, ct) is { } version ? await GetForVersionAsync(version, ct) : [];

    public async Task SetForVersionAsync(Guid knowledgeVersionId, IReadOnlyList<CitationInput> citations, CancellationToken ct)
    {
        var ids = citations.Select(c => c.ReferenceId).Distinct().ToList();
        var known = await db.ReferenceSources.CountAsync(r => ids.Contains(r.Id), ct);
        if (known != ids.Count) throw AppException.Invalid("references", "A cited source was not found.");

        if (citations.Select(c => (c.ReferenceId, Locator: c.Locator?.Trim() ?? "")).Distinct().Count() != citations.Count)
        {
            throw AppException.Invalid("references", "The same source and location is listed twice.");
        }

        var existing = await db.KnowledgeReferences.Where(x => x.KnowledgeVersionId == knowledgeVersionId).ToListAsync(ct);
        db.KnowledgeReferences.RemoveRange(existing);
        // Delete first so that re-listing the same citation does not collide with the unique index.
        await db.SaveChangesAsync(ct);

        db.KnowledgeReferences.AddRange(citations.Select((c, index) => new KnowledgeReference
        {
            KnowledgeVersionId = knowledgeVersionId,
            ReferenceSourceId = c.ReferenceId,
            Locator = string.IsNullOrWhiteSpace(c.Locator) ? null : c.Locator.Trim(),
            Note = string.IsNullOrWhiteSpace(c.Note) ? null : c.Note.Trim(),
            SortOrder = index,
        }));
    }

    public async Task CopyAsync(Guid fromVersionId, Guid toVersionId, CancellationToken ct)
    {
        var existing = await db.KnowledgeReferences.AsNoTracking()
            .Where(x => x.KnowledgeVersionId == fromVersionId).ToListAsync(ct);
        db.KnowledgeReferences.AddRange(existing.Select(x => new KnowledgeReference
        {
            KnowledgeVersionId = toVersionId,
            ReferenceSourceId = x.ReferenceSourceId,
            Locator = x.Locator,
            Note = x.Note,
            SortOrder = x.SortOrder,
        }));
    }

    public async Task<IReadOnlyList<Citation>> GetForVersionAsync(Guid knowledgeVersionId, CancellationToken ct)
    {
        var rows = await (from link in db.KnowledgeReferences.AsNoTracking()
                          join source in db.ReferenceSources.AsNoTracking() on link.ReferenceSourceId equals source.Id
                          where link.KnowledgeVersionId == knowledgeVersionId
                          orderby link.SortOrder
                          select new { link, source }).ToListAsync(ct);

        return rows.Select(x => ToCitation(x.source, x.link.Locator, x.link.Note)).ToList();
    }

    private static Citation ToCitation(ReferenceSource s, string? locator, string? note) => new(
        s.Id, s.Type.ToString(), s.Title, s.Authors, s.ContainerTitle, s.Publisher, s.PublicationYear, s.Edition,
        s.Doi, s.Isbn, s.Url, s.AccessedOn, s.LicenseName, s.LicenseUrl, s.VerifiedAt != null, locator, note);

    public Task<bool> HasCitationAsync(Guid knowledgeVersionId, CancellationToken ct) =>
        db.KnowledgeReferences.AnyAsync(x => x.KnowledgeVersionId == knowledgeVersionId
            && db.ReferenceSources.Any(r => r.Id == x.ReferenceSourceId), ct);
}
