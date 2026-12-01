using System.Text.RegularExpressions;
using FluentValidation;
using MedGraph.Modules.References.Domain;
using MedGraph.Shared;
using Microsoft.EntityFrameworkCore;

namespace MedGraph.Modules.References.Application;

public interface IReferencesDbContext
{
    DbSet<ReferenceSource> ReferenceSources { get; }
    DbSet<KnowledgeReference> KnowledgeReferences { get; }
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}

public record ReferenceRequest(
    ReferenceType Type, string Title, IReadOnlyList<string>? Authors, string? ContainerTitle, string? Publisher,
    int? PublicationYear, string? Edition, string? Volume, string? Issue, string? Pages, string? Doi, string? Isbn,
    string? Url, DateOnly? AccessedOn, string? LicenseName, string? LicenseUrl, string? UsageNotes,
    AiUsePermission AiUse = AiUsePermission.Unknown);

public record ReferenceDto(
    Guid Id, ReferenceType Type, string Title, IReadOnlyList<string> Authors, string? ContainerTitle, string? Publisher,
    int? PublicationYear, string? Edition, string? Volume, string? Issue, string? Pages, string? Doi, string? Isbn,
    string? Url, DateOnly? AccessedOn, string? LicenseName, string? LicenseUrl, string? UsageNotes,
    AiUsePermission AiUse, bool IsVerified, DateTimeOffset? VerifiedAt, DateTimeOffset UpdatedAt);

public class ReferenceListQuery : PageQuery
{
    public ReferenceType? Type { get; set; }
    public bool? IsVerified { get; set; }
}

public partial class ReferenceRequestValidator : AbstractValidator<ReferenceRequest>
{
    [GeneratedRegex(@"^10\.\d{4,9}/\S+$")]
    private static partial Regex DoiPattern();

    public ReferenceRequestValidator(TimeProvider clock)
    {
        RuleFor(x => x.Type).IsInEnum();
        RuleFor(x => x.AiUse).IsInEnum();
        RuleFor(x => x.Title).NotEmpty().MaximumLength(500);
        RuleFor(x => x.Authors).Must(a => a is null || a.Count <= 50).WithMessage("At most 50 authors.");
        RuleForEach(x => x.Authors).NotEmpty().MaximumLength(200);
        RuleFor(x => x.ContainerTitle).MaximumLength(500);
        RuleFor(x => x.Publisher).MaximumLength(300);
        RuleFor(x => x.PublicationYear)
            .Must(y => y is null || (y >= 1400 && y <= clock.GetUtcNow().Year + 1))
            .WithMessage("The publication year is out of range.");
        RuleFor(x => x.Edition).MaximumLength(100);
        RuleFor(x => x.Volume).MaximumLength(50);
        RuleFor(x => x.Issue).MaximumLength(50);
        RuleFor(x => x.Pages).MaximumLength(50);
        RuleFor(x => x.Doi).MaximumLength(200)
            .Must(d => string.IsNullOrWhiteSpace(d) || DoiPattern().IsMatch(d.Trim()))
            .WithMessage("A DOI looks like 10.1234/abc, without a web address.");
        RuleFor(x => x.Isbn).Must(BeAnIsbn).WithMessage("The ISBN is not valid; check its digits.");
        RuleFor(x => x.Url).MaximumLength(2000).Must(BeAWebAddress).WithMessage("Use an http or https address.");
        RuleFor(x => x.LicenseName).MaximumLength(200);
        RuleFor(x => x.LicenseUrl).MaximumLength(2000).Must(BeAWebAddress).WithMessage("Use an http or https address.");
        RuleFor(x => x.UsageNotes).MaximumLength(2000);
        RuleFor(x => x.AccessedOn)
            .Must(d => d is null || d <= DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime).AddDays(1))
            .WithMessage("The access date cannot be in the future.");
        RuleFor(x => x).Must(x => !string.IsNullOrWhiteSpace(x.Doi) || !string.IsNullOrWhiteSpace(x.Isbn)
                || !string.IsNullOrWhiteSpace(x.Url) || !string.IsNullOrWhiteSpace(x.Publisher))
            .OverridePropertyName("source")
            .WithMessage("Provide at least a DOI, ISBN, web address or publisher so the source can be traced.");
    }

    private static bool BeAWebAddress(string? value) =>
        string.IsNullOrWhiteSpace(value)
        || (Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https");

    /// <summary>Checks the ISBN-10 or ISBN-13 check digit.</summary>
    public static bool BeAnIsbn(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return true;
        var d = value.Replace("-", "").Replace(" ", "").ToUpperInvariant();
        if (d.Length == 13 && d.All(char.IsAsciiDigit))
        {
            return d.Select((c, i) => (c - '0') * (i % 2 == 0 ? 1 : 3)).Sum() % 10 == 0;
        }
        if (d.Length == 10 && d[..9].All(char.IsAsciiDigit) && (char.IsAsciiDigit(d[9]) || d[9] == 'X'))
        {
            return d.Select((c, i) => (c == 'X' ? 10 : c - '0') * (10 - i)).Sum() % 11 == 0;
        }
        return false;
    }
}
