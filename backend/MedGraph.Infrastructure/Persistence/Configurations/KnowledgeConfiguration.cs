using MedGraph.Modules.Identity.Domain;
using MedGraph.Modules.Knowledge.Domain;
using MedGraph.Modules.References.Domain;
using MedGraph.Modules.Specialties.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NpgsqlTypes;

namespace MedGraph.Infrastructure.Persistence.Configurations;

internal class KnowledgeTypeConfiguration : IEntityTypeConfiguration<KnowledgeType>
{
    public void Configure(EntityTypeBuilder<KnowledgeType> b)
    {
        b.ToTable("knowledge_types");
        b.Property(x => x.Code).HasMaxLength(40);
        b.Property(x => x.NormalizedCode).HasMaxLength(40);
        b.Property(x => x.Name).HasMaxLength(80);
        b.Property(x => x.Description).HasMaxLength(500);
        b.Property(x => x.ColorToken).HasMaxLength(40);
        b.Property(x => x.Icon).HasMaxLength(40);
        b.HasIndex(x => x.NormalizedCode).IsUnique();
    }
}

internal class ContentSettingsConfiguration : IEntityTypeConfiguration<ContentSettings>
{
    public void Configure(EntityTypeBuilder<ContentSettings> b) =>
        b.ToTable("content_settings", t => t.HasCheckConstraint("ck_content_settings_singleton",
            $"id = '{ContentSettings.SingletonId}'"));
}

