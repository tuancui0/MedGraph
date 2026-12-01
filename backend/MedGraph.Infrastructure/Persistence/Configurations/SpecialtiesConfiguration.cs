using MedGraph.Modules.Specialties.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MedGraph.Infrastructure.Persistence.Configurations;

internal abstract class TaxonomyConfiguration<T> : IEntityTypeConfiguration<T> where T : TaxonomyNode
{
    protected const string Live = "deleted_at IS NULL";

    public void Configure(EntityTypeBuilder<T> b)
    {
        b.Property(x => x.Name).HasMaxLength(150);
        b.Property(x => x.NormalizedName).HasMaxLength(150);
        b.Property(x => x.Slug).HasMaxLength(120);
        b.Property(x => x.Description).HasMaxLength(2000);
        b.HasQueryFilter(x => x.DeletedAt == null);
        ConfigureLevel(b);
    }

    protected abstract void ConfigureLevel(EntityTypeBuilder<T> b);
}

internal class SpecialtyConfiguration : TaxonomyConfiguration<Specialty>
{
    protected override void ConfigureLevel(EntityTypeBuilder<Specialty> b)
    {
        b.ToTable("specialties");
        b.Property(x => x.ColorToken).HasMaxLength(40);
        b.Property(x => x.Icon).HasMaxLength(40);
        b.HasIndex(x => x.Slug).IsUnique().HasFilter(Live);
        b.HasIndex(x => x.NormalizedName).IsUnique().HasFilter(Live);
    }
}

internal class SubjectConfiguration : TaxonomyConfiguration<Subject>
{
    protected override void ConfigureLevel(EntityTypeBuilder<Subject> b)
    {
        b.ToTable("subjects");
        b.HasOne<Specialty>().WithMany().HasForeignKey(x => x.SpecialtyId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.SpecialtyId, x.Slug }).IsUnique().HasFilter(Live);
        b.HasIndex(x => new { x.SpecialtyId, x.NormalizedName }).IsUnique().HasFilter(Live);
        b.HasIndex(x => new { x.SpecialtyId, x.SortOrder });
    }
}

internal class ChapterConfiguration : TaxonomyConfiguration<Chapter>
{
    protected override void ConfigureLevel(EntityTypeBuilder<Chapter> b)
    {
        b.ToTable("chapters");
        b.HasOne<Subject>().WithMany().HasForeignKey(x => x.SubjectId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.SubjectId, x.Slug }).IsUnique().HasFilter(Live);
        b.HasIndex(x => new { x.SubjectId, x.NormalizedName }).IsUnique().HasFilter(Live);
        b.HasIndex(x => new { x.SubjectId, x.SortOrder });
    }
}

internal class TopicConfiguration : TaxonomyConfiguration<Topic>
{
    protected override void ConfigureLevel(EntityTypeBuilder<Topic> b)
    {
        b.ToTable("topics");
        b.HasOne<Chapter>().WithMany().HasForeignKey(x => x.ChapterId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.ChapterId, x.Slug }).IsUnique().HasFilter(Live);
        b.HasIndex(x => new { x.ChapterId, x.NormalizedName }).IsUnique().HasFilter(Live);
        b.HasIndex(x => new { x.ChapterId, x.SortOrder });
    }
}
