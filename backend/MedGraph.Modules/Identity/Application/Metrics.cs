using MedGraph.Modules.Administration.Contracts;
using MedGraph.Modules.Identity.Domain;
using Microsoft.EntityFrameworkCore;
using MedGraph.Shared;

namespace MedGraph.Modules.Identity.Application;

public class IdentityMetrics(IIdentityDbContext db) : IDashboardContributor
{
    public async Task<IReadOnlyList<Metric>> GetMetricsAsync(CancellationToken ct)
    {
        var metrics = new List<Metric>
        {
            new("users", "Total", await db.Users.CountAsync(ct)),
            new("users", "Inactive", await db.Users.CountAsync(u => !u.IsActive, ct)),
            new("users", "MedicalReviewers", await db.Users.CountAsync(u => u.IsActive && u.IsMedicalReviewer, ct)),
        };
        foreach (var role in Roles.All)
        {
            metrics.Add(new("roles", role, await db.UsersInRole(role).CountAsync(ct)));
        }
        return metrics;
    }
}
