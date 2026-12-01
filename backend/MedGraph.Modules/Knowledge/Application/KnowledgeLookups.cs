using MedGraph.Modules.Knowledge.Contracts;
using MedGraph.Modules.Knowledge.Domain;
using MedGraph.Modules.References.Contracts;
using Microsoft.EntityFrameworkCore;

namespace MedGraph.Modules.Knowledge.Application;

public class KnowledgeLookup(IKnowledgeDbContext db) : IKnowledgeLookup
{
    public async Task<IReadOnlyDictionary<Guid, KnowledgeRef>> FindAsync(IEnumerable<Guid> ids, CancellationToken ct)
    {
        var wanted = ids.Distinct().ToList();
        var rows = await (
            from item in db.KnowledgeItems
            where wanted.Contains(item.Id) && item.ArchivedAt == null
            from version in db.KnowledgeVersions.Where(v => v.Id == item.CurrentPublishedVersionId).DefaultIfEmpty()
            select new
            {
                item.Id,
                item.Slug,
                item.CanonicalName,
                Title = version == null ? null : version.Title,
                Summary = version == null ? null : version.Summary,
            }).ToListAsync(ct);

        return rows.ToDictionary(r => r.Id,
            r => new KnowledgeRef(r.Id, r.Slug, r.CanonicalName, r.Title is not null, r.Title, r.Summary));
    }
}

public class PublishedCatalogue(IKnowledgeDbContext db) : IPublishedCatalogue
{
    private IQueryable<KnowledgeItem> Live =>
        db.KnowledgeItems.Where(i => i.ArchivedAt == null && i.CurrentPublishedVersionId != null);

    public IQueryable<Guid> PublishedIds() => Live.Select(i => i.Id);

    public async Task<IReadOnlyDictionary<Guid, Guid>> PublishedVersionsAsync(CancellationToken ct) =>
        await Live.ToDictionaryAsync(i => i.Id, i => i.CurrentPublishedVersionId!.Value, ct);

    public Task<Guid?> PublishedVersionAsync(Guid knowledgeItemId, CancellationToken ct) =>
        Live.Where(i => i.Id == knowledgeItemId).Select(i => i.CurrentPublishedVersionId).FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<Guid>> VersionIdsAsync(Guid knowledgeItemId, CancellationToken ct) =>
        await db.KnowledgeVersions.Where(v => v.KnowledgeItemId == knowledgeItemId).Select(v => v.Id).ToListAsync(ct);
}

/// <summary>Tells the References module whether learners can currently see any of the versions.</summary>
public class PublishedVersionCheck(IKnowledgeDbContext db) : IVersionVisibility
{
    public Task<bool> AnyVisibleToLearnersAsync(IReadOnlyCollection<Guid> versionIds, CancellationToken ct) =>
        db.KnowledgeVersions.AnyAsync(v => versionIds.Contains(v.Id) && v.Status == VersionStatus.Published, ct);

    public Task<Guid?> PublishedVersionOfAsync(Guid knowledgeItemId, CancellationToken ct) =>
        db.KnowledgeItems.Where(i => i.Id == knowledgeItemId && i.ArchivedAt == null)
            .Select(i => i.CurrentPublishedVersionId).FirstOrDefaultAsync(ct);
}
