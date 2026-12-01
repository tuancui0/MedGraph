using MedGraph.Modules.Administration.Contracts;
using MedGraph.Modules.Identity.Contracts;
using MedGraph.Modules.Knowledge.Contracts;
using MedGraph.Modules.Knowledge.Domain;
using MedGraph.Modules.References.Contracts;
using MedGraph.Shared;
using Microsoft.EntityFrameworkCore;

namespace MedGraph.Modules.Knowledge.Application;

/// <summary>Content versions and the review and publication workflow.</summary>
public class VersionService(
    IKnowledgeDbContext db,
    IKnowledgeLookup lookup,
    ICitationService citations,
    IUserDirectory users,
    ITransactionRunner transactions,
    IAuditWriter audit,
    ICurrentUser user,
    TimeProvider clock)
{
    public async Task<IReadOnlyList<VersionSummary>> ListAsync(Guid itemId, CancellationToken ct)
    {
        if (!await db.KnowledgeItems.AnyAsync(i => i.Id == itemId, ct)) throw AppException.NotFound("Concept");
        var versions = await db.KnowledgeVersions.AsNoTracking().Where(v => v.KnowledgeItemId == itemId)
            .OrderByDescending(v => v.VersionNumber).ToListAsync(ct);
        var names = await users.GetDisplayNamesAsync(versions.Select(v => v.CreatedBy), ct);
        return versions.Select(v => KnowledgeMapping.Summary(v, names)).ToList();
    }

    public async Task<Versioned<VersionDto>> GetAsync(Guid itemId, Guid versionId, CancellationToken ct)
    {
        var version = await db.KnowledgeVersions.AsNoTracking()
            .FirstOrDefaultAsync(v => v.Id == versionId && v.KnowledgeItemId == itemId, ct)
            ?? throw AppException.NotFound("Version");
        var reviews = await db.ContentReviews.AsNoTracking().Where(r => r.KnowledgeVersionId == versionId)
            .OrderBy(r => r.CreatedAt).ThenBy(r => r.Id).ToListAsync(ct);
        var people = reviews.Select(r => r.ReviewerId).ToList();
        if (version.ApprovedBy is { } approver) people.Add(approver);
        var names = await users.GetDisplayNamesAsync(people, ct);

        var dto = new VersionDto(version.Id, version.KnowledgeItemId, version.VersionNumber, version.Status,
            version.Title, version.Summary, LessonContentProcessor.Parse(version.Content), version.ChangeNote,
            version.Origin, version.CreatedBy, version.SubmittedAt,
            version.ApprovedBy is { } a ? names.GetValueOrDefault(a, "Unknown") : null,
            version.ApprovedAt, version.PublishedAt, version.ReviewDueAt,
            await citations.GetForVersionAsync(versionId, ct),
            reviews.Select(r => new ReviewDto(r.Decision, r.Comment,
                names.GetValueOrDefault(r.ReviewerId, "Unknown"), r.CreatedAt)).ToList());
        return new(dto, version.Version);
    }

    /// <summary>Starts a new draft from the published version, which stays visible to learners.</summary>
    public async Task<Versioned<VersionDto>> CreateDraftAsync(Guid itemId, CancellationToken ct)
    {
        var author = user.RequireUserId();
        var draftId = await transactions.RunAsync(async token =>
        {
            var item = await db.KnowledgeItems.FirstOrDefaultAsync(i => i.Id == itemId, token)
                ?? throw AppException.NotFound("Concept");
            item.EnsureNotArchived();

            var versions = db.KnowledgeVersions.Where(v => v.KnowledgeItemId == itemId);
            if (await versions.AnyAsync(v => v.Status == VersionStatus.Draft || v.Status == VersionStatus.Submitted
                    || v.Status == VersionStatus.UnderReview || v.Status == VersionStatus.Approved, token))
            {
                throw AppException.Conflict("version_open", "This concept already has a version in progress.");
            }

            // Continue from what learners see; if nothing was ever published, from the latest attempt.
            var source = item.CurrentPublishedVersionId is { } published
                ? await versions.AsNoTracking().SingleAsync(v => v.Id == published, token)
                : await versions.AsNoTracking().OrderByDescending(v => v.VersionNumber).FirstAsync(token);
            var number = await versions.MaxAsync(v => v.VersionNumber, token) + 1;

            var draft = KnowledgeVersion.NewDraft(itemId, number, author);
            draft.Title = source.Title;
            draft.Summary = source.Summary;
            draft.Content = source.Content;
            draft.ContentSchemaVersion = source.ContentSchemaVersion;
            draft.Origin = source.Origin;
            draft.SearchTitle = source.SearchTitle;
            draft.SearchSummary = source.SearchSummary;
            draft.SearchBody = source.SearchBody;
            // Text that was never published has had no independent approval, so its writers still count as authors.
            // Published text was approved already; inheriting its authors would in time leave nobody able to review.
            if (source.Id != item.CurrentPublishedVersionId)
            {
                foreach (var contributor in source.ContributorIds) draft.AddContributor(contributor);
            }
            db.KnowledgeVersions.Add(draft);
            await citations.CopyAsync(source.Id, draft.Id, token);
            audit.Record("knowledge.version_created", "knowledge", itemId, new { version = number });
            await db.SaveChangesAsync(token);
            return draft.Id;
        }, ct);

        return await GetAsync(itemId, draftId, ct);
    }

    public async Task<Versioned<VersionDto>> SaveAsync(Guid itemId, Guid versionId, SaveVersionRequest request,
        uint expected, CancellationToken ct)
    {
        var version = await LoadForEditAsync(itemId, versionId, expected, ct);
        var content = LessonContentProcessor.Process(request.Content ?? LessonContent.Empty);
        if ((await lookup.FindAsync(content.LinkedItemIds, ct)).Count != content.LinkedItemIds.Count)
        {
            throw AppException.Invalid("content.keyConcepts", "A linked concept was not found.");
        }

        version.Title = request.Title.Trim();
        version.Summary = request.Summary?.Trim() ?? "";
        version.Content = content.Json;
        version.ChangeNote = string.IsNullOrWhiteSpace(request.ChangeNote) ? null : request.ChangeNote.Trim();
        version.SearchTitle = TextNormalizer.Normalize(version.Title);
        version.SearchSummary = TextNormalizer.Normalize(version.Summary);
        version.SearchBody = TextNormalizer.Normalize(content.PlainText);
        version.AddContributor(user.RequireUserId());
        version.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        return await GetAsync(itemId, versionId, ct);
    }

    public async Task<Versioned<VersionDto>> SetReferencesAsync(Guid itemId, Guid versionId, SetReferencesRequest request,
        uint expected, CancellationToken ct)
    {
        await transactions.RunAsync(async token =>
        {
            var version = await LoadForEditAsync(itemId, versionId, expected, token);
            version.AddContributor(user.RequireUserId());
            // Touch the version so that its ETag changes along with its citations.
            version.UpdatedAt = clock.GetUtcNow();
            await db.SaveChangesAsync(token);
            await citations.SetForVersionAsync(versionId, request.References, token);
            await db.SaveChangesAsync(token);
            return true;
        }, ct);
        return await GetAsync(itemId, versionId, ct);
    }

    // ----- workflow -----

    public Task<Versioned<VersionDto>> SubmitAsync(Guid itemId, Guid versionId, uint expected, CancellationToken ct) =>
        TransitionAsync(itemId, versionId, expected, "submitted", null, async (version, _, token) =>
        {
            EnsureOwnerOrAdmin(version);
            await EnsureCompleteAsync(version, requireCitation: false, token);
            version.Submit(clock.GetUtcNow());
        }, ct);

    public Task<Versioned<VersionDto>> WithdrawAsync(Guid itemId, Guid versionId, uint expected, CancellationToken ct) =>
        TransitionAsync(itemId, versionId, expected, "withdrawn", null, (version, _, _) =>
        {
            EnsureOwnerOrAdmin(version);
            version.Withdraw();
            return Task.CompletedTask;
        }, ct);

    public Task<Versioned<VersionDto>> ClaimAsync(Guid itemId, Guid versionId, uint expected, CancellationToken ct) =>
        TransitionAsync(itemId, versionId, expected, "claimed", (ReviewDecision.Claimed, null), (version, actor, _) =>
        {
            version.Claim(actor);
            return Task.CompletedTask;
        }, ct);

    public Task<Versioned<VersionDto>> RequestChangesAsync(Guid itemId, Guid versionId, string? comment, uint expected,
        CancellationToken ct) =>
        TransitionAsync(itemId, versionId, expected, "changes_requested",
            (ReviewDecision.ChangesRequested, RequireComment(comment)), (version, actor, _) =>
            {
                version.RequestChanges(actor);
                return Task.CompletedTask;
            }, ct);

    public Task<Versioned<VersionDto>> RejectAsync(Guid itemId, Guid versionId, string? comment, uint expected,
        CancellationToken ct) =>
        TransitionAsync(itemId, versionId, expected, "rejected", (ReviewDecision.Rejected, RequireComment(comment)),
            (version, actor, _) =>
            {
                version.Reject(actor);
                return Task.CompletedTask;
            }, ct);

    public Task<Versioned<VersionDto>> ApproveAsync(Guid itemId, Guid versionId, string? comment, uint expected,
        CancellationToken ct) =>
        TransitionAsync(itemId, versionId, expected, "approved", (ReviewDecision.Approved, comment),
            async (version, actor, token) =>
            {
                version.Approve(actor, clock.GetUtcNow());
                await EnsureCompleteAsync(version, requireCitation: true, token);
            }, ct);

    public Task<Versioned<VersionDto>> ReopenAsync(Guid itemId, Guid versionId, string? comment, uint expected,
        CancellationToken ct) =>
        TransitionAsync(itemId, versionId, expected, "reopened", (ReviewDecision.Reopened, comment), (version, _, _) =>
        {
            version.Reopen();
            return Task.CompletedTask;
        }, ct);

    /// <summary>Publishes an approved version and retires the one it replaces, all or nothing.</summary>
    public async Task<Versioned<VersionDto>> PublishAsync(Guid itemId, Guid versionId, DateTimeOffset? reviewDueAt,
        uint expected, CancellationToken ct)
    {
        var actor = user.RequireUserId();
        await transactions.RunAsync(async token =>
        {
            var (item, version) = await LoadAsync(itemId, versionId, expected, token);
            version.EnsurePublishable();
            await EnsureCompleteAsync(version, requireCitation: true, token);

            if (item.CurrentPublishedVersionId is { } previousId)
            {
                var previous = await db.KnowledgeVersions.SingleAsync(v => v.Id == previousId, token);
                previous.Supersede();
                // Saved first: only one version of a concept may be published at any moment.
                await db.SaveChangesAsync(token);
            }

            version.Publish(actor, clock.GetUtcNow(), reviewDueAt);
            item.CurrentPublishedVersionId = version.Id;
            db.ContentReviews.Add(new ContentReview
            {
                KnowledgeVersionId = version.Id, ReviewerId = actor, Decision = ReviewDecision.Published,
            });
            audit.Record("knowledge.published", "knowledge", itemId, new { version = version.VersionNumber });
            await db.SaveChangesAsync(token);
            return true;
        }, ct);
        return await GetAsync(itemId, versionId, ct);
    }

    public async Task<PagedResult<ReviewQueueItem>> ReviewQueueAsync(PageQuery query, CancellationToken ct)
    {
        var reviewer = user.RequireUserId();
        var source =
            from version in db.KnowledgeVersions
            join item in db.KnowledgeItems on version.KnowledgeItemId equals item.Id
            where item.ArchivedAt == null
                && (version.Status == VersionStatus.Submitted || version.Status == VersionStatus.UnderReview)
                && !version.ContributorIds.Contains(reviewer)
            select version;

        var total = await source.CountAsync(ct);
        var rows = await source.OrderBy(v => v.SubmittedAt).ThenBy(v => v.Id).Skip(query.Skip).Take(query.PageSize)
            .Select(v => new ReviewQueueItem(v.KnowledgeItemId, v.Id, v.VersionNumber, v.Title, v.Status, v.SubmittedAt))
            .ToListAsync(ct);
        return new PagedResult<ReviewQueueItem>(rows, query.Page, query.PageSize, total);
    }

    // ----- helpers -----

    private async Task<Versioned<VersionDto>> TransitionAsync(Guid itemId, Guid versionId, uint expected, string action,
        (ReviewDecision Decision, string? Comment)? review,
        Func<KnowledgeVersion, Guid, CancellationToken, Task> apply, CancellationToken ct)
    {
        var actor = user.RequireUserId();
        var (_, version) = await LoadAsync(itemId, versionId, expected, ct);
        await apply(version, actor, ct);
        if (review is { } r)
        {
            db.ContentReviews.Add(new ContentReview
            {
                KnowledgeVersionId = version.Id,
                ReviewerId = actor,
                Decision = r.Decision,
                Comment = string.IsNullOrWhiteSpace(r.Comment) ? null : r.Comment.Trim(),
            });
        }
        audit.Record($"knowledge.version_{action}", "knowledge", itemId, new { version = version.VersionNumber });
        await db.SaveChangesAsync(ct);
        return await GetAsync(itemId, versionId, ct);
    }

    private async Task<(KnowledgeItem Item, KnowledgeVersion Version)> LoadAsync(Guid itemId, Guid versionId,
        uint expected, CancellationToken ct)
    {
        var item = await db.KnowledgeItems.FirstOrDefaultAsync(i => i.Id == itemId, ct)
            ?? throw AppException.NotFound("Concept");
        var version = await db.KnowledgeVersions
            .FirstOrDefaultAsync(v => v.Id == versionId && v.KnowledgeItemId == itemId, ct)
            ?? throw AppException.NotFound("Version");
        item.EnsureNotArchived();
        Concurrency.Ensure(version, expected);
        return (item, version);
    }

    private async Task<KnowledgeVersion> LoadForEditAsync(Guid itemId, Guid versionId, uint expected, CancellationToken ct)
    {
        var (_, version) = await LoadAsync(itemId, versionId, expected, ct);
        EnsureOwnerOrAdmin(version);
        version.EnsureEditable();
        return version;
    }

    private void EnsureOwnerOrAdmin(KnowledgeVersion version)
    {
        if (!user.IsAdmin() && version.CreatedBy != user.RequireUserId())
        {
            throw AppException.Forbidden("Only the author of this draft or an administrator can change it.");
        }
    }

    private async Task EnsureCompleteAsync(KnowledgeVersion version, bool requireCitation, CancellationToken ct)
    {
        var content = LessonContentProcessor.Process(LessonContentProcessor.Parse(version.Content));
        if (string.IsNullOrWhiteSpace(version.Summary) || !content.HasMainTheory)
        {
            throw AppException.Rule("content_incomplete", "A summary and main theory are required.");
        }
        if (requireCitation && !await citations.HasCitationAsync(version.Id, ct))
        {
            throw AppException.Rule("reference_required", "At least one reference is required.");
        }
    }

    private static string RequireComment(string? comment) =>
        string.IsNullOrWhiteSpace(comment)
            ? throw AppException.Invalid("comment", "Explain your decision to the author.")
            : comment;
}
