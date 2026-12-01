using MedGraph.Modules.Identity.Domain;
using MedGraph.Modules.Knowledge.Domain;
using MedGraph.Modules.KnowledgeGraph.Domain;
using MedGraph.Modules.References.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MedGraph.Infrastructure.Persistence.Configurations;

internal class RelationTypeConfiguration : IEntityTypeConfiguration<RelationType>
{
    public void Configure(EntityTypeBuilder<RelationType> b)
    {
        b.ToTable("relation_types");
        b.Property(x => x.Code).HasMaxLength(40);
        b.Property(x => x.Label).HasMaxLength(80);
        b.Property(x => x.InverseLabel).HasMaxLength(80);
        b.Property(x => x.Description).HasMaxLength(500);
        b.Property(x => x.ColorToken).HasMaxLength(40);
        b.HasIndex(x => x.Code).IsUnique();
        b.HasOne<RelationType>().WithMany().HasForeignKey(x => x.CanonicalTypeId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal class KnowledgeRelationConfiguration : IEntityTypeConfiguration<KnowledgeRelation>
{
    public void Configure(EntityTypeBuilder<KnowledgeRelation> b)
    {
        b.ToTable("knowledge_relations", t =>
        {
            t.HasCheckConstraint("ck_knowledge_relations_no_self", "source_item_id <> target_item_id");
            t.HasCheckConstraint("ck_knowledge_relations_status", Sql.OneOf<RelationStatus>("status"));
            t.HasCheckConstraint("ck_knowledge_relations_certainty", Sql.OneOf<Certainty>("certainty"));
            t.HasCheckConstraint("ck_knowledge_relations_independent_approval",
                "approved_by IS NULL OR NOT (approved_by = ANY (contributor_ids))");
            t.HasCheckConstraint("ck_knowledge_relations_published_is_approved",
                "status <> 'Published' OR (approved_by IS NOT NULL AND published_at IS NOT NULL)");
        });
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Certainty).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Context).HasMaxLength(500);
        b.Property(x => x.ContextKey).HasMaxLength(500);
        b.Property(x => x.EvidenceNote).HasMaxLength(2000);

        var unique = new[] { "SourceItemId", "TargetItemId", "RelationTypeId", "ContextKey" };
        b.HasIndex(unique, "ix_knowledge_relations_one_open").IsUnique()
            .HasFilter("status IN ('Draft', 'Submitted', 'UnderReview', 'Approved')")
            .HasDatabaseName("ix_knowledge_relations_one_open");
        b.HasIndex(unique, "ix_knowledge_relations_one_published").IsUnique().HasFilter("status = 'Published'")
            .HasDatabaseName("ix_knowledge_relations_one_published");
        b.HasIndex(x => new { x.SourceItemId, x.Status });
        b.HasIndex(x => new { x.TargetItemId, x.Status });
        b.HasIndex(x => x.RelationTypeId);

        b.HasOne<KnowledgeItem>().WithMany().HasForeignKey(x => x.SourceItemId).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_knowledge_relations_source");
        b.HasOne<KnowledgeItem>().WithMany().HasForeignKey(x => x.TargetItemId).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_knowledge_relations_target");
        b.HasOne<RelationType>().WithMany().HasForeignKey(x => x.RelationTypeId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<KnowledgeRelation>().WithMany().HasForeignKey(x => x.ReplacesRelationId).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_knowledge_relations_replaces");
        b.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedBy).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_knowledge_relations_users_created_by");
        b.HasOne<User>().WithMany().HasForeignKey(x => x.ApprovedBy).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_knowledge_relations_users_approved_by");
    }
}

internal class RelationReferenceConfiguration : IEntityTypeConfiguration<RelationReference>
{
    public void Configure(EntityTypeBuilder<RelationReference> b)
    {
        b.ToTable("relation_references");
        b.Property(x => x.Locator).HasMaxLength(200);
        b.Property(x => x.Note).HasMaxLength(1000);
        b.HasIndex(x => new { x.KnowledgeRelationId, x.ReferenceSourceId, x.Locator }).IsUnique().AreNullsDistinct(false);
        b.HasIndex(x => x.ReferenceSourceId);
        b.HasOne<KnowledgeRelation>().WithMany().HasForeignKey(x => x.KnowledgeRelationId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<ReferenceSource>().WithMany().HasForeignKey(x => x.ReferenceSourceId).OnDelete(DeleteBehavior.Restrict);
    }
}
