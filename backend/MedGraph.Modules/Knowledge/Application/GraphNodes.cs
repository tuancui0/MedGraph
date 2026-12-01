using MedGraph.Modules.Knowledge.Contracts;
using MedGraph.Modules.Knowledge.Domain;
using MedGraph.Shared;
using Microsoft.EntityFrameworkCore;

namespace MedGraph.Modules.Knowledge.Application;

public class GraphNodes(IKnowledgeDbContext db, IKnowledgeSearch search) : IGraphNodes
{
    public IQueryable<Guid> VisibleIds(bool includeUnpublished, NodeFilter? filter = null)
    {
        var items = db.KnowledgeItems.Where(i => i.ArchivedAt == null);
        if (!includeUnpublished) items = items.Where(i => i.CurrentPublishedVersionId != null);
        // An empty query value binds as a blank entry and means "no filter".
        if (filter?.TypeCodes?.Where(c => !string.IsNullOrWhiteSpace(c)).ToList() is { Count: > 0 } codes)
        {
            var wanted = codes.Select(c => c.ToLowerInvariant()).ToList();
            items = items.Where(i => db.KnowledgeTypes.Any(t => t.Id == i.KnowledgeTypeId && wanted.Contains(t.NormalizedCode)));
        }
        if (filter?.SpecialtyId is { } specialty)
        {
            items = items.Where(i => db.KnowledgeSpecialties.Any(s => s.KnowledgeItemId == i.Id && s.SpecialtyId == specialty));
        }
        return items.Select(i => i.Id);
    }

    public async Task<IReadOnlyDictionary<Guid, NodeInfo>> GetAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        var rows = await (
            from item in db.KnowledgeItems
            join type in db.KnowledgeTypes on item.KnowledgeTypeId equals type.Id
            where ids.Contains(item.Id) && item.ArchivedAt == null
            from version in db.KnowledgeVersions.Where(v => v.Id == item.CurrentPublishedVersionId).DefaultIfEmpty()
            select new
            {
                item.Id, item.Slug, item.CanonicalName, type.Code,
                Summary = version == null ? null : version.Summary,
            }).ToListAsync(ct);

        var specialties = (await db.KnowledgeSpecialties.Where(s => ids.Contains(s.KnowledgeItemId))
                .Select(s => new { s.KnowledgeItemId, s.SpecialtyId }).ToListAsync(ct))
            .ToLookup(s => s.KnowledgeItemId, s => s.SpecialtyId);

        return rows.ToDictionary(r => r.Id, r => new NodeInfo(r.Id, r.Slug, r.CanonicalName, r.Code,
            r.Summary ?? "", r.Summary is not null, specialties[r.Id].ToList()));
    }

    public async Task<IReadOnlyList<Guid>> SearchAsync(string term, bool includeUnpublished, NodeFilter filter, int limit,
        CancellationToken ct)
    {
        var normalized = TextNormalizer.Normalize(term);
        var visible = VisibleIds(includeUnpublished, filter);
        var byContent = search.PublishedMatches(normalized);
        return await db.KnowledgeItems
            .Where(i => visible.Contains(i.Id)
                && (i.NormalizedName.Contains(normalized) || byContent.Contains(i.Id)))
            .OrderByDescending(i => i.NormalizedName == normalized)
            .ThenByDescending(i => i.NormalizedName.StartsWith(normalized))
            .ThenByDescending(i => i.NormalizedName.Contains(normalized))
            .ThenBy(i => i.NormalizedName)
            .Take(limit).Select(i => i.Id).ToListAsync(ct);
    }
}

public class ReviewLog(IKnowledgeDbContext db) : IReviewLog
{
    public void Record(ReviewTargetKind kind, Guid targetId, Guid reviewerId, ReviewStep step, string? comment = null) =>
        db.ContentReviews.Add(new ContentReview
        {
            KnowledgeRelationId = kind == ReviewTargetKind.Relation ? targetId : null,
            QuizId = kind == ReviewTargetKind.Quiz ? targetId : null,
            ReviewerId = reviewerId,
            Decision = Enum.Parse<ReviewDecision>(step.ToString()),
            Comment = string.IsNullOrWhiteSpace(comment) ? null : comment.Trim(),
        });

    public async Task<IReadOnlyList<ReviewEntry>> ListAsync(ReviewTargetKind kind, Guid targetId, CancellationToken ct)
    {
        var reviews = await db.ContentReviews.AsNoTracking()
            .Where(r => kind == ReviewTargetKind.Relation ? r.KnowledgeRelationId == targetId : r.QuizId == targetId)
            .OrderBy(r => r.CreatedAt).ThenBy(r => r.Id).ToListAsync(ct);
        return reviews.Select(r => new ReviewEntry(r.Decision.ToString(), r.Comment, r.ReviewerId, r.CreatedAt)).ToList();
    }
}
