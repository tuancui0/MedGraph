using FluentValidation;
using MedGraph.Modules.Specialties.Contracts;
using MedGraph.Modules.Specialties.Domain;
using MedGraph.Shared;
using Microsoft.EntityFrameworkCore;

namespace MedGraph.Modules.Specialties.Application;

public interface ISpecialtiesDbContext
{
    DbSet<Specialty> Specialties { get; }
    DbSet<Subject> Subjects { get; }
    DbSet<Chapter> Chapters { get; }
    DbSet<Topic> Topics { get; }
    DbSet<TopicKnowledgeItem> TopicKnowledgeItems { get; }
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}

public interface ITaxonomyRequest
{
    string Name { get; }
    string? Slug { get; }
    string? Description { get; }
}

public record SpecialtyRequest(string Name, string? Description, string? Slug, string? ColorToken, string? Icon) : ITaxonomyRequest;
public record SubjectRequest(Guid SpecialtyId, string Name, string? Description, string? Slug) : ITaxonomyRequest;
public record ChapterRequest(Guid SubjectId, string Name, string? Description, string? Slug) : ITaxonomyRequest;
public record TopicRequest(Guid ChapterId, string Name, string? Description, string? Slug) : ITaxonomyRequest;

/// <summary>The complete new order of the live children of one parent.</summary>
public record ReorderRequest(Guid? ParentId, IReadOnlyList<Guid> OrderedIds);

public record SpecialtyDto(Guid Id, string Name, string Slug, string? Description, string? ColorToken, string? Icon,
    int SortOrder, int SubjectCount);
public record SubjectDto(Guid Id, Guid SpecialtyId, string Name, string Slug, string? Description, int SortOrder, int ChapterCount);
public record ChapterDto(Guid Id, Guid SubjectId, string Name, string Slug, string? Description, int SortOrder, int TopicCount);
public record TopicDto(Guid Id, Guid ChapterId, string Name, string Slug, string? Description, int SortOrder);

public record SpecialtyDetail(SpecialtyDto Specialty, IReadOnlyList<SubjectDto> Subjects);
public record SubjectDetail(SubjectDto Subject, IReadOnlyList<ChapterDto> Chapters);
public record ChapterDetail(ChapterDto Chapter, IReadOnlyList<TopicDto> Topics);

/// <summary>A resource together with the version that goes into its ETag.</summary>
public record Versioned<T>(T Value, uint Version);

public class TaxonomyListQuery : PageQuery
{
    public Guid? ParentId { get; set; }
}

public abstract class TaxonomyRequestValidator<T> : AbstractValidator<T> where T : ITaxonomyRequest
{
    protected TaxonomyRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(150);
        RuleFor(x => x.Description).MaximumLength(2000);
        RuleFor(x => x.Slug).MaximumLength(120).Matches("^[a-z0-9]+(-[a-z0-9]+)*$")
            .WithMessage("Use lower-case letters, digits and single hyphens.")
            .When(x => !string.IsNullOrEmpty(x.Slug));
    }
}

public class SpecialtyRequestValidator : TaxonomyRequestValidator<SpecialtyRequest>
{
    public SpecialtyRequestValidator()
    {
        RuleFor(x => x.ColorToken).MaximumLength(40);
        RuleFor(x => x.Icon).MaximumLength(40);
    }
}

public class SubjectRequestValidator : TaxonomyRequestValidator<SubjectRequest>
{
    public SubjectRequestValidator() => RuleFor(x => x.SpecialtyId).NotEmpty();
}

public class ChapterRequestValidator : TaxonomyRequestValidator<ChapterRequest>
{
    public ChapterRequestValidator() => RuleFor(x => x.SubjectId).NotEmpty();
}

public class TopicRequestValidator : TaxonomyRequestValidator<TopicRequest>
{
    public TopicRequestValidator() => RuleFor(x => x.ChapterId).NotEmpty();
}

public class ReorderRequestValidator : AbstractValidator<ReorderRequest>
{
    public ReorderRequestValidator()
    {
        RuleFor(x => x.OrderedIds).NotEmpty().Must(ids => ids is null || ids.Count <= 500)
            .WithMessage("At most 500 items can be reordered at once.");
        RuleFor(x => x.OrderedIds).Must(ids => ids is null || ids.Distinct().Count() == ids.Count)
            .WithMessage("Ids must not repeat.");
    }
}

public class SpecialtyLookup(ISpecialtiesDbContext db) : ISpecialtyLookup
{
    public async Task<IReadOnlyDictionary<Guid, SpecialtyRef>> FindAsync(IEnumerable<Guid> ids, CancellationToken ct)
    {
        var wanted = ids.Distinct().ToList();
        return await db.Specialties.Where(s => wanted.Contains(s.Id))
            .Select(s => new SpecialtyRef(s.Id, s.Name, s.Slug))
            .ToDictionaryAsync(s => s.Id, ct);
    }
}
