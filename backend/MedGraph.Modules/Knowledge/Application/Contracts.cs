using FluentValidation;
using MedGraph.Modules.Knowledge.Contracts;
using MedGraph.Modules.Knowledge.Domain;
using MedGraph.Modules.References.Contracts;
using MedGraph.Shared;
using Microsoft.EntityFrameworkCore;

namespace MedGraph.Modules.Knowledge.Application;

public interface IKnowledgeDbContext
{
    DbSet<KnowledgeType> KnowledgeTypes { get; }
    DbSet<KnowledgeItem> KnowledgeItems { get; }
    DbSet<KnowledgeAlias> KnowledgeAliases { get; }
    DbSet<KnowledgeSpecialty> KnowledgeSpecialties { get; }
    DbSet<KnowledgeVersion> KnowledgeVersions { get; }
    DbSet<ContentReview> ContentReviews { get; }
    DbSet<ContentSettings> ContentSettings { get; }
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}

public record SimilarItem(Guid Id, double Similarity);

/// <summary>Database-specific text search, implemented in Infrastructure.</summary>
public interface IKnowledgeSearch
{
    /// <summary>Ids of concepts whose published content, name or alias matches the normalised term.</summary>
    IQueryable<Guid> PublishedMatches(string normalizedTerm);

    /// <summary>Concepts with a similar name or alias, best first.</summary>
    Task<IReadOnlyList<SimilarItem>> SimilarAsync(string normalizedName, Guid? typeId, int limit, CancellationToken ct);
}

// ----- requests -----

public record KnowledgeTypeRequest(string Code, string Name, string? Description, string ColorToken, string Icon,
    bool IsActive = true);

public interface IKnowledgeIdentityRequest
{
    Guid TypeId { get; }
    string Name { get; }
    string? Slug { get; }
    IReadOnlyList<string>? Aliases { get; }
    IReadOnlyList<Guid>? SpecialtyIds { get; }
    Guid? PrimarySpecialtyId { get; }
}

public record CreateKnowledgeRequest(Guid TypeId, string Name, string? Slug, IReadOnlyList<string>? Aliases,
    IReadOnlyList<Guid>? SpecialtyIds, Guid? PrimarySpecialtyId) : IKnowledgeIdentityRequest;

public record UpdateKnowledgeRequest(Guid TypeId, string Name, string? Slug, IReadOnlyList<string>? Aliases,
    IReadOnlyList<Guid>? SpecialtyIds, Guid? PrimarySpecialtyId) : IKnowledgeIdentityRequest;

public record SaveVersionRequest(string Title, string? Summary, LessonContent? Content, string? ChangeNote);
public record SetReferencesRequest(IReadOnlyList<CitationInput> References);
public record ReviewCommentRequest(string? Comment);
public record PublishRequest(DateTimeOffset? ReviewDueAt);

// ----- queries -----

public class KnowledgeListQuery : PageQuery
{
    public Guid? TypeId { get; set; }
    public Guid? SpecialtyId { get; set; }
    public Guid? TopicId { get; set; }
}

public class ManageKnowledgeQuery : PageQuery
{
    public Guid? TypeId { get; set; }
    public VersionStatus? Status { get; set; }
    public Guid? AuthorId { get; set; }
}

// ----- responses -----

public record KnowledgeTypeDto(Guid Id, string Code, string Name, string? Description, string ColorToken, string Icon,
    bool IsActive, uint Version);

public record TypeRef(Guid Id, string Code, string Name);
public record SpecialtyTag(Guid Id, string Name, string Slug, bool IsPrimary);

public record KnowledgeSummary(Guid Id, string Slug, string Title, string Summary, TypeRef Type,
    IReadOnlyList<SpecialtyTag> Specialties, DateTimeOffset PublishedAt);

public record PublishedVersionInfo(Guid Id, int Number, DateTimeOffset PublishedAt, DateTimeOffset? ReviewDueAt,
    string ApprovedBy);

public record KnowledgeDetail(Guid Id, string Slug, string Title, string Summary, TypeRef Type,
    IReadOnlyList<SpecialtyTag> Specialties, IReadOnlyList<string> Aliases, PublishedVersionInfo Version,
    LessonContent Content, IReadOnlyList<Citation> References);

public record VersionSummary(Guid Id, int Number, VersionStatus Status, string Title, string? ChangeNote,
    Guid CreatedBy, string CreatedByName, DateTimeOffset? SubmittedAt, DateTimeOffset? PublishedAt,
    DateTimeOffset UpdatedAt);

public record ReviewDto(ReviewDecision Decision, string? Comment, string ReviewerName, DateTimeOffset At);

