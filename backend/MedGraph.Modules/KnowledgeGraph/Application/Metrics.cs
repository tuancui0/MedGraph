using MedGraph.Modules.Administration.Contracts;
using MedGraph.Modules.KnowledgeGraph.Domain;
using Microsoft.EntityFrameworkCore;

namespace MedGraph.Modules.KnowledgeGraph.Application;

public class GraphMetrics(IKnowledgeGraphDbContext db) : IDashboardContributor
{
    public async Task<IReadOnlyList<Metric>> GetMetricsAsync(CancellationToken ct)
    {
        var byStatus = await db.KnowledgeRelations.GroupBy(r => r.Status)
            .Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        return byStatus.Select(s => new Metric("relationships", s.Key.ToString(), s.Count)).ToList();
    }
}
