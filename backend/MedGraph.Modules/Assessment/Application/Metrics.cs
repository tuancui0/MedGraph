using MedGraph.Modules.Administration.Contracts;
using MedGraph.Modules.Assessment.Domain;
using Microsoft.EntityFrameworkCore;

namespace MedGraph.Modules.Assessment.Application;

public class AssessmentMetrics(IAssessmentDbContext db) : IDashboardContributor
{
    public async Task<IReadOnlyList<Metric>> GetMetricsAsync(CancellationToken ct)
    {
        var byStatus = await db.Quizzes.GroupBy(q => q.Status)
            .Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        return byStatus.Select(s => new Metric("quizzes", s.Key.ToString(), s.Count)).ToList();
    }
}