internal class KnowledgeItemConfiguration : IEntityTypeConfiguration<KnowledgeItem>
{
    public void Configure(EntityTypeBuilder<KnowledgeItem> b)
    {
        b.ToTable("knowledge_items");
        b.Property(x => x.Slug).HasMaxLength(120);
        b.Property(x => x.CanonicalName).HasMaxLength(200);
        b.Property(x => x.NormalizedName).HasMaxLength(200);
        b.HasIndex(x => x.Slug).IsUnique();
        b.HasIndex(x => new { x.KnowledgeTypeId, x.NormalizedName }).IsUnique().HasFilter("archived_at IS NULL");
        b.HasIndex(x => x.NormalizedName, "ix_knowledge_items_normalized_name_trgm")
            .HasDatabaseName("ix_knowledge_items_normalized_name_trgm").HasMethod("gin").HasOperators("gin_trgm_ops");
        b.HasOne<KnowledgeType>().WithMany().HasForeignKey(x => x.KnowledgeTypeId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<KnowledgeVersion>().WithMany().HasForeignKey(x => x.CurrentPublishedVersionId)
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedBy).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_knowledge_items_users_created_by");
        b.HasMany(x => x.Aliases).WithOne().HasForeignKey(x => x.KnowledgeItemId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(x => x.Specialties).WithOne().HasForeignKey(x => x.KnowledgeItemId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal class KnowledgeAliasConfiguration : IEntityTypeConfiguration<KnowledgeAlias>
{
    public void Configure(EntityTypeBuilder<KnowledgeAlias> b)
    {
        b.ToTable("knowledge_aliases");
        b.Property(x => x.Alias).HasMaxLength(200);
        b.Property(x => x.NormalizedAlias).HasMaxLength(200);
        b.HasIndex(x => new { x.KnowledgeItemId, x.NormalizedAlias }).IsUnique();
        b.HasIndex(x => x.NormalizedAlias).HasMethod("gin").HasOperators("gin_trgm_ops");
    }
}

internal class KnowledgeSpecialtyConfiguration : IEntityTypeConfiguration<KnowledgeSpecialty>
{
    public void Configure(EntityTypeBuilder<KnowledgeSpecialty> b)
    {
        b.ToTable("knowledge_specialties");
        b.HasIndex(x => new { x.KnowledgeItemId, x.SpecialtyId }).IsUnique();
        b.HasIndex(x => x.KnowledgeItemId, "ix_knowledge_specialties_primary").IsUnique().HasFilter("is_primary")
            .HasDatabaseName("ix_knowledge_specialties_primary");
        b.HasIndex(x => x.SpecialtyId);
        b.HasOne<Specialty>().WithMany().HasForeignKey(x => x.SpecialtyId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal class KnowledgeVersionConfiguration : IEntityTypeConfiguration<KnowledgeVersion>
{
    public void Configure(EntityTypeBuilder<KnowledgeVersion> b)
    {
        b.ToTable("knowledge_versions", t =>
        {
            t.HasCheckConstraint("ck_knowledge_versions_status", Sql.OneOf<VersionStatus>("status"));
            t.HasCheckConstraint("ck_knowledge_versions_origin", Sql.OneOf<ContentOrigin>("origin"));
            t.HasCheckConstraint("ck_knowledge_versions_independent_approval",
                "approved_by IS NULL OR NOT (approved_by = ANY (contributor_ids))");
            t.HasCheckConstraint("ck_knowledge_versions_published_is_approved",
                "status <> 'Published' OR (approved_by IS NOT NULL AND published_at IS NOT NULL)");
        });
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Origin).HasConversion<string>().HasMaxLength(10);
        b.Property(x => x.Title).HasMaxLength(200);
        b.Property(x => x.Summary).HasMaxLength(2000);
        b.Property(x => x.Content).HasColumnType("jsonb");
        b.Property(x => x.ChangeNote).HasMaxLength(500);

        // The text is already lower-cased and unaccented by the application, so the 'simple' configuration is enough.
        b.Property<NpgsqlTsVector>("SearchVector").HasComputedColumnSql(
            "setweight(to_tsvector('simple', search_title), 'A') || "
            + "setweight(to_tsvector('simple', search_summary), 'B') || "
            + "setweight(to_tsvector('simple', search_body), 'C')", stored: true);
        b.HasIndex("SearchVector").HasMethod("gin");

        b.HasIndex(x => new { x.KnowledgeItemId, x.VersionNumber }).IsUnique();
        b.HasIndex(x => x.KnowledgeItemId, "ix_knowledge_versions_one_open").IsUnique()
            .HasFilter("status IN ('Draft', 'Submitted', 'UnderReview', 'Approved')")
            .HasDatabaseName("ix_knowledge_versions_one_open");
        b.HasIndex(x => x.KnowledgeItemId, "ix_knowledge_versions_one_published").IsUnique()
            .HasFilter("status = 'Published'").HasDatabaseName("ix_knowledge_versions_one_published");
        b.HasIndex(x => new { x.Status, x.SubmittedAt });

        b.HasOne<KnowledgeItem>().WithMany().HasForeignKey(x => x.KnowledgeItemId).OnDelete(DeleteBehavior.Restrict);
        foreach (var (property, name) in new[] { ("CreatedBy", "created_by"), ("ApprovedBy", "approved_by"), ("PublishedBy", "published_by") })
        {
            b.HasOne<User>().WithMany().HasForeignKey(property).OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName($"fk_knowledge_versions_users_{name}");
        }

        // References owns the citation rows; the foreign key is declared here, where the version is known.
        b.HasMany<KnowledgeReference>().WithOne().HasForeignKey(x => x.KnowledgeVersionId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal class ContentReviewConfiguration : IEntityTypeConfiguration<ContentReview>
{
    public void Configure(EntityTypeBuilder<ContentReview> b)
    {
        b.ToTable("content_reviews", t =>
        {
            t.HasCheckConstraint("ck_content_reviews_decision", Sql.OneOf<ReviewDecision>("decision"));
            t.HasCheckConstraint("ck_content_reviews_one_target",
                "num_nonnulls(knowledge_version_id, knowledge_relation_id, quiz_id) = 1");
        });
        b.HasIndex(x => x.KnowledgeRelationId);
        b.HasIndex(x => x.QuizId);
        b.HasOne<MedGraph.Modules.KnowledgeGraph.Domain.KnowledgeRelation>().WithMany()
            .HasForeignKey(x => x.KnowledgeRelationId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.Decision).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Comment).HasMaxLength(2000);
        b.HasIndex(x => x.KnowledgeVersionId);
        b.HasOne<KnowledgeVersion>().WithMany().HasForeignKey(x => x.KnowledgeVersionId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.ReviewerId).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_content_reviews_users_reviewer_id");
    }
}

internal class TopicKnowledgeItemConfiguration : IEntityTypeConfiguration<TopicKnowledgeItem>
{
    public void Configure(EntityTypeBuilder<TopicKnowledgeItem> b)
    {
        b.ToTable("topic_knowledge_items");
        b.HasIndex(x => new { x.TopicId, x.KnowledgeItemId }).IsUnique();
        b.HasIndex(x => x.KnowledgeItemId);
        b.HasOne<Topic>().WithMany().HasForeignKey(x => x.TopicId).OnDelete(DeleteBehavior.Cascade).IsRequired();
        b.HasOne<KnowledgeItem>().WithMany().HasForeignKey(x => x.KnowledgeItemId).OnDelete(DeleteBehavior.Restrict);
    }
}
