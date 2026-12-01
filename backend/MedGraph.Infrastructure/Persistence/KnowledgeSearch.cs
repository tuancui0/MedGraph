using MedGraph.Modules.Knowledge.Application;
using MedGraph.Modules.Knowledge.Domain;
using Microsoft.EntityFrameworkCore;
using NpgsqlTypes;

namespace MedGraph.Infrastructure.Persistence;

/// <summary>PostgreSQL full-text and trigram search over concepts.</summary>
public class KnowledgeSearch(MedGraphDbContext db) : IKnowledgeSearch
{
    private const double SimilarityThreshold = 0.3;

    public IQueryable<Guid> PublishedMatches(string normalizedTerm)
    {
        var byText = db.KnowledgeVersions
            .Where(v => v.Status == VersionStatus.Published
                && EF.Property<NpgsqlTsVector>(v, "SearchVector")
                    .Matches(EF.Functions.WebSearchToTsQuery("simple", normalizedTerm)))
            .Select(v => v.KnowledgeItemId);
        // Substring matches support partial words while the user is still typing.
        var byName = db.KnowledgeItems.Where(i => i.NormalizedName.Contains(normalizedTerm)).Select(i => i.Id);
        var byAlias = db.KnowledgeAliases.Where(a => a.NormalizedAlias.Contains(normalizedTerm))
            .Select(a => a.KnowledgeItemId);
        return byText.Union(byName).Union(byAlias);
    }

    public async Task<IReadOnlyList<SimilarItem>> SimilarAsync(string normalizedName, Guid? typeId, int limit,
        CancellationToken ct)
    {
        var items = db.KnowledgeItems.Where(i => i.ArchivedAt == null);
        if (typeId is { } type) items = items.Where(i => i.KnowledgeTypeId == type);

        var byName = await items
            .Select(i => new { i.Id, Score = EF.Functions.TrigramsSimilarity(i.NormalizedName, normalizedName) })
            .Where(x => x.Score >= SimilarityThreshold)
            .OrderByDescending(x => x.Score).Take(limit).ToListAsync(ct);
        var byAlias = await (
            from alias in db.KnowledgeAliases
            join item in items on alias.KnowledgeItemId equals item.Id
            let score = EF.Functions.TrigramsSimilarity(alias.NormalizedAlias, normalizedName)
            where score >= SimilarityThreshold
            orderby score descending
            select new { item.Id, Score = score }).Take(limit).ToListAsync(ct);

        return byName.Concat(byAlias).GroupBy(x => x.Id)
            .Select(g => new SimilarItem(g.Key, Math.Round(g.Max(x => x.Score), 3)))
            .OrderByDescending(x => x.Similarity).Take(limit).ToList();
    }
}
