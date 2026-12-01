using System.Data;
using System.Linq.Expressions;
using MedGraph.Modules.Administration.Contracts;
using MedGraph.Modules.Specialties.Domain;
using MedGraph.Shared;
using Microsoft.EntityFrameworkCore;

namespace MedGraph.Modules.Specialties.Application;

/// <summary>
/// Manages specialties, subjects, chapters and topics. Writes that depend on the parent or child set run in
/// serializable transactions so that a node cannot be archived while a child is being added to it.
/// </summary>
public class TaxonomyService(
    ISpecialtiesDbContext db,
    ITransactionRunner transactions,
    IAuditWriter audit,
    TimeProvider clock)
{
    // ----- reads -----

    public Task<PagedResult<SpecialtyDto>> ListSpecialtiesAsync(TaxonomyListQuery query, CancellationToken ct) =>
        ListAsync(db.Specialties, null, query, SpecialtyProjection(), ct);

    public Task<PagedResult<SubjectDto>> ListSubjectsAsync(TaxonomyListQuery query, CancellationToken ct) =>
        ListAsync(db.Subjects, query.ParentId is { } p ? x => x.SpecialtyId == p : null, query, SubjectProjection(), ct);

    public Task<PagedResult<ChapterDto>> ListChaptersAsync(TaxonomyListQuery query, CancellationToken ct) =>
        ListAsync(db.Chapters, query.ParentId is { } p ? x => x.SubjectId == p : null, query, ChapterProjection(), ct);

    public Task<PagedResult<TopicDto>> ListTopicsAsync(TaxonomyListQuery query, CancellationToken ct) =>
        ListAsync(db.Topics, query.ParentId is { } p ? x => x.ChapterId == p : null, query, TopicProjection(), ct);

    public async Task<Versioned<SpecialtyDetail>> GetSpecialtyAsync(string idOrSlug, CancellationToken ct)
    {
        var source = Guid.TryParse(idOrSlug, out var id)
            ? db.Specialties.Where(x => x.Id == id)
            : db.Specialties.Where(x => x.Slug == idOrSlug);
        var entity = await source.AsNoTracking().FirstOrDefaultAsync(ct) ?? throw AppException.NotFound("Specialty");
        var dto = await source.Select(SpecialtyProjection()).FirstAsync(ct);
        var subjects = await Ordered(db.Subjects.Where(x => x.SpecialtyId == entity.Id))
            .Select(SubjectProjection()).ToListAsync(ct);
        return new(new SpecialtyDetail(dto, subjects), entity.Version);
    }

    public async Task<Versioned<SubjectDetail>> GetSubjectAsync(Guid id, CancellationToken ct)
    {
        var entity = await FindAsync(db.Subjects, id, "Subject", ct);
        var dto = await db.Subjects.Where(x => x.Id == id).Select(SubjectProjection()).FirstAsync(ct);
        var chapters = await Ordered(db.Chapters.Where(x => x.SubjectId == id)).Select(ChapterProjection()).ToListAsync(ct);
        return new(new SubjectDetail(dto, chapters), entity.Version);
    }

    public async Task<Versioned<ChapterDetail>> GetChapterAsync(Guid id, CancellationToken ct)
    {
        var entity = await FindAsync(db.Chapters, id, "Chapter", ct);
        var dto = await db.Chapters.Where(x => x.Id == id).Select(ChapterProjection()).FirstAsync(ct);
        var topics = await Ordered(db.Topics.Where(x => x.ChapterId == id)).Select(TopicProjection()).ToListAsync(ct);
        return new(new ChapterDetail(dto, topics), entity.Version);
    }

    // ----- specialties -----

    public Task<Versioned<SpecialtyDto>> CreateSpecialtyAsync(SpecialtyRequest request, CancellationToken ct) =>
        CreateAsync(db.Specialties, new Specialty { ColorToken = request.ColorToken, Icon = request.Icon }, request,
            _ => true, null, SpecialtyProjection(), ct);

    public Task<Versioned<SpecialtyDto>> UpdateSpecialtyAsync(Guid id, SpecialtyRequest request, uint version, CancellationToken ct) =>
        UpdateAsync(db.Specialties, id, request, version, entity =>
        {
            entity.ColorToken = request.ColorToken;
            entity.Icon = request.Icon;
            return Task.FromResult<Expression<Func<Specialty, bool>>>(_ => true);
        }, SpecialtyProjection(), ct);

    public Task ArchiveSpecialtyAsync(Guid id, CancellationToken ct) =>
        ArchiveAsync(db.Specialties, id, t => db.Subjects.AnyAsync(x => x.SpecialtyId == id, t), ct);

    public Task ReorderSpecialtiesAsync(ReorderRequest request, CancellationToken ct) =>
        ReorderAsync(db.Specialties, _ => true, request, ct);

    // ----- subjects -----

    public Task<Versioned<SubjectDto>> CreateSubjectAsync(SubjectRequest request, CancellationToken ct) =>
        CreateAsync(db.Subjects, new Subject { SpecialtyId = request.SpecialtyId }, request,
            x => x.SpecialtyId == request.SpecialtyId,
            t => RequireParentAsync(db.Specialties, request.SpecialtyId, "specialtyId", t), SubjectProjection(), ct);

    public Task<Versioned<SubjectDto>> UpdateSubjectAsync(Guid id, SubjectRequest request, uint version, CancellationToken ct) =>
        UpdateAsync(db.Subjects, id, request, version, async entity =>
        {
            if (entity.SpecialtyId != request.SpecialtyId)
            {
                await RequireParentAsync(db.Specialties, request.SpecialtyId, "specialtyId", ct);
                entity.SortOrder = await NextOrderAsync(db.Subjects.Where(x => x.SpecialtyId == request.SpecialtyId), ct);
                entity.SpecialtyId = request.SpecialtyId;
            }
            return x => x.SpecialtyId == request.SpecialtyId;
        }, SubjectProjection(), ct);

    public Task ArchiveSubjectAsync(Guid id, CancellationToken ct) =>
        ArchiveAsync(db.Subjects, id, t => db.Chapters.AnyAsync(x => x.SubjectId == id, t), ct);

    public Task ReorderSubjectsAsync(ReorderRequest request, CancellationToken ct)
    {
        var parent = RequireParentId(request);
        return ReorderAsync(db.Subjects, x => x.SpecialtyId == parent, request, ct);
    }

    // ----- chapters -----

    public Task<Versioned<ChapterDto>> CreateChapterAsync(ChapterRequest request, CancellationToken ct) =>
        CreateAsync(db.Chapters, new Chapter { SubjectId = request.SubjectId }, request,
            x => x.SubjectId == request.SubjectId,
            t => RequireParentAsync(db.Subjects, request.SubjectId, "subjectId", t), ChapterProjection(), ct);

    public Task<Versioned<ChapterDto>> UpdateChapterAsync(Guid id, ChapterRequest request, uint version, CancellationToken ct) =>
        UpdateAsync(db.Chapters, id, request, version, async entity =>
        {
            if (entity.SubjectId != request.SubjectId)
            {
                await RequireParentAsync(db.Subjects, request.SubjectId, "subjectId", ct);
                entity.SortOrder = await NextOrderAsync(db.Chapters.Where(x => x.SubjectId == request.SubjectId), ct);
                entity.SubjectId = request.SubjectId;
            }
            return x => x.SubjectId == request.SubjectId;
        }, ChapterProjection(), ct);

    public Task ArchiveChapterAsync(Guid id, CancellationToken ct) =>
        ArchiveAsync(db.Chapters, id, t => db.Topics.AnyAsync(x => x.ChapterId == id, t), ct);

    public Task ReorderChaptersAsync(ReorderRequest request, CancellationToken ct)
    {
        var parent = RequireParentId(request);
        return ReorderAsync(db.Chapters, x => x.SubjectId == parent, request, ct);
    }

    // ----- topics -----

    public Task<Versioned<TopicDto>> CreateTopicAsync(TopicRequest request, CancellationToken ct) =>
        CreateAsync(db.Topics, new Topic { ChapterId = request.ChapterId }, request,
            x => x.ChapterId == request.ChapterId,
            t => RequireParentAsync(db.Chapters, request.ChapterId, "chapterId", t), TopicProjection(), ct);

    public Task<Versioned<TopicDto>> UpdateTopicAsync(Guid id, TopicRequest request, uint version, CancellationToken ct) =>
        UpdateAsync(db.Topics, id, request, version, async entity =>
        {
            if (entity.ChapterId != request.ChapterId)
            {
                await RequireParentAsync(db.Chapters, request.ChapterId, "chapterId", ct);
                entity.SortOrder = await NextOrderAsync(db.Topics.Where(x => x.ChapterId == request.ChapterId), ct);
                entity.ChapterId = request.ChapterId;
            }
            return x => x.ChapterId == request.ChapterId;
        }, TopicProjection(), ct);

    public Task ArchiveTopicAsync(Guid id, CancellationToken ct) =>
        ArchiveAsync(db.Topics, id, _ => Task.FromResult(false), ct);

    public Task ReorderTopicsAsync(ReorderRequest request, CancellationToken ct)
    {
        var parent = RequireParentId(request);
        return ReorderAsync(db.Topics, x => x.ChapterId == parent, request, ct);
    }

    // ----- shared behaviour -----

    private async Task<PagedResult<TDto>> ListAsync<TNode, TDto>(IQueryable<TNode> source,
        Expression<Func<TNode, bool>>? filter, TaxonomyListQuery query,
        Expression<Func<TNode, TDto>> projection, CancellationToken ct) where TNode : TaxonomyNode
    {
        if (filter is not null) source = source.Where(filter);
        var term = TextNormalizer.Normalize(query.Q);
        if (term.Length > 0) source = source.Where(x => x.NormalizedName.Contains(term));

        var (field, descending) = query.ParseSort("order", "order", "name", "createdAt");
        var ordered = field switch
        {
            "name" => descending ? source.OrderByDescending(x => x.NormalizedName) : source.OrderBy(x => x.NormalizedName),
            "createdAt" => descending ? source.OrderByDescending(x => x.CreatedAt) : source.OrderBy(x => x.CreatedAt),
            _ => descending ? source.OrderByDescending(x => x.SortOrder) : source.OrderBy(x => x.SortOrder),
        };

        var total = await source.CountAsync(ct);
        var items = await ordered.ThenBy(x => x.Id).Skip(query.Skip).Take(query.PageSize).Select(projection).ToListAsync(ct);
        return new PagedResult<TDto>(items, query.Page, query.PageSize, total);
    }

    private Task<Versioned<TDto>> CreateAsync<TNode, TDto>(DbSet<TNode> set, TNode entity, ITaxonomyRequest request,
        Expression<Func<TNode, bool>> siblings, Func<CancellationToken, Task>? requireParent,
        Expression<Func<TNode, TDto>> projection, CancellationToken ct) where TNode : TaxonomyNode =>
        transactions.RunAsync(async token =>
        {
            if (requireParent is not null) await requireParent(token);
            Apply(entity, request, request.Slug ?? TextNormalizer.Slugify(request.Name));
            var peers = set.Where(siblings);
            await EnsureUniqueAsync(peers, entity, token);
            entity.SortOrder = await NextOrderAsync(peers, token);
            set.Add(entity);
            audit.Record($"{Kind<TNode>()}.created", Kind<TNode>(), entity.Id, new { entity.Name });
            await db.SaveChangesAsync(token);
            var dto = await set.Where(x => x.Id == entity.Id).Select(projection).FirstAsync(token);
            return new Versioned<TDto>(dto, entity.Version);
        }, ct, IsolationLevel.Serializable);

    private Task<Versioned<TDto>> UpdateAsync<TNode, TDto>(DbSet<TNode> set, Guid id, ITaxonomyRequest request, uint version,
        Func<TNode, Task<Expression<Func<TNode, bool>>>> applySpecific,
        Expression<Func<TNode, TDto>> projection, CancellationToken ct) where TNode : TaxonomyNode =>
        transactions.RunAsync(async token =>
        {
            var entity = await set.FirstOrDefaultAsync(x => x.Id == id, token)
                ?? throw AppException.NotFound(typeof(TNode).Name);
            Concurrency.Ensure(entity, version);
            var siblings = await applySpecific(entity);
            // The slug is part of links, so it changes only when asked for.
            Apply(entity, request, string.IsNullOrEmpty(request.Slug) ? entity.Slug : request.Slug);
            await EnsureUniqueAsync(set.Where(siblings), entity, token);
            entity.UpdatedAt = clock.GetUtcNow();
            audit.Record($"{Kind<TNode>()}.updated", Kind<TNode>(), entity.Id, new { entity.Name });
            await db.SaveChangesAsync(token);
            var dto = await set.Where(x => x.Id == id).Select(projection).FirstAsync(token);
            return new Versioned<TDto>(dto, entity.Version);
        }, ct, IsolationLevel.Serializable);

    private Task ArchiveAsync<TNode>(DbSet<TNode> set, Guid id, Func<CancellationToken, Task<bool>> hasChildren,
        CancellationToken ct) where TNode : TaxonomyNode =>
        transactions.RunAsync(async token =>
        {
            var entity = await set.FirstOrDefaultAsync(x => x.Id == id, token)
                ?? throw AppException.NotFound(typeof(TNode).Name);
            if (await hasChildren(token))
            {
                throw AppException.Conflict("has_children", "Move or archive the items inside it first.");
            }
            entity.DeletedAt = clock.GetUtcNow();
            audit.Record($"{Kind<TNode>()}.archived", Kind<TNode>(), entity.Id, new { entity.Name });
            await db.SaveChangesAsync(token);
            return true;
        }, ct, IsolationLevel.Serializable);

    private Task ReorderAsync<TNode>(DbSet<TNode> set, Expression<Func<TNode, bool>> siblings, ReorderRequest request,
        CancellationToken ct) where TNode : TaxonomyNode =>
        transactions.RunAsync(async token =>
        {
            var nodes = await set.Where(siblings).ToListAsync(token);
            var byId = nodes.ToDictionary(x => x.Id);
            if (request.OrderedIds.Count != nodes.Count || request.OrderedIds.Any(i => !byId.ContainsKey(i)))
            {
                throw AppException.Conflict("order_mismatch",
                    "The list must contain every item of this level exactly once. Reload and try again.");
            }
            for (var i = 0; i < request.OrderedIds.Count; i++) byId[request.OrderedIds[i]].SortOrder = i;
            audit.Record($"{Kind<TNode>()}.reordered", Kind<TNode>(), request.ParentId);
            await db.SaveChangesAsync(token);
            return true;
        }, ct, IsolationLevel.Serializable);

    private static void Apply(TaxonomyNode entity, ITaxonomyRequest request, string slug)
    {
        entity.Name = request.Name.Trim();
        entity.NormalizedName = TextNormalizer.Normalize(request.Name);
        entity.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
        entity.Slug = slug;
    }

    private static async Task EnsureUniqueAsync<TNode>(IQueryable<TNode> siblings, TNode entity, CancellationToken ct)
        where TNode : TaxonomyNode
    {
        if (await siblings.AnyAsync(x => x.Id != entity.Id
                && (x.NormalizedName == entity.NormalizedName || x.Slug == entity.Slug), ct))
        {
            throw AppException.Conflict("duplicate_name", "Another item here already uses this name or slug.");
        }
    }

    private static async Task<int> NextOrderAsync<TNode>(IQueryable<TNode> siblings, CancellationToken ct)
        where TNode : TaxonomyNode => (await siblings.MaxAsync(x => (int?)x.SortOrder, ct) ?? -1) + 1;

    private static async Task RequireParentAsync<TNode>(IQueryable<TNode> parents, Guid id, string field,
        CancellationToken ct) where TNode : TaxonomyNode
    {
        if (!await parents.AnyAsync(x => x.Id == id, ct)) throw AppException.Invalid(field, "The parent was not found.");
    }

    private static Guid RequireParentId(ReorderRequest request) =>
        request.ParentId ?? throw AppException.Invalid("parentId", "parentId is required.");

    private static async Task<TNode> FindAsync<TNode>(IQueryable<TNode> set, Guid id, string what, CancellationToken ct)
        where TNode : TaxonomyNode =>
        await set.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound(what);

    private static IQueryable<TNode> Ordered<TNode>(IQueryable<TNode> source) where TNode : TaxonomyNode =>
        source.OrderBy(x => x.SortOrder).ThenBy(x => x.Id);

    private static string Kind<TNode>() => typeof(TNode).Name.ToLowerInvariant();

    private Expression<Func<Specialty, SpecialtyDto>> SpecialtyProjection() => x => new SpecialtyDto(
        x.Id, x.Name, x.Slug, x.Description, x.ColorToken, x.Icon, x.SortOrder,
        db.Subjects.Count(c => c.SpecialtyId == x.Id));

    private Expression<Func<Subject, SubjectDto>> SubjectProjection() => x => new SubjectDto(
        x.Id, x.SpecialtyId, x.Name, x.Slug, x.Description, x.SortOrder, db.Chapters.Count(c => c.SubjectId == x.Id));

    private Expression<Func<Chapter, ChapterDto>> ChapterProjection() => x => new ChapterDto(
        x.Id, x.SubjectId, x.Name, x.Slug, x.Description, x.SortOrder, db.Topics.Count(c => c.ChapterId == x.Id));

    private static Expression<Func<Topic, TopicDto>> TopicProjection() => x => new TopicDto(
        x.Id, x.ChapterId, x.Name, x.Slug, x.Description, x.SortOrder);
}
