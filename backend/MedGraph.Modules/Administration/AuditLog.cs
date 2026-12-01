using MedGraph.Modules.Administration.Domain;
using MedGraph.Shared;
using Microsoft.EntityFrameworkCore;

namespace MedGraph.Modules.Administration.Domain
{
    /// <summary>Append-only record of a privileged action.</summary>
    public class AuditLog : Entity
    {
        public Guid? ActorId { get; set; }
        public required string Action { get; set; }
        public required string EntityType { get; set; }
        public Guid? EntityId { get; set; }
        public string Summary { get; set; } = "{}";
        public string? IpAddress { get; set; }
        public required string TraceId { get; set; }
        public DateTimeOffset OccurredAt { get; set; }
    }
}

namespace MedGraph.Modules.Administration.Contracts
{
    public interface IAuditWriter
    {
        /// <summary>Adds an entry that is saved together with the change it describes.</summary>
        void Record(string action, string entityType, Guid? entityId, object? summary = null);
    }
}

namespace MedGraph.Modules.Administration.Application
{
    using System.Text.Json;
    using MedGraph.Modules.Administration.Contracts;

    public interface IAdministrationDbContext
    {
        DbSet<AuditLog> AuditLogs { get; }
    }

    public class AuditWriter(IAdministrationDbContext db, ICurrentUser user, TimeProvider clock) : IAuditWriter
    {
        public void Record(string action, string entityType, Guid? entityId, object? summary = null) =>
            db.AuditLogs.Add(new AuditLog
            {
                ActorId = user.UserId,
                Action = action,
                EntityType = entityType,
                EntityId = entityId,
                Summary = summary is null ? "{}" : JsonSerializer.Serialize(summary, JsonSerializerOptions.Web),
                IpAddress = user.IpAddress,
                TraceId = user.TraceId,
                OccurredAt = clock.GetUtcNow(),
            });
    }
}