public record VersionDto(Guid Id, Guid KnowledgeItemId, int Number, VersionStatus Status, string Title, string Summary,
    LessonContent Content, string? ChangeNote, ContentOrigin Origin, Guid CreatedBy, DateTimeOffset? SubmittedAt,
    string? ApprovedByName, DateTimeOffset? ApprovedAt, DateTimeOffset? PublishedAt, DateTimeOffset? ReviewDueAt,
    IReadOnlyList<Citation> References, IReadOnlyList<ReviewDto> Reviews);

public record ManageKnowledgeDto(Guid Id, string Slug, string Name, TypeRef Type, IReadOnlyList<SpecialtyTag> Specialties,
    IReadOnlyList<string> Aliases, Guid? PublishedVersionId, DateTimeOffset? ArchivedAt, Guid CreatedBy,
    VersionSummary LatestVersion);

public record ManageKnowledgeRow(Guid Id, string Slug, string Name, string TypeCode, int LatestVersionNumber,
    VersionStatus LatestStatus, bool IsPublished, DateTimeOffset? ArchivedAt, DateTimeOffset UpdatedAt);

public record DuplicateCandidate(Guid Id, string Slug, string Name, string TypeCode, double Similarity);

public record ReviewQueueItem(Guid KnowledgeItemId, Guid VersionId, int VersionNumber, string Title,
    VersionStatus Status, DateTimeOffset? SubmittedAt);

public record Versioned<T>(T Value, uint Version);

// ----- validators -----

public class KnowledgeTypeRequestValidator : AbstractValidator<KnowledgeTypeRequest>
{
    public KnowledgeTypeRequestValidator()
    {
        RuleFor(x => x.Code).NotEmpty().Matches("^[A-Za-z][A-Za-z0-9]{1,39}$")
            .WithMessage("Use 2 to 40 letters or digits, starting with a letter.");
        RuleFor(x => x.Name).NotEmpty().MaximumLength(80);
        RuleFor(x => x.Description).MaximumLength(500);
        RuleFor(x => x.ColorToken).NotEmpty().MaximumLength(40);
        RuleFor(x => x.Icon).NotEmpty().MaximumLength(40);
    }
}

public abstract class KnowledgeIdentityValidator<T> : AbstractValidator<T> where T : IKnowledgeIdentityRequest
{
    /// <summary>Slugs that would collide with fixed routes under /knowledge.</summary>
    private static readonly string[] Reserved = ["manage", "duplicates"];

    protected KnowledgeIdentityValidator()
    {
        RuleFor(x => x.TypeId).NotEmpty();
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Slug).MaximumLength(120).Matches("^[a-z0-9]+(-[a-z0-9]+)*$")
            .WithMessage("Use lower-case letters, digits and single hyphens.")
            .Must(s => !Reserved.Contains(s) && !Guid.TryParse(s, out _)).WithMessage("This slug is reserved.")
            .When(x => !string.IsNullOrEmpty(x.Slug));
        RuleFor(x => x.Aliases).Must(a => a is null || a.Count <= 30).WithMessage("At most 30 aliases.");
        RuleForEach(x => x.Aliases).NotEmpty().MaximumLength(200);
        RuleFor(x => x.SpecialtyIds).Must(a => a is null || a.Count <= 20).WithMessage("At most 20 specialties.");
        RuleFor(x => x.PrimarySpecialtyId)
            .Must((request, primary) => primary is null || (request.SpecialtyIds?.Contains(primary.Value) ?? false))
            .WithMessage("The primary specialty must be one of the selected specialties.");
    }
}

public class CreateKnowledgeRequestValidator : KnowledgeIdentityValidator<CreateKnowledgeRequest>;
public class UpdateKnowledgeRequestValidator : KnowledgeIdentityValidator<UpdateKnowledgeRequest>;

public class SaveVersionRequestValidator : AbstractValidator<SaveVersionRequest>
{
    public SaveVersionRequestValidator()
    {
        RuleFor(x => x.Title).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Summary).MaximumLength(2000);
        RuleFor(x => x.ChangeNote).MaximumLength(500);
    }
}

public class SetReferencesRequestValidator : AbstractValidator<SetReferencesRequest>
{
    public SetReferencesRequestValidator()
    {
        RuleFor(x => x.References).NotNull().Must(r => r is null || r.Count <= 100).WithMessage("At most 100 citations.");
        RuleForEach(x => x.References).NotNull().ChildRules(citation =>
        {
            citation.RuleFor(c => c.ReferenceId).NotEmpty();
            citation.RuleFor(c => c.Locator).MaximumLength(200);
            citation.RuleFor(c => c.Note).MaximumLength(1000);
        });
    }
}

public class ReviewCommentRequestValidator : AbstractValidator<ReviewCommentRequest>
{
    public ReviewCommentRequestValidator() => RuleFor(x => x.Comment).MaximumLength(2000);
}
