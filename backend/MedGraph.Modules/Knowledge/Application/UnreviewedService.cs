using MedGraph.Modules.Administration.Contracts;
using MedGraph.Modules.Knowledge.Contracts;
using MedGraph.Modules.Knowledge.Domain;
using MedGraph.Modules.References.Contracts;
using MedGraph.Shared;
using Microsoft.EntityFrameworkCore;

namespace MedGraph.Modules.Knowledge.Application;

public record UnreviewedAccess(bool Enabled);

public record UnreviewedLessonRow(Guid Id, string Title, string Summary, string TypeName, DateTimeOffset SubmittedAt);

/// <summary>Deliberately without authors, change notes, review comments or a lesson version to track progress on.</summary>
public record UnreviewedLesson(Guid Id, string Title, string Summary, string TypeName, DateTimeOffset SubmittedAt,
    LessonContent Content, IReadOnlyList<Citation> References);

/// <summary>
/// Read-only access to lessons that are still waiting for medical review, switched on by an administrator.
/// It never publishes anything: only never-published lessons that are submitted or under review appear, and only
/// here, apart from the library, graph, quizzes and learning progress.
/// </summary>
public class UnreviewedService(
    IKnowledgeDbContext db,
    ICitationService citations,
    IAuditWriter audit,
    TimeProvider clock) : IUnreviewedContent
{
    public IQueryable<Guid> WaitingIds() => Waiting().Select(x => x.Item.Id);

    public async Task<UnreviewedAccess> GetAccessAsync(CancellationToken ct) =>
        new(await db.ContentSettings.AnyAsync(s => s.ShowUnreviewed, ct));

    public async Task<UnreviewedAccess> SetAccessAsync(UnreviewedAccess request, CancellationToken ct)
    {
        var settings = await db.ContentSettings.FirstOrDefaultAsync(s => s.Id == ContentSettings.SingletonId, ct);
        if (settings is null) db.ContentSettings.Add(settings = new ContentSettings { Id = ContentSettings.SingletonId });
        if (settings.ShowUnreviewed != request.Enabled)
        {
            settings.ShowUnreviewed = request.Enabled;
            settings.UpdatedAt = clock.GetUtcNow();
            audit.Record(request.Enabled ? "unreviewed_access.enabled" : "unreviewed_access.disabled",
                "content_settings", settings.Id);
            await db.SaveChangesAsync(ct);
        }
        return request;
    }

    public async Task<PagedResult<UnreviewedLessonRow>> ListAsync(PageQuery query, CancellationToken ct)
    {
        await EnsureEnabledAsync(ct);
        var source = Waiting();
        var total = await source.CountAsync(ct);
        var rows = await source.OrderBy(x => x.Version.Title).ThenBy(x => x.Version.Id)
            .Skip(query.Skip).Take(query.PageSize)
            .Select(x => new UnreviewedLessonRow(x.Item.Id, x.Version.Title, x.Version.Summary, x.Type.Name,
                x.Version.SubmittedAt!.Value))
            .ToListAsync(ct);
        return new PagedResult<UnreviewedLessonRow>(rows, query.Page, query.PageSize, total);
    }

    public async Task<UnreviewedLesson> GetAsync(Guid itemId, CancellationToken ct)
    {
        await EnsureEnabledAsync(ct);
        var row = await Waiting().Where(x => x.Item.Id == itemId).FirstOrDefaultAsync(ct)
            ?? throw AppException.NotFound("Lesson");
        return new UnreviewedLesson(row.Item.Id, row.Version.Title, row.Version.Summary, row.Type.Name,
            row.Version.SubmittedAt!.Value, LessonContentProcessor.Parse(row.Version.Content),
            await citations.GetForVersionAsync(row.Version.Id, ct));
    }

    private sealed class Row
    {
        public required KnowledgeItem Item { get; init; }
        public required KnowledgeVersion Version { get; init; }
        public required KnowledgeType Type { get; init; }
    }

    private IQueryable<Row> Waiting() =>
        from version in db.KnowledgeVersions.AsNoTracking()
        join item in db.KnowledgeItems on version.KnowledgeItemId equals item.Id
        join type in db.KnowledgeTypes on item.KnowledgeTypeId equals type.Id
        where item.ArchivedAt == null && item.CurrentPublishedVersionId == null
            && (version.Status == VersionStatus.Submitted || version.Status == VersionStatus.UnderReview)
        select new Row { Item = item, Version = version, Type = type };

    public async Task EnsureEnabledAsync(CancellationToken ct)
    {
        if (!(await GetAccessAsync(ct)).Enabled) throw AppException.NotFound("Unreviewed material");
    }
}
