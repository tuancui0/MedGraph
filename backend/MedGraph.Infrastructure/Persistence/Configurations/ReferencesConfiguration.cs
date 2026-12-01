using System.Text.Json;
using MedGraph.Modules.References.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MedGraph.Infrastructure.Persistence.Configurations;

internal class ReferenceSourceConfiguration : IEntityTypeConfiguration<ReferenceSource>
{
    public void Configure(EntityTypeBuilder<ReferenceSource> b)
    {
        b.ToTable("reference_sources", t =>
        {
            t.HasCheckConstraint("ck_reference_sources_type", Sql.OneOf<ReferenceType>("type"));
            t.HasCheckConstraint("ck_reference_sources_ai_use", Sql.OneOf<AiUsePermission>("ai_use"));
            t.HasCheckConstraint("ck_reference_sources_traceable",
                "doi IS NOT NULL OR isbn IS NOT NULL OR url IS NOT NULL OR publisher IS NOT NULL");
        });
        b.Property(x => x.Type).HasConversion<string>().HasMaxLength(30);
        b.Property(x => x.AiUse).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Title).HasMaxLength(500);
        b.Property(x => x.NormalizedTitle).HasMaxLength(500);
        b.Property(x => x.Authors)
            .HasColumnType("jsonb")
            .HasConversion(
                v => JsonSerializer.Serialize(v, JsonSerializerOptions.Web),
                v => JsonSerializer.Deserialize<List<string>>(v, JsonSerializerOptions.Web) ?? new List<string>(),
                new ValueComparer<List<string>>(
                    (a, c) => a!.SequenceEqual(c!),
                    v => v.Aggregate(0, (hash, item) => HashCode.Combine(hash, item)),
                    v => v.ToList()));
        b.Property(x => x.ContainerTitle).HasMaxLength(500);
        b.Property(x => x.Publisher).HasMaxLength(300);
        b.Property(x => x.Edition).HasMaxLength(100);
        b.Property(x => x.Volume).HasMaxLength(50);
        b.Property(x => x.Issue).HasMaxLength(50);
        b.Property(x => x.Pages).HasMaxLength(50);
        b.Property(x => x.Doi).HasMaxLength(200);
        b.Property(x => x.NormalizedDoi).HasMaxLength(200);
        b.Property(x => x.Isbn).HasMaxLength(30);
        b.Property(x => x.Url).HasMaxLength(2000);
        b.Property(x => x.LicenseName).HasMaxLength(200);
        b.Property(x => x.LicenseUrl).HasMaxLength(2000);
        b.Property(x => x.UsageNotes).HasMaxLength(2000);
        b.HasQueryFilter(x => x.DeletedAt == null);
        b.HasIndex(x => x.NormalizedDoi).IsUnique().HasFilter("normalized_doi IS NOT NULL AND deleted_at IS NULL");
        b.HasIndex(x => x.NormalizedTitle).HasMethod("gin").HasOperators("gin_trgm_ops");
        b.HasOne<MedGraph.Modules.Identity.Domain.User>().WithMany().HasForeignKey(x => x.CreatedBy)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_reference_sources_users_created_by");
        b.HasOne<MedGraph.Modules.Identity.Domain.User>().WithMany().HasForeignKey(x => x.VerifiedBy)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_reference_sources_users_verified_by");
    }
}

internal class KnowledgeReferenceConfiguration : IEntityTypeConfiguration<KnowledgeReference>
{
    public void Configure(EntityTypeBuilder<KnowledgeReference> b)
    {
        b.ToTable("knowledge_references");
        b.Property(x => x.Locator).HasMaxLength(200);
        b.Property(x => x.Note).HasMaxLength(1000);
        b.HasIndex(x => new { x.KnowledgeVersionId, x.ReferenceSourceId, x.Locator }).IsUnique().AreNullsDistinct(false);
        b.HasIndex(x => x.ReferenceSourceId);
        b.HasOne<ReferenceSource>().WithMany().HasForeignKey(x => x.ReferenceSourceId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal static class Sql
{
    /// <summary>A check constraint that limits a text column to the names of an enum.</summary>
    public static string OneOf<TEnum>(string column) where TEnum : struct, Enum =>
        $"{column} IN ({string.Join(", ", Enum.GetNames<TEnum>().Select(n => $"'{n}'"))})";
}
