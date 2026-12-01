using MedGraph.Modules.Administration.Contracts;
using MedGraph.Modules.Identity.Contracts;
using MedGraph.Modules.Knowledge.Contracts;
using MedGraph.Modules.KnowledgeGraph.Domain;
using MedGraph.Modules.References.Contracts;
using MedGraph.Shared;
using Microsoft.EntityFrameworkCore;

namespace MedGraph.Modules.KnowledgeGraph.Application;

public enum RelationAction { Submit, Withdraw, Claim, Approve, RequestChanges, Reject, Publish, Reopen }

public class RelationService(
    IKnowledgeGraphDbContext db,
    IGraphNodes nodes,
    ICitationService citations,
    IReviewLog reviews,
    IUserDirectory users,
    ITransactionRunner transactions,
    IAuditWriter audit,
    ICurrentUser user,
    TimeProvider clock)
{
    // ----- relation types -----

    public async Task<IReadOnlyList<RelationTypeDto>> ListTypesAsync(CancellationToken ct) =>
        (await db.RelationTypes.AsNoTracking().OrderBy(t => t.Code).ToListAsync(ct)).Select(ToDto).ToList();

    public async Task<RelationTypeDto> CreateTypeAsync(RelationTypeRequest request, CancellationToken ct)
    {
        if (await db.RelationTypes.AnyAsync(t => t.Code == request.Code, ct))
        {
            throw AppException.Conflict("duplicate_type", "A relationship type with this code already exists.");
        }
        var type = new RelationType { Code = request.Code };
        await ApplyTypeAsync(type, request, ct);
        db.RelationTypes.Add(type);
        audit.Record("relation_type.created", "relation_type", type.Id, new { type.Code });
        await db.SaveChangesAsync(ct);
        return ToDto(type);
    }

    public async Task<RelationTypeDto> UpdateTypeAsync(Guid id, RelationTypeRequest request, uint version, CancellationToken ct)
    {
        var type = await db.RelationTypes.FirstOrDefaultAsync(t => t.Id == id, ct)
            ?? throw AppException.NotFound("Relationship type");
        Concurrency.Ensure(type, version);
        if (type.Code != request.Code) throw AppException.Rule("code_immutable", "The code cannot be changed.");

        var structural = type.IsSymmetric != request.IsSymmetric || type.CanonicalTypeId != request.CanonicalTypeId;
        if (structural && await db.KnowledgeRelations.AnyAsync(r => r.RelationTypeId == id, ct))
        {
            throw AppException.Rule("type_in_use", "Direction rules cannot change while relationships use this type.");
        }
        await ApplyTypeAsync(type, request, ct);
        audit.Record("relation_type.updated", "relation_type", type.Id, new { type.Code, type.IsActive });
        await db.SaveChangesAsync(ct);
        return ToDto(type);
    }

    // ----- relationships -----

    public async Task<PagedResult<RelationRow>> ListAsync(RelationListQuery query, CancellationToken ct)
    {
        IQueryable<KnowledgeRelation> source = db.KnowledgeRelations.AsNoTracking();
        if (query.ItemId is { } item) source = source.Where(r => r.SourceItemId == item || r.TargetItemId == item);
        if (query.TypeId is { } type) source = source.Where(r => r.RelationTypeId == type);
        if (query.Status is { } status) source = source.Where(r => r.Status == status);
        var live = nodes.VisibleIds(includeUnpublished: true);
        source = source.Where(r => live.Contains(r.SourceItemId) && live.Contains(r.TargetItemId));

        var total = await source.CountAsync(ct);
        var page = await source.OrderByDescending(r => r.UpdatedAt).ThenBy(r => r.Id)
            .Skip(query.Skip).Take(query.PageSize).ToListAsync(ct);
        return new PagedResult<RelationRow>(await RowsAsync(page, ct), query.Page, query.PageSize, total);
    }

    public async Task<Versioned<RelationDto>> GetAsync(Guid id, CancellationToken ct)
    {
        var relation = await db.KnowledgeRelations.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct)
            ?? throw AppException.NotFound("Relationship");
        var row = (await RowsAsync([relation], ct)).SingleOrDefault() ?? throw AppException.NotFound("Relationship");
        var links = await db.RelationReferences.AsNoTracking().Where(x => x.KnowledgeRelationId == id)
            .OrderBy(x => x.Id).ToListAsync(ct);
        var sources = await citations.GetSourcesAsync(links.Select(l => l.ReferenceSourceId).Distinct().ToList(), ct);
        var history = await reviews.ListAsync(ReviewTargetKind.Relation, id, ct);
        var names = await users.GetDisplayNamesAsync(history.Select(h => h.ReviewerId), ct);

        var replacedRow = relation.ReplacesRelationId is { } oldId
            ? (await RowsAsync(await db.KnowledgeRelations.AsNoTracking().Where(r => r.Id == oldId).ToListAsync(ct), ct)).SingleOrDefault()
            : null;
        var dto = new RelationDto(row, relation.EvidenceNote, relation.ReplacesRelationId, replacedRow,
            links.Where(l => sources.ContainsKey(l.ReferenceSourceId))
                .Select(l => sources[l.ReferenceSourceId] with { Locator = l.Locator, Note = l.Note }).ToList(),
            history.Select(h => new RelationReview(h.Decision, h.Comment,
                names.GetValueOrDefault(h.ReviewerId, "Unknown"), h.At)).ToList(),
            user.IsMedicalReviewer && !relation.ContributorIds.Contains(user.RequireUserId()));
        return new(dto, relation.Version);
    }

    public async Task<Versioned<RelationDto>> CreateAsync(RelationRequest request, CancellationToken ct)
    {
        var author = user.RequireUserId();
        var id = await transactions.RunAsync(async token =>
        {
            var relation = new KnowledgeRelation { CreatedBy = author, ContributorIds = [author] };
            await ApplyAsync(relation, request, token);
            db.KnowledgeRelations.Add(relation);
            audit.Record("relation.created", "relation", relation.Id);
            await db.SaveChangesAsync(token);
            await SetReferencesAsync(relation.Id, request.References ?? [], token);
            return relation.Id;
        }, ct);
        return await GetAsync(id, ct);
    }

    public async Task<Versioned<RelationDto>> UpdateAsync(Guid id, RelationRequest request, uint version, CancellationToken ct)
    {
        await transactions.RunAsync(async token =>
        {
            var relation = await LoadAsync(id, version, token);
            EnsureOwnerOrAdmin(relation);
            relation.AddContributor(user.RequireUserId());
            await ApplyAsync(relation, request, token);
            relation.UpdatedAt = clock.GetUtcNow();
            audit.Record("relation.updated", "relation", relation.Id);
            await db.SaveChangesAsync(token);
            await SetReferencesAsync(relation.Id, request.References ?? [], token);
            return true;
        }, ct);
        return await GetAsync(id, ct);
    }

    /// <summary>Drafts are deleted; a published relationship is retired so its history remains.</summary>
    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var relation = await db.KnowledgeRelations.FirstOrDefaultAsync(r => r.Id == id, ct)
            ?? throw AppException.NotFound("Relationship");
        if (relation.Status == RelationStatus.Published)
        {
            if (!user.IsAdmin()) throw AppException.Forbidden("Only an administrator can retire a published relationship.");
            relation.Retire();
            reviews.Record(ReviewTargetKind.Relation, id, user.RequireUserId(), ReviewStep.Retired);
            audit.Record("relation.retired", "relation", id);
        }
        else
        {
            EnsureOwnerOrAdmin(relation);
            relation.EnsureEditable();
            if ((await reviews.ListAsync(ReviewTargetKind.Relation, id, ct)).Count > 0)
            {
                throw AppException.Conflict("has_review_history", "A reviewed draft is kept for the record.");
            }
            db.KnowledgeRelations.Remove(relation);
            audit.Record("relation.deleted", "relation", id);
        }
        await db.SaveChangesAsync(ct);
    }

    public async Task<Versioned<RelationDto>> ActAsync(Guid id, RelationAction action, string? comment, uint version,
        CancellationToken ct)
    {
        var actor = user.RequireUserId();
        await transactions.RunAsync(async token =>
        {
            var relation = await LoadAsync(id, version, token);
            ReviewStep? step = null;
            var now = clock.GetUtcNow();
            switch (action)
            {
                case RelationAction.Submit:
                    EnsureOwnerOrAdmin(relation);
                    relation.Submit(now);
                    break;
                case RelationAction.Withdraw:
                    EnsureOwnerOrAdmin(relation);
                    relation.Withdraw();
                    break;
                case RelationAction.Claim:
                    relation.Claim(actor);
                    step = ReviewStep.Claimed;
                    break;
                case RelationAction.Approve:
                    relation.Approve(actor, now);
                    await EnsureCitedAsync(relation.Id, token);
                    step = ReviewStep.Approved;
                    break;
                case RelationAction.RequestChanges:
                    comment = ReviewRules.RequireComment(comment);
                    relation.RequestChanges(actor);
                    step = ReviewStep.ChangesRequested;
                    break;
                case RelationAction.Reject:
                    comment = ReviewRules.RequireComment(comment);
                    relation.Reject(actor);
                    step = ReviewStep.Rejected;
                    break;
                case RelationAction.Reopen:
                    relation.Reopen();
                    step = ReviewStep.Reopened;
                    break;
                case RelationAction.Publish:
                    await PublishAsync(relation, actor, now, token);
                    step = ReviewStep.Published;
                    break;
            }
            if (step is { } s) reviews.Record(ReviewTargetKind.Relation, id, actor, s, comment);
            audit.Record($"relation.{action.ToString().ToLowerInvariant()}", "relation", id);
            await db.SaveChangesAsync(token);
            return true;
        }, ct);
        return await GetAsync(id, ct);
    }

    private async Task PublishAsync(KnowledgeRelation relation, Guid actor, DateTimeOffset now, CancellationToken ct)
    {
        relation.EnsurePublishable();
        await EnsureCitedAsync(relation.Id, ct);
        var ends = new[] { relation.SourceItemId, relation.TargetItemId };
        if (await nodes.VisibleIds(false).CountAsync(i => ends.Contains(i), ct) != 2)
        {
            throw AppException.Rule("endpoint_not_published", "Both concepts must be published first.");
        }
        if (relation.ReplacesRelationId is { } replacedId)
        {
            var replaced = await db.KnowledgeRelations.SingleAsync(r => r.Id == replacedId, ct);
            if (replaced.Status == RelationStatus.Published)
            {
                replaced.Retire();
                reviews.Record(ReviewTargetKind.Relation, replacedId, actor, ReviewStep.Retired);
                // Saved first so the replacement does not collide with the uniqueness rule.
                await db.SaveChangesAsync(ct);
            }
        }
        relation.Publish(now);
    }

    private async Task ApplyAsync(KnowledgeRelation relation, RelationRequest request, CancellationToken ct)
    {
        var type = await db.RelationTypes.FirstOrDefaultAsync(t => t.Id == request.RelationTypeId, ct)
            ?? throw AppException.Invalid("relationTypeId", "The relationship type was not found.");
        if (!type.IsActive) throw AppException.Invalid("relationTypeId", "This relationship type is no longer in use.");

        var (source, target) = (request.SourceItemId, request.TargetItemId);
        if (await nodes.VisibleIds(true).CountAsync(i => i == source || i == target, ct) != 2)
        {
            throw AppException.Invalid("targetItemId", "A concept was not found or is archived.");
        }

        // Store one canonical direction so that the same fact never becomes two edges.
        if (type.CanonicalTypeId is { } canonicalId)
        {
            type = await db.RelationTypes.SingleAsync(t => t.Id == canonicalId, ct);
            (source, target) = (target, source);
        }
        if (type.IsSymmetric && source.CompareTo(target) > 0) (source, target) = (target, source);

        if (request.ReplacesRelationId is { } replaces)
        {
            var replaced = await db.KnowledgeRelations.AsNoTracking()
                .FirstOrDefaultAsync(r => r.Id == replaces && r.Status == RelationStatus.Published, ct)
                ?? throw AppException.Invalid("replacesRelationId", "Only a published relationship can be replaced.");
            // Publishing retires the old statement, so the new one has to be about at least one of the same concepts.
            if (new[] { source, target }.Intersect([replaced.SourceItemId, replaced.TargetItemId]).Any() is false)
            {
                throw AppException.Invalid("replacesRelationId", "A correction must keep at least one of the two concepts.");
            }
        }

        var contextKey = TextNormalizer.Normalize(request.Context);
        if (await db.KnowledgeRelations.AnyAsync(r => r.Id != relation.Id && r.SourceItemId == source
                && r.TargetItemId == target && r.RelationTypeId == type.Id && r.ContextKey == contextKey
                && r.Status != RelationStatus.Rejected && r.Status != RelationStatus.Retired
                && r.Id != request.ReplacesRelationId, ct))
        {
            throw AppException.Conflict("duplicate_relation", "This relationship already exists.");
        }

        relation.SourceItemId = source;
        relation.TargetItemId = target;
        relation.RelationTypeId = type.Id;
        relation.Context = string.IsNullOrWhiteSpace(request.Context) ? null : request.Context.Trim();
        relation.ContextKey = contextKey;
        relation.Certainty = request.Certainty;
        relation.EvidenceNote = string.IsNullOrWhiteSpace(request.EvidenceNote) ? null : request.EvidenceNote.Trim();
        relation.ReplacesRelationId = request.ReplacesRelationId;
    }

    private async Task SetReferencesAsync(Guid relationId, IReadOnlyList<CitationInput> inputs, CancellationToken ct)
    {
        var ids = inputs.Select(i => i.ReferenceId).Distinct().ToList();
        if ((await citations.GetSourcesAsync(ids, ct)).Count != ids.Count)
        {
            throw AppException.Invalid("references", "A cited source was not found.");
        }
        if (inputs.Select(i => (i.ReferenceId, Locator: i.Locator?.Trim() ?? "")).Distinct().Count() != inputs.Count)
        {
            throw AppException.Invalid("references", "The same source and location is listed twice.");
        }
        db.RelationReferences.RemoveRange(
            await db.RelationReferences.Where(r => r.KnowledgeRelationId == relationId).ToListAsync(ct));
        await db.SaveChangesAsync(ct);
        db.RelationReferences.AddRange(inputs.Select(i => new RelationReference
        {
            KnowledgeRelationId = relationId,
            ReferenceSourceId = i.ReferenceId,
            Locator = string.IsNullOrWhiteSpace(i.Locator) ? null : i.Locator.Trim(),
            Note = string.IsNullOrWhiteSpace(i.Note) ? null : i.Note.Trim(),
        }));
        await db.SaveChangesAsync(ct);
    }

    private async Task EnsureCitedAsync(Guid relationId, CancellationToken ct)
    {
        var ids = await db.RelationReferences.Where(r => r.KnowledgeRelationId == relationId)
            .Select(r => r.ReferenceSourceId).Distinct().ToListAsync(ct);
        if ((await citations.GetSourcesAsync(ids, ct)).Count == 0)
        {
            throw AppException.Rule("reference_required", "At least one reference is required.");
        }
    }

    private async Task<IReadOnlyList<RelationRow>> RowsAsync(IReadOnlyList<KnowledgeRelation> relations, CancellationToken ct)
    {
        var ids = relations.SelectMany(r => new[] { r.SourceItemId, r.TargetItemId }).Distinct().ToList();
        var info = await nodes.GetAsync(ids, ct);
        var types = await db.RelationTypes.AsNoTracking().ToDictionaryAsync(t => t.Id, ct);
        NodeRef Ref(Guid id) => new(id, info[id].Slug, info[id].Label, info[id].TypeCode);
        return relations.Where(r => info.ContainsKey(r.SourceItemId) && info.ContainsKey(r.TargetItemId))
            .Select(r => new RelationRow(r.Id, Ref(r.SourceItemId), Ref(r.TargetItemId), r.RelationTypeId,
                types[r.RelationTypeId].Code, types[r.RelationTypeId].Label, r.Certainty, r.Context, r.Status,
                r.CreatedBy, r.UpdatedAt)).ToList();
    }

    private async Task ApplyTypeAsync(RelationType type, RelationTypeRequest request, CancellationToken ct)
    {
        if (request.CanonicalTypeId is { } canonical
            && (canonical == type.Id || request.IsSymmetric
                || !await db.RelationTypes.AnyAsync(t => t.Id == canonical && t.CanonicalTypeId == null && !t.IsSymmetric, ct)))
        {
            throw AppException.Invalid("canonicalTypeId", "Choose a different directed type that is stored as itself.");
        }
        type.Label = request.Label.Trim();
        type.InverseLabel = request.InverseLabel.Trim();
        type.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
        type.IsSymmetric = request.IsSymmetric;
        type.CanonicalTypeId = request.CanonicalTypeId;
        type.ColorToken = request.ColorToken;
        type.IsActive = request.IsActive;
    }

    private async Task<KnowledgeRelation> LoadAsync(Guid id, uint version, CancellationToken ct)
    {
        var relation = await db.KnowledgeRelations.FirstOrDefaultAsync(r => r.Id == id, ct)
            ?? throw AppException.NotFound("Relationship");
        Concurrency.Ensure(relation, version);
        return relation;
    }

    private void EnsureOwnerOrAdmin(KnowledgeRelation relation)
    {
        if (!user.IsAdmin() && relation.CreatedBy != user.RequireUserId())
        {
            throw AppException.Forbidden("Only the author of this draft or an administrator can change it.");
        }
    }

    private static RelationTypeDto ToDto(RelationType t) => new(t.Id, t.Code, t.Label, t.InverseLabel, t.Description,
        t.IsSymmetric, t.CanonicalTypeId, t.ColorToken, t.IsActive, t.Version);
}

/// <summary>Protects sources that relationships rely on.</summary>
public class RelationReferenceUsage(IKnowledgeGraphDbContext db) : IReferenceUsage
{
    public Task<bool> IsCitedAsync(Guid referenceId, CancellationToken ct) =>
        db.RelationReferences.AnyAsync(r => r.ReferenceSourceId == referenceId, ct);

    public Task<bool> IsVisibleToLearnersAsync(Guid referenceId, CancellationToken ct) =>
        db.RelationReferences.AnyAsync(r => r.ReferenceSourceId == referenceId
            && db.KnowledgeRelations.Any(k => k.Id == r.KnowledgeRelationId && k.Status == RelationStatus.Published), ct);
}
