using MedGraph.Modules.Administration.Contracts;
using MedGraph.Modules.References.Contracts;
using MedGraph.Modules.References.Domain;
using MedGraph.Shared;
using Microsoft.EntityFrameworkCore;

namespace MedGraph.Modules.References.Application;

public class ReferenceService(
    IReferencesDbContext db,
    IAuditWriter audit,
    IVersionVisibility visibility,
    IEnumerable<IReferenceUsage> otherUsage,
    ICurrentUser user,
    TimeProvider clock)
{
    public async Task<PagedResult<ReferenceDto>> ListAsync(ReferenceListQuery query, CancellationToken ct)
    {
        IQueryable<ReferenceSource> source = db.ReferenceSources;
        if (query.Type is { } type) source = source.Where(x => x.Type == type);
        if (query.IsVerified is { } verified) source = source.Where(x => (x.VerifiedAt != null) == verified);
        var term = TextNormalizer.Normalize(query.Q);
        if (term.Length > 0)
        {
            var doi = query.Q!.Trim().ToLowerInvariant();
            source = source.Where(x => x.NormalizedTitle.Contains(term) || x.NormalizedDoi == doi);
        }

        var (field, descending) = query.ParseSort("title", "title", "year", "createdAt");
        var ordered = field switch
        {
            "year" => descending ? source.OrderByDescending(x => x.PublicationYear) : source.OrderBy(x => x.PublicationYear),
            "createdAt" => descending ? source.OrderByDescending(x => x.CreatedAt) : source.OrderBy(x => x.CreatedAt),
            _ => descending ? source.OrderByDescending(x => x.NormalizedTitle) : source.OrderBy(x => x.NormalizedTitle),
        };

        var total = await source.CountAsync(ct);
        var items = await ordered.ThenBy(x => x.Id).Skip(query.Skip).Take(query.PageSize).AsNoTracking().ToListAsync(ct);
        return new PagedResult<ReferenceDto>(items.Select(ToDto).ToList(), query.Page, query.PageSize, total);
    }

    public async Task<(ReferenceDto Value, uint Version)> GetAsync(Guid id, CancellationToken ct)
    {
        var entity = await FindAsync(id, ct);
        return (ToDto(entity), entity.Version);
    }

    public async Task<(ReferenceDto Value, uint Version)> CreateAsync(ReferenceRequest request, CancellationToken ct)
    {
        var entity = new ReferenceSource { CreatedBy = user.RequireUserId() };
        Apply(entity, request);
        await EnsureDoiUnusedAsync(entity, ct);
        db.ReferenceSources.Add(entity);
        audit.Record("reference.created", "reference", entity.Id, new { entity.Title });
        await db.SaveChangesAsync(ct);
        return (ToDto(entity), entity.Version);
    }

    public async Task<(ReferenceDto Value, uint Version)> UpdateAsync(Guid id, ReferenceRequest request, uint version,
        CancellationToken ct)
    {
        var entity = await FindAsync(id, ct);
        Concurrency.Ensure(entity, version);
        await EnsureMayChangeAsync(entity, ct);
        Apply(entity, request);
        await EnsureDoiUnusedAsync(entity, ct);
        // A changed source has to be checked again.
        entity.VerifiedAt = null;
        entity.VerifiedBy = null;
        entity.UpdatedAt = clock.GetUtcNow();
        audit.Record("reference.updated", "reference", entity.Id, new { entity.Title });
        await db.SaveChangesAsync(ct);
        return (ToDto(entity), entity.Version);
    }

    public async Task<(ReferenceDto Value, uint Version)> VerifyAsync(Guid id, uint version, CancellationToken ct)
    {
        var entity = await FindAsync(id, ct);
        Concurrency.Ensure(entity, version);
        entity.VerifiedBy = user.RequireUserId();
        entity.VerifiedAt = clock.GetUtcNow();
        audit.Record("reference.verified", "reference", entity.Id);
        await db.SaveChangesAsync(ct);
        return (ToDto(entity), entity.Version);
    }

    public async Task ArchiveAsync(Guid id, CancellationToken ct)
    {
        var entity = await FindAsync(id, ct);
        var cited = await db.KnowledgeReferences.AnyAsync(x => x.ReferenceSourceId == id, ct);
        foreach (var usage in otherUsage) cited |= await usage.IsCitedAsync(id, ct);
        if (cited)
        {
            throw AppException.Conflict("reference_in_use", "This source is cited and cannot be removed.");
        }
        entity.DeletedAt = clock.GetUtcNow();
        audit.Record("reference.archived", "reference", entity.Id, new { entity.Title });
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Learners already see a source cited by published content, so only reviewers and admins change it.</summary>
    private async Task EnsureMayChangeAsync(ReferenceSource entity, CancellationToken ct)
    {
        if (user.IsAdmin() || user.IsMedicalReviewer) return;
        var citing = await db.KnowledgeReferences.Where(x => x.ReferenceSourceId == entity.Id)
            .Select(x => x.KnowledgeVersionId).ToListAsync(ct);
        var visible = citing.Count > 0 && await visibility.AnyVisibleToLearnersAsync(citing, ct);
        foreach (var usage in otherUsage) visible |= await usage.IsVisibleToLearnersAsync(entity.Id, ct);
        if (visible)
        {
            throw AppException.Forbidden("This source is cited by published content. Ask a reviewer to change it.");
        }
    }

    private async Task EnsureDoiUnusedAsync(ReferenceSource entity, CancellationToken ct)
    {
        if (entity.NormalizedDoi is { } doi
            && await db.ReferenceSources.AnyAsync(x => x.Id != entity.Id && x.NormalizedDoi == doi, ct))
        {
            throw AppException.Conflict("duplicate_reference", "A source with this DOI already exists.");
        }
    }

    private async Task<ReferenceSource> FindAsync(Guid id, CancellationToken ct) =>
        await db.ReferenceSources.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound("Reference");

    private static void Apply(ReferenceSource e, ReferenceRequest r)
    {
        static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

        e.Type = r.Type;
        e.Title = r.Title.Trim();
        e.NormalizedTitle = TextNormalizer.Normalize(r.Title);
        e.Authors = r.Authors?.Select(a => a.Trim()).ToList() ?? [];
        e.ContainerTitle = Clean(r.ContainerTitle);
        e.Publisher = Clean(r.Publisher);
        e.PublicationYear = r.PublicationYear;
        e.Edition = Clean(r.Edition);
        e.Volume = Clean(r.Volume);
        e.Issue = Clean(r.Issue);
        e.Pages = Clean(r.Pages);
        e.Doi = Clean(r.Doi);
        e.NormalizedDoi = e.Doi?.ToLowerInvariant();
        e.Isbn = Clean(r.Isbn);
        e.Url = Clean(r.Url);
        e.AccessedOn = r.AccessedOn;
        e.LicenseName = Clean(r.LicenseName);
        e.LicenseUrl = Clean(r.LicenseUrl);
        e.UsageNotes = Clean(r.UsageNotes);
        e.AiUse = r.AiUse;
    }

    private static ReferenceDto ToDto(ReferenceSource e) => new(
        e.Id, e.Type, e.Title, e.Authors, e.ContainerTitle, e.Publisher, e.PublicationYear, e.Edition, e.Volume,
        e.Issue, e.Pages, e.Doi, e.Isbn, e.Url, e.AccessedOn, e.LicenseName, e.LicenseUrl, e.UsageNotes, e.AiUse,
        e.VerifiedAt is not null, e.VerifiedAt, e.UpdatedAt);
}
