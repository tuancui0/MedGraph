using MedGraph.Modules.Administration.Contracts;
using MedGraph.Modules.Knowledge.Domain;
using Microsoft.EntityFrameworkCore;

namespace MedGraph.Modules.Knowledge.Application;

public class KnowledgeMetrics(IKnowledgeDbContext db, TimeProvider clock) : IDashboardContributor
{
    public async Task<IReadOnlyList<Metric>> GetMetricsAsync(CancellationToken ct)
    {
        var live = db.KnowledgeItems.Where(i => i.ArchivedAt == null).Select(i => i.Id);
        var byStatus = await db.KnowledgeVersions.Where(v => live.Contains(v.KnowledgeItemId))
            .GroupBy(v => v.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        var now = clock.GetUtcNow();
        var overdue = await db.KnowledgeVersions.CountAsync(v => live.Contains(v.KnowledgeItemId)
            && v.Status == VersionStatus.Published && v.ReviewDueAt < now, ct);
        return [.. byStatus.Select(s => new Metric("lessons", s.Key.ToString(), s.Count)),
            new Metric("lessons", "ReviewOverdue", overdue)];
    }
}
