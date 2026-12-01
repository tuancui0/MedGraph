using MedGraph.Modules.Administration.Application;
using MedGraph.Modules.Identity.Contracts;
using MedGraph.Shared;
using Microsoft.EntityFrameworkCore;

namespace MedGraph.Modules.Administration.Contracts
{
    public record Metric(string Group, string Key, int Value);

    /// <summary>Each module reports real counts about its own data.</summary>
    public interface IDashboardContributor
    {
        Task<IReadOnlyList<Metric>> GetMetricsAsync(CancellationToken ct);
    }
}

namespace MedGraph.Modules.Administration.Application
{
    using MedGraph.Modules.Administration.Contracts;

    public record AdminDashboard(IReadOnlyList<Metric> Metrics);

    public record AuditEntry(Guid Id, Guid? ActorId, string? ActorName, string Action, string EntityType, Guid? EntityId,
        string Summary, string? IpAddress, string TraceId, DateTimeOffset OccurredAt);

    public class AuditQuery : PageQuery
    {
        public Guid? ActorId { get; set; }
        public string? EntityType { get; set; }
        public Guid? EntityId { get; set; }
        public string? Action { get; set; }
        public DateTimeOffset? From { get; set; }
        public DateTimeOffset? To { get; set; }
    }

    public class AdministrationService(
        IAdministrationDbContext db,
        IEnumerable<IDashboardContributor> contributors,
        IUserDirectory users)
    {
        public async Task<AdminDashboard> DashboardAsync(CancellationToken ct)
        {
            var metrics = new List<Metric>();
            // Sequential: the contributors share one database context.
            foreach (var contributor in contributors) metrics.AddRange(await contributor.GetMetricsAsync(ct));
            return new AdminDashboard(metrics);
        }

        public async Task<PagedResult<AuditEntry>> AuditAsync(AuditQuery query, CancellationToken ct)
        {
            IQueryable<Domain.AuditLog> source = db.AuditLogs.AsNoTracking();
            if (query.ActorId is { } actor) source = source.Where(a => a.ActorId == actor);
            if (!string.IsNullOrWhiteSpace(query.EntityType)) source = source.Where(a => a.EntityType == query.EntityType);
            if (query.EntityId is { } entity) source = source.Where(a => a.EntityId == entity);
            if (!string.IsNullOrWhiteSpace(query.Action)) source = source.Where(a => a.Action.Contains(query.Action));
            if (query.From is { } from)
            {
                var utc = from.ToUniversalTime();
                source = source.Where(a => a.OccurredAt >= utc);
            }
            if (query.To is { } to)
            {
                var utc = to.ToUniversalTime();
                source = source.Where(a => a.OccurredAt <= utc);
            }
            var total = await source.CountAsync(ct);
            var rows = await source.OrderByDescending(a => a.OccurredAt).ThenByDescending(a => a.Id)
                .Skip(query.Skip).Take(query.PageSize).ToListAsync(ct);
            var names = await users.GetDisplayNamesAsync(rows.Where(r => r.ActorId != null).Select(r => r.ActorId!.Value), ct);
            return new PagedResult<AuditEntry>(rows.Select(a => new AuditEntry(a.Id, a.ActorId,
                a.ActorId is { } id ? names.GetValueOrDefault(id) : null, a.Action, a.EntityType, a.EntityId, a.Summary,
                a.IpAddress, a.TraceId, a.OccurredAt)).ToList(), query.Page, query.PageSize, total);
        }
    }
}
