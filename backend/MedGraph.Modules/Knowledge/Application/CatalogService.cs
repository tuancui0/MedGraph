using MedGraph.Modules.Administration.Contracts;
using MedGraph.Modules.Identity.Contracts;
using MedGraph.Modules.Knowledge.Domain;
using MedGraph.Modules.References.Contracts;
using MedGraph.Modules.Specialties.Contracts;
using MedGraph.Shared;
using Microsoft.EntityFrameworkCore;

namespace MedGraph.Modules.Knowledge.Application;

/// <summary>Knowledge types, canonical concept identity, and the learner-facing library.</summary>
public class CatalogService(
    IKnowledgeDbContext db,
    IKnowledgeSearch search,
    ISpecialtyLookup specialties,
    ITopicContents topics,
    ICitationService citations,
    IUserDirectory users,
    ITransactionRunner transactions,
    IAuditWriter audit,
    ICurrentUser user,
    TimeProvider clock)
{
    // ----- knowledge types -----

    public async Task<IReadOnlyList<KnowledgeTypeDto>> ListTypesAsync(CancellationToken ct) =>
        (await db.KnowledgeTypes.AsNoTracking().OrderBy(t => t.Name).ToListAsync(ct)).Select(ToDto).ToList();

    public async Task<KnowledgeTypeDto> CreateTypeAsync(KnowledgeTypeRequest request, CancellationToken ct)
    {
        var type = new KnowledgeType { Code = request.Code, NormalizedCode = request.Code.ToLowerInvariant() };
        if (await db.KnowledgeTypes.AnyAsync(t => t.NormalizedCode == type.NormalizedCode, ct))
        {
            throw AppException.Conflict("duplicate_type", "A knowledge type with this code already exists.");
        }
        Apply(type, request);
        db.KnowledgeTypes.Add(type);
        audit.Record("knowledge_type.created", "knowledge_type", type.Id, new { type.Code });
        await db.SaveChangesAsync(ct);
        return ToDto(type);
    }

    public async Task<KnowledgeTypeDto> UpdateTypeAsync(Guid id, KnowledgeTypeRequest request, uint version, CancellationToken ct)
    {
        var type = await db.KnowledgeTypes.FirstOrDefaultAsync(t => t.Id == id, ct)
            ?? throw AppException.NotFound("Knowledge type");
        Concurrency.Ensure(type, version);
        if (!type.Code.Equals(request.Code, StringComparison.Ordinal))
        {
            throw AppException.Rule("code_immutable", "The code of a knowledge type cannot be changed.");
        }
        Apply(type, request);
        audit.Record("knowledge_type.updated", "knowledge_type", type.Id, new { type.Code, type.IsActive });
        await db.SaveChangesAsync(ct);
        return ToDto(type);
    }

    // ----- concept identity -----

    public async Task<Versioned<ManageKnowledgeDto>> CreateAsync(CreateKnowledgeRequest request, CancellationToken ct)
    {
        var author = user.RequireUserId();
        var id = await transactions.RunAsync(async token =>
        {
            var item = new KnowledgeItem { CreatedBy = author };
            await ApplyIdentityAsync(item, request, isNew: true, token);
            db.KnowledgeItems.Add(item);

            var draft = KnowledgeVersion.NewDraft(item.Id, 1, author);
            draft.Title = item.CanonicalName;
            draft.SearchTitle = item.NormalizedName;
            draft.Content = LessonContentProcessor.Process(LessonContent.Empty).Json;
            db.KnowledgeVersions.Add(draft);

            audit.Record("knowledge.created", "knowledge", item.Id, new { item.CanonicalName });
            await db.SaveChangesAsync(token);
            return item.Id;
        }, ct);

        return await GetForManagementAsync(id, ct);
    }

    public async Task<Versioned<ManageKnowledgeDto>> UpdateAsync(Guid id, UpdateKnowledgeRequest request, uint version,
        CancellationToken ct)
    {
        var actor = user.RequireUserId();
        await transactions.RunAsync(async token =>
        {
            var item = await LoadAsync(id, token);
            Concurrency.Ensure(item, version);
            item.EnsureNotArchived();

            var open = await db.KnowledgeVersions.FirstOrDefaultAsync(v => v.KnowledgeItemId == id
                && v.Status != VersionStatus.Published && v.Status != VersionStatus.Superseded
                && v.Status != VersionStatus.Rejected, token);
            EnsureMayChangeIdentity(item, open, actor);

            if (item.CurrentPublishedVersionId is not null && !string.IsNullOrEmpty(request.Slug) && request.Slug != item.Slug)
            {
                throw AppException.Rule("slug_locked", "The address of a published concept cannot be changed.");
            }

            var before = new { item.CanonicalName, item.KnowledgeTypeId };
            await ApplyIdentityAsync(item, request, isNew: false, token);
            if (open?.Status == VersionStatus.Draft) open.AddContributor(actor);
            item.UpdatedAt = clock.GetUtcNow();
            audit.Record("knowledge.identity_updated", "knowledge", item.Id,
                new { before, after = new { item.CanonicalName, item.KnowledgeTypeId } });
            await db.SaveChangesAsync(token);
            return true;
        }, ct);

        return await GetForManagementAsync(id, ct);
    }

    public async Task ArchiveAsync(Guid id, CancellationToken ct)
    {
        var item = await db.KnowledgeItems.FirstOrDefaultAsync(i => i.Id == id, ct) ?? throw AppException.NotFound("Concept");
        item.EnsureNotArchived();
        item.ArchivedAt = clock.GetUtcNow();
        audit.Record("knowledge.archived", "knowledge", item.Id, new { item.CanonicalName });
        await db.SaveChangesAsync(ct);
    }

    public async Task<Versioned<ManageKnowledgeDto>> GetForManagementAsync(Guid id, CancellationToken ct)
    {
        var item = await db.KnowledgeItems.AsNoTracking().Include(i => i.Aliases).Include(i => i.Specialties)
            .FirstOrDefaultAsync(i => i.Id == id, ct) ?? throw AppException.NotFound("Concept");
        var type = await db.KnowledgeTypes.AsNoTracking().SingleAsync(t => t.Id == item.KnowledgeTypeId, ct);
        var latest = await db.KnowledgeVersions.AsNoTracking().Where(v => v.KnowledgeItemId == id)
            .OrderByDescending(v => v.VersionNumber).FirstAsync(ct);
        var names = await users.GetDisplayNamesAsync([latest.CreatedBy], ct);
        var tags = await TagsAsync([item], ct);

        var dto = new ManageKnowledgeDto(item.Id, item.Slug, item.CanonicalName, ToRef(type), tags[item.Id],
            item.Aliases.Select(a => a.Alias).Order().ToList(), item.CurrentPublishedVersionId, item.ArchivedAt,
            item.CreatedBy, KnowledgeMapping.Summary(latest, names));
        return new(dto, item.Version);
    }

    public async Task<PagedResult<ManageKnowledgeRow>> ListForManagementAsync(ManageKnowledgeQuery query, CancellationToken ct)
    {
        var source =
            from item in db.KnowledgeItems
            join type in db.KnowledgeTypes on item.KnowledgeTypeId equals type.Id
            from latest in db.KnowledgeVersions
                .Where(v => v.KnowledgeItemId == item.Id)
                .OrderByDescending(v => v.VersionNumber).Take(1)
            select new { item, type, latest };

        if (query.TypeId is { } typeId) source = source.Where(x => x.item.KnowledgeTypeId == typeId);
        if (query.Status is { } status) source = source.Where(x => x.latest.Status == status);
        if (query.AuthorId is { } author) source = source.Where(x => x.item.CreatedBy == author);
        var term = TextNormalizer.Normalize(query.Q);
        if (term.Length > 0) source = source.Where(x => x.item.NormalizedName.Contains(term));

        var (field, descending) = query.ParseSort("-updatedAt", "updatedAt", "name");
        var ordered = field == "name"
            ? descending ? source.OrderByDescending(x => x.item.NormalizedName) : source.OrderBy(x => x.item.NormalizedName)
            : descending ? source.OrderByDescending(x => x.latest.UpdatedAt) : source.OrderBy(x => x.latest.UpdatedAt);

        var total = await source.CountAsync(ct);
        var rows = await ordered.ThenBy(x => x.item.Id).Skip(query.Skip).Take(query.PageSize)
            .Select(x => new ManageKnowledgeRow(x.item.Id, x.item.Slug, x.item.CanonicalName, x.type.Code,
                x.latest.VersionNumber, x.latest.Status, x.item.CurrentPublishedVersionId != null,
                x.item.ArchivedAt, x.latest.UpdatedAt))
            .ToListAsync(ct);
        return new PagedResult<ManageKnowledgeRow>(rows, query.Page, query.PageSize, total);
    }

    public async Task<IReadOnlyList<DuplicateCandidate>> FindDuplicatesAsync(string? name, Guid? typeId, CancellationToken ct)
    {
        var term = TextNormalizer.Normalize(name);
        if (term.Length is < 2 or > 200) throw AppException.Invalid("name", "Enter between 2 and 200 characters.");

        var similar = await search.SimilarAsync(term, typeId, 10, ct);
        var ids = similar.Select(s => s.Id).ToList();
        var rows = await (from item in db.KnowledgeItems
                          join type in db.KnowledgeTypes on item.KnowledgeTypeId equals type.Id
                          where ids.Contains(item.Id)
                          select new { item.Id, item.Slug, item.CanonicalName, type.Code }).ToDictionaryAsync(x => x.Id, ct);
        return similar.Where(s => rows.ContainsKey(s.Id))
            .Select(s => new DuplicateCandidate(s.Id, rows[s.Id].Slug, rows[s.Id].CanonicalName, rows[s.Id].Code, s.Similarity))
            .ToList();
    }

    // ----- learner library: published content only -----

    public async Task<PagedResult<KnowledgeSummary>> ListPublishedAsync(KnowledgeListQuery query, CancellationToken ct)
    {
        var source =
            from item in db.KnowledgeItems
            join version in db.KnowledgeVersions on item.CurrentPublishedVersionId equals (Guid?)version.Id
            join type in db.KnowledgeTypes on item.KnowledgeTypeId equals type.Id
            where item.ArchivedAt == null && version.Status == VersionStatus.Published
            select new { item, version, type };

        if (query.TypeId is { } typeId) source = source.Where(x => x.item.KnowledgeTypeId == typeId);
        if (query.SpecialtyId is { } specialtyId)
        {
            source = source.Where(x => db.KnowledgeSpecialties.Any(s => s.KnowledgeItemId == x.item.Id && s.SpecialtyId == specialtyId));
        }
        if (query.TopicId is { } topicId)
        {
            var inTopic = await topics.GetKnowledgeIdsAsync(topicId, ct);
            source = source.Where(x => inTopic.Contains(x.item.Id));
        }
        var term = TextNormalizer.Normalize(query.Q);
        if (term.Length > 0)
        {
            var matches = search.PublishedMatches(term);
            source = source.Where(x => matches.Contains(x.item.Id));
        }

        var (field, descending) = query.ParseSort("title", "title", "publishedAt");
        var ordered = field == "publishedAt"
            ? descending ? source.OrderByDescending(x => x.version.PublishedAt) : source.OrderBy(x => x.version.PublishedAt)
            : descending ? source.OrderByDescending(x => x.version.SearchTitle) : source.OrderBy(x => x.version.SearchTitle);

        var total = await source.CountAsync(ct);
        var rows = await ordered.ThenBy(x => x.item.Id).Skip(query.Skip).Take(query.PageSize)
            .Select(x => new
            {
                x.item.Id, x.item.Slug, x.version.Title, x.version.Summary, x.version.PublishedAt,
                x.type,
            }).ToListAsync(ct);

        var ids = rows.Select(r => r.Id).ToList();
        var tags = await TagsAsync(await db.KnowledgeItems.AsNoTracking().Include(i => i.Specialties)
            .Where(i => ids.Contains(i.Id)).ToListAsync(ct), ct);

        return new PagedResult<KnowledgeSummary>(
            rows.Select(r => new KnowledgeSummary(r.Id, r.Slug, r.Title, r.Summary, ToRef(r.type), tags[r.Id],
                r.PublishedAt!.Value)).ToList(),
            query.Page, query.PageSize, total);
    }

    public async Task<KnowledgeDetail> GetPublishedAsync(string idOrSlug, CancellationToken ct)
    {
        var items = db.KnowledgeItems.AsNoTracking().Include(i => i.Aliases).Include(i => i.Specialties)
            .Where(i => i.ArchivedAt == null && i.CurrentPublishedVersionId != null);
        var item = Guid.TryParse(idOrSlug, out var id)
            ? await items.FirstOrDefaultAsync(i => i.Id == id, ct)
            : await items.FirstOrDefaultAsync(i => i.Slug == idOrSlug, ct);
        if (item is null) throw AppException.NotFound("Concept");

        var version = await db.KnowledgeVersions.AsNoTracking().FirstOrDefaultAsync(
            v => v.Id == item.CurrentPublishedVersionId && v.Status == VersionStatus.Published, ct)
            ?? throw AppException.NotFound("Concept");
        var type = await db.KnowledgeTypes.AsNoTracking().SingleAsync(t => t.Id == item.KnowledgeTypeId, ct);
        var tags = await TagsAsync([item], ct);
        var names = await users.GetDisplayNamesAsync([version.ApprovedBy!.Value], ct);

        return new KnowledgeDetail(item.Id, item.Slug, version.Title, version.Summary, ToRef(type), tags[item.Id],
            item.Aliases.Select(a => a.Alias).Order().ToList(),
            new PublishedVersionInfo(version.Id, version.VersionNumber, version.PublishedAt!.Value, version.ReviewDueAt,
                names.GetValueOrDefault(version.ApprovedBy.Value, "Unknown")),
            LessonContentProcessor.Parse(version.Content),
            await citations.GetForVersionAsync(version.Id, ct));
    }

    // ----- helpers -----

    private void EnsureMayChangeIdentity(KnowledgeItem item, KnowledgeVersion? open, Guid actor)
    {
        if (user.IsAdmin()) return;

        // Name, aliases and classification are visible to learners, so after publication, or while a version is
        // being reviewed, only a reviewer may change them.
        var stillDrafting = item.CurrentPublishedVersionId is null && open is { Status: VersionStatus.Draft };
        if (stillDrafting && item.CreatedBy == actor) return;
        if (!stillDrafting && user.IsMedicalReviewer) return;
        throw AppException.Forbidden("You cannot change the identity of this concept at its current stage.");
    }

    private async Task ApplyIdentityAsync(KnowledgeItem item, IKnowledgeIdentityRequest request, bool isNew, CancellationToken ct)
    {
        var type = await db.KnowledgeTypes.FirstOrDefaultAsync(t => t.Id == request.TypeId, ct)
            ?? throw AppException.Invalid("typeId", "The knowledge type was not found.");
        if (!type.IsActive && (isNew || item.KnowledgeTypeId != type.Id))
        {
            throw AppException.Invalid("typeId", "This knowledge type is no longer in use.");
        }

        var name = request.Name.Trim();
        var normalized = TextNormalizer.Normalize(name);
        if (await db.KnowledgeItems.AnyAsync(i => i.Id != item.Id && i.ArchivedAt == null
                && i.KnowledgeTypeId == type.Id && i.NormalizedName == normalized, ct))
        {
            throw AppException.Conflict("duplicate_concept", "A concept of this type already has this name.");
        }

        var specialtyIds = request.SpecialtyIds?.Distinct().ToList() ?? [];
        if ((await specialties.FindAsync(specialtyIds, ct)).Count != specialtyIds.Count)
        {
            throw AppException.Invalid("specialtyIds", "A selected specialty was not found.");
        }

        item.KnowledgeTypeId = type.Id;
        item.CanonicalName = name;
        item.NormalizedName = normalized;
        if (!string.IsNullOrEmpty(request.Slug) && request.Slug != item.Slug)
        {
            if (await db.KnowledgeItems.AnyAsync(i => i.Id != item.Id && i.Slug == request.Slug, ct))
            {
                throw AppException.Conflict("duplicate_slug", "This address is already used.");
            }
            item.Slug = request.Slug;
        }
        else if (isNew)
        {
            item.Slug = await NextFreeSlugAsync(TextNormalizer.Slugify(name, 110), ct);
        }

        var aliases = (request.Aliases ?? []).Select(a => a.Trim())
            .Select(a => (Alias: a, Normalized: TextNormalizer.Normalize(a)))
            .Where(a => a.Normalized != normalized)
            .DistinctBy(a => a.Normalized).ToList();

        // Reconcile in place so unchanged rows keep their ids and unique indexes are not tripped.
        foreach (var removed in item.Aliases.Where(a => aliases.All(n => n.Normalized != a.NormalizedAlias)).ToList())
        {
            item.Aliases.Remove(removed);
            db.KnowledgeAliases.Remove(removed);
        }
        foreach (var (alias, normalizedAlias) in aliases)
        {
            if (item.Aliases.FirstOrDefault(a => a.NormalizedAlias == normalizedAlias) is { } existing)
            {
                existing.Alias = alias;
                continue;
            }
            var added = new KnowledgeAlias { KnowledgeItemId = item.Id, Alias = alias, NormalizedAlias = normalizedAlias };
            item.Aliases.Add(added);
            db.KnowledgeAliases.Add(added);
        }

        var primary = request.PrimarySpecialtyId;
        foreach (var removed in item.Specialties.Where(s => !specialtyIds.Contains(s.SpecialtyId)).ToList())
        {
            item.Specialties.Remove(removed);
            db.KnowledgeSpecialties.Remove(removed);
        }
        // Clear the old primary first: only one row per concept may hold the flag at any moment.
        foreach (var link in item.Specialties.Where(s => s.IsPrimary && s.SpecialtyId != primary)) link.IsPrimary = false;
        if (!isNew) await db.SaveChangesAsync(ct);
        foreach (var specialtyId in specialtyIds)
        {
            if (item.Specialties.FirstOrDefault(s => s.SpecialtyId == specialtyId) is { } existing)
            {
                existing.IsPrimary = specialtyId == primary;
                continue;
            }
            var added = new KnowledgeSpecialty
            {
                KnowledgeItemId = item.Id, SpecialtyId = specialtyId, IsPrimary = specialtyId == primary,
            };
            item.Specialties.Add(added);
            db.KnowledgeSpecialties.Add(added);
        }
    }

    private async Task<string> NextFreeSlugAsync(string slug, CancellationToken ct)
    {
        var taken = await db.KnowledgeItems.Where(i => i.Slug == slug || i.Slug.StartsWith(slug + "-"))
            .Select(i => i.Slug).ToListAsync(ct);
        var candidate = slug;
        for (var n = 2; taken.Contains(candidate) || candidate is "manage" or "duplicates"; n++) candidate = $"{slug}-{n}";
        return candidate;
    }

    private async Task<KnowledgeItem> LoadAsync(Guid id, CancellationToken ct) =>
        await db.KnowledgeItems.Include(i => i.Aliases).Include(i => i.Specialties).FirstOrDefaultAsync(i => i.Id == id, ct)
        ?? throw AppException.NotFound("Concept");

    /// <summary>Specialty tags per concept, leaving out archived specialties.</summary>
    private async Task<Dictionary<Guid, IReadOnlyList<SpecialtyTag>>> TagsAsync(IReadOnlyCollection<KnowledgeItem> items,
        CancellationToken ct)
    {
        var found = await specialties.FindAsync(items.SelectMany(i => i.Specialties).Select(s => s.SpecialtyId), ct);
        return items.ToDictionary(i => i.Id, i => (IReadOnlyList<SpecialtyTag>)i.Specialties
            .Where(s => found.ContainsKey(s.SpecialtyId))
            .Select(s => new SpecialtyTag(s.SpecialtyId, found[s.SpecialtyId].Name, found[s.SpecialtyId].Slug, s.IsPrimary))
            .OrderByDescending(t => t.IsPrimary).ThenBy(t => t.Name).ToList());
    }

    private static void Apply(KnowledgeType type, KnowledgeTypeRequest request)
    {
        type.Name = request.Name.Trim();
        type.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
        type.ColorToken = request.ColorToken;
        type.Icon = request.Icon;
        type.IsActive = request.IsActive;
    }

    private static KnowledgeTypeDto ToDto(KnowledgeType t) =>
        new(t.Id, t.Code, t.Name, t.Description, t.ColorToken, t.Icon, t.IsActive, t.Version);

    private static TypeRef ToRef(KnowledgeType t) => new(t.Id, t.Code, t.Name);
}

internal static class KnowledgeMapping
{
    public static VersionSummary Summary(KnowledgeVersion v, IReadOnlyDictionary<Guid, string> names) => new(
        v.Id, v.VersionNumber, v.Status, v.Title, v.ChangeNote, v.CreatedBy,
        names.GetValueOrDefault(v.CreatedBy, "Unknown"), v.SubmittedAt, v.PublishedAt, v.UpdatedAt);
}
