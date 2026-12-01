using FluentValidation;
using MedGraph.Modules.Assessment.Contracts;
using MedGraph.Modules.Knowledge.Contracts;
using MedGraph.Modules.Learning.Contracts;
using MedGraph.Modules.Learning.Domain;
using MedGraph.Modules.Specialties.Contracts;
using MedGraph.Shared;
using Microsoft.EntityFrameworkCore;

namespace MedGraph.Modules.Learning.Application;

public interface ILearningDbContext
{
    DbSet<LearningProgress> LearningProgress { get; }
    DbSet<LearningActivity> LearningActivities { get; }
    DbSet<Bookmark> Bookmarks { get; }
    DbSet<Note> Notes { get; }
    DbSet<Highlight> Highlights { get; }
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}

public record LessonRef(Guid Id, string Slug, string Title);

public record ViewerState(bool IsBookmarked, string Progress, bool UpdatedSinceCompletion);

public record LessonProgress(LessonRef Lesson, ProgressStatus Status, DateTimeOffset LastViewedAt,
    DateTimeOffset? CompletedAt, bool UpdatedSinceCompletion);

public record ReviewItem(LessonRef Lesson, decimal Awarded, int Possible, int Percent, int Questions,
    DateTimeOffset LastAnsweredAt);

public record Dashboard(int CompletedLessons, int InProgressLessons, int PublishedLessons, int Bookmarks,
    IReadOnlyList<LessonProgress> ContinueLearning, IReadOnlyList<AttemptSummary> RecentAttempts,
    IReadOnlyList<ReviewItem> NeedsReview, int ReviewThresholdPercent);

public record TopicProgress(Guid Id, string Name, string ChapterName, int Completed, int Total);

public record SpecialtyProgress(Guid Id, string Name, int Completed, int Total, IReadOnlyList<TopicProgress> Topics);

public record HistoryEntry(Guid Id, ActivityType Type, LessonRef? Lesson, Guid? QuizAttemptId, DateTimeOffset OccurredAt);

public record BookmarkDto(LessonRef Lesson, DateTimeOffset CreatedAt);

public record NoteDto(Guid Id, Guid KnowledgeItemId, LessonRef? Lesson, string Body, DateTimeOffset UpdatedAt);
public record CreateNoteRequest(Guid KnowledgeItemId, string Body);
public record UpdateNoteRequest(string Body);

public record HighlightDto(Guid Id, Guid KnowledgeVersionId, string Field, Guid BlockId, int StartOffset, int EndOffset,
    string QuotedText, string Color, string? Comment, bool IsCurrentVersion);

public record CreateHighlightRequest(Guid KnowledgeItemId, Guid KnowledgeVersionId, string Field, Guid BlockId,
    int StartOffset, int EndOffset, string QuotedText, string Color, string? Comment);

public record UpdateHighlightRequest(string Color, string? Comment);

public class NoteQuery : PageQuery
{
    public Guid? KnowledgeItemId { get; set; }
}

public class CreateNoteRequestValidator : AbstractValidator<CreateNoteRequest>
{
    public CreateNoteRequestValidator()
    {
        RuleFor(x => x.KnowledgeItemId).NotEmpty();
        RuleFor(x => x.Body).NotEmpty().MaximumLength(10_000);
    }
}

public class UpdateNoteRequestValidator : AbstractValidator<UpdateNoteRequest>
{
    public UpdateNoteRequestValidator() => RuleFor(x => x.Body).NotEmpty().MaximumLength(10_000);
}

public class CreateHighlightRequestValidator : AbstractValidator<CreateHighlightRequest>
{
    public static readonly string[] Colors = ["yellow", "green", "blue", "pink"];

    public CreateHighlightRequestValidator()
    {
        RuleFor(x => x.KnowledgeItemId).NotEmpty();
        RuleFor(x => x.KnowledgeVersionId).NotEmpty();
        RuleFor(x => x.Field).Must(f => f is "introduction" or "mainTheory").WithMessage("Unknown section.");
        RuleFor(x => x.BlockId).NotEmpty();
        RuleFor(x => x.StartOffset).GreaterThanOrEqualTo(0);
        RuleFor(x => x.EndOffset).GreaterThan(x => x.StartOffset).LessThanOrEqualTo(1_000_000);
        RuleFor(x => x.QuotedText).NotEmpty().MaximumLength(2000);
        RuleFor(x => x.Color).Must(c => Colors.Contains(c)).WithMessage($"Use one of: {string.Join(", ", Colors)}.");
        RuleFor(x => x.Comment).MaximumLength(1000);
    }
}

public class UpdateHighlightRequestValidator : AbstractValidator<UpdateHighlightRequest>
{
    public UpdateHighlightRequestValidator()
    {
        RuleFor(x => x.Color).Must(c => CreateHighlightRequestValidator.Colors.Contains(c)).WithMessage("Unknown colour.");
        RuleFor(x => x.Comment).MaximumLength(1000);
    }
}

public class LearningRecorder(ILearningDbContext db, TimeProvider clock) : ILearningRecorder
{
    public void QuizSubmitted(Guid userId, Guid attemptId) => db.LearningActivities.Add(new LearningActivity
    {
        UserId = userId, Type = ActivityType.QuizSubmitted, QuizAttemptId = attemptId, OccurredAt = clock.GetUtcNow(),
    });
}

/// <summary>
/// A student's own study data. Completion is what the student declares; mastery signals come only from quiz
/// answers, never from time spent or pages opened.
/// </summary>
public class LearningService(
    ILearningDbContext db,
    IKnowledgeLookup knowledge,
    IPublishedCatalogue catalogue,
    ITaxonomyOutline taxonomy,
    IAssessmentResults assessment,
    ITransactionRunner transactions,
    ICurrentUser user,
    TimeProvider clock)
{
    public const int ReviewThresholdPercent = 70;

    private Guid Me => user.RequireUserId();

    public async Task<ViewerState> StateAsync(Guid itemId, CancellationToken ct)
    {
        var published = await RequirePublishedAsync(itemId, ct);
        var me = Me;
        var progress = await db.LearningProgress.AsNoTracking()
            .FirstOrDefaultAsync(p => p.UserId == me && p.KnowledgeItemId == itemId, ct);
        var bookmarked = await db.Bookmarks.AnyAsync(b => b.UserId == me && b.KnowledgeItemId == itemId, ct);
        return new ViewerState(bookmarked,
            progress is null ? "NotStarted" : progress.Status.ToString(),
            progress?.Status == ProgressStatus.Completed && progress.CompletedVersionId != published);
    }

    public Task<ViewerState> RecordViewAsync(Guid itemId, CancellationToken ct) =>
        transactions.RetryOnDuplicateAsync(token => ViewAsync(itemId, token), ct);

    private async Task<ViewerState> ViewAsync(Guid itemId, CancellationToken ct)
    {
        await RequirePublishedAsync(itemId, ct);
        var now = clock.GetUtcNow();
        var progress = await ProgressAsync(itemId, now, ct);
        // One history entry per lesson per hour keeps the log readable.
        if (db.LearningActivities.Where(a => a.UserId == progress.UserId && a.KnowledgeItemId == itemId
                && a.Type == ActivityType.LessonViewed && a.OccurredAt > now.AddHours(-1)) is var recent
            && !await recent.AnyAsync(ct))
        {
            Log(ActivityType.LessonViewed, itemId, now);
        }
        progress.LastViewedAt = now;
        await db.SaveChangesAsync(ct);
        return await StateAsync(itemId, ct);
    }

    public Task<ViewerState> SetCompletionAsync(Guid itemId, bool completed, CancellationToken ct) =>
        transactions.RetryOnDuplicateAsync(token => CompletionAsync(itemId, completed, token), ct);

    private async Task<ViewerState> CompletionAsync(Guid itemId, bool completed, CancellationToken ct)
    {
        var published = await RequirePublishedAsync(itemId, ct);
        var now = clock.GetUtcNow();
        var progress = await ProgressAsync(itemId, now, ct);
        var changed = completed
            ? progress.Status != ProgressStatus.Completed || progress.CompletedVersionId != published
            : progress.Status == ProgressStatus.Completed;
        if (changed)
        {
            progress.Status = completed ? ProgressStatus.Completed : ProgressStatus.InProgress;
            progress.CompletedAt = completed ? now : null;
            progress.CompletedVersionId = completed ? published : null;
            Log(completed ? ActivityType.LessonCompleted : ActivityType.LessonReopened, itemId, now);
        }
        await db.SaveChangesAsync(ct);
        return await StateAsync(itemId, ct);
    }

    public async Task<Dashboard> DashboardAsync(CancellationToken ct)
    {
        var me = Me;
        var published = await catalogue.PublishedVersionsAsync(ct);
        var progress = await db.LearningProgress.AsNoTracking().Where(p => p.UserId == me)
            .OrderByDescending(p => p.LastViewedAt).ToListAsync(ct);
        var visible = progress.Where(p => published.ContainsKey(p.KnowledgeItemId)).ToList();

        var next = visible.Where(p => p.Status == ProgressStatus.InProgress
            || p.CompletedVersionId != published[p.KnowledgeItemId]).Take(5).ToList();
        var lessons = await LessonsAsync(next.Select(p => p.KnowledgeItemId), ct);

        return new Dashboard(
            visible.Count(p => p.Status == ProgressStatus.Completed),
            visible.Count(p => p.Status == ProgressStatus.InProgress),
            published.Count,
            await db.Bookmarks.CountAsync(b => b.UserId == me, ct),
            next.Where(p => lessons.ContainsKey(p.KnowledgeItemId)).Select(p => new LessonProgress(
                lessons[p.KnowledgeItemId], p.Status, p.LastViewedAt, p.CompletedAt,
                p.Status == ProgressStatus.Completed)).ToList(),
            await assessment.RecentAsync(me, 5, ct),
            (await ReviewItemsAsync(ct)).Take(5).ToList(),
            ReviewThresholdPercent);
    }

    public async Task<IReadOnlyList<ReviewItem>> ReviewItemsAsync(CancellationToken ct)
    {
        var weak = (await assessment.LatestItemScoresAsync(Me, ct))
            .Where(s => s.Possible > 0 && s.Awarded * 100 < (decimal)ReviewThresholdPercent * s.Possible).ToList();
        var lessons = await LessonsAsync(weak.Select(w => w.KnowledgeItemId), ct);
        return weak.Where(w => lessons.ContainsKey(w.KnowledgeItemId))
            .Select(w => new ReviewItem(lessons[w.KnowledgeItemId], w.Awarded, w.Possible,
                (int)Math.Floor(w.Awarded * 100 / w.Possible), w.Questions, w.LastAnsweredAt))
            .OrderBy(r => r.Percent).ThenByDescending(r => r.LastAnsweredAt).ToList();
    }

    public async Task<IReadOnlyList<SpecialtyProgress>> ProgressBySpecialtyAsync(CancellationToken ct)
    {
        var me = Me;
        var published = await catalogue.PublishedVersionsAsync(ct);
        var done = (await db.LearningProgress.Where(p => p.UserId == me && p.Status == ProgressStatus.Completed)
            .Select(p => p.KnowledgeItemId).ToListAsync(ct)).ToHashSet();

        return (await taxonomy.TopicsAsync(ct))
            .Select(t => new
            {
                t,
                Items = t.KnowledgeItemIds.Where(published.ContainsKey).ToList(),
            })
            .Where(x => x.Items.Count > 0)
            .GroupBy(x => (x.t.SpecialtyId, x.t.SpecialtyName))
            .Select(g => new SpecialtyProgress(g.Key.SpecialtyId, g.Key.SpecialtyName,
                // A lesson listed in several topics counts once for the specialty.
                g.SelectMany(x => x.Items).Distinct().Count(done.Contains),
                g.SelectMany(x => x.Items).Distinct().Count(),
                g.Select(x => new TopicProgress(x.t.TopicId, x.t.TopicName, x.t.ChapterName,
                    x.Items.Count(done.Contains), x.Items.Count)).ToList()))
            .OrderBy(s => s.Name).ToList();
    }

    public async Task<PagedResult<HistoryEntry>> HistoryAsync(PageQuery query, CancellationToken ct)
    {
        var me = Me;
        var mine = db.LearningActivities.Where(a => a.UserId == me);
        var total = await mine.CountAsync(ct);
        var rows = await mine.OrderByDescending(a => a.OccurredAt).ThenByDescending(a => a.Id)
            .Skip(query.Skip).Take(query.PageSize).AsNoTracking().ToListAsync(ct);
        var lessons = await LessonsAsync(rows.Where(r => r.KnowledgeItemId != null).Select(r => r.KnowledgeItemId!.Value), ct);
        return new PagedResult<HistoryEntry>(rows.Select(r => new HistoryEntry(r.Id, r.Type,
            r.KnowledgeItemId is { } k ? lessons.GetValueOrDefault(k) : null, r.QuizAttemptId, r.OccurredAt)).ToList(),
            query.Page, query.PageSize, total);
    }

    // ----- bookmarks -----

    public async Task<PagedResult<BookmarkDto>> BookmarksAsync(PageQuery query, CancellationToken ct)
    {
        var me = Me;
        var published = catalogue.PublishedIds();
        var mine = db.Bookmarks.Where(b => b.UserId == me && published.Contains(b.KnowledgeItemId));
        var total = await mine.CountAsync(ct);
        var rows = await mine.OrderByDescending(b => b.CreatedAt).ThenBy(b => b.Id)
            .Skip(query.Skip).Take(query.PageSize).AsNoTracking().ToListAsync(ct);
        var lessons = await LessonsAsync(rows.Select(r => r.KnowledgeItemId), ct);
        return new PagedResult<BookmarkDto>(
            rows.Select(r => new BookmarkDto(lessons[r.KnowledgeItemId], r.CreatedAt)).ToList(),
            query.Page, query.PageSize, total);
    }

    public async Task SetBookmarkAsync(Guid itemId, bool bookmarked, CancellationToken ct)
    {
        var me = Me;
        if (!bookmarked)
        {
            // Deleting in one statement succeeds whether or not another request got there first.
            await db.Bookmarks.Where(b => b.UserId == me && b.KnowledgeItemId == itemId).ExecuteDeleteAsync(ct);
            return;
        }
        await transactions.RetryOnDuplicateAsync(async token =>
        {
            if (await db.Bookmarks.AnyAsync(b => b.UserId == me && b.KnowledgeItemId == itemId, token)) return false;
            await RequirePublishedAsync(itemId, token);
            db.Bookmarks.Add(new Bookmark { UserId = me, KnowledgeItemId = itemId });
            Log(ActivityType.BookmarkAdded, itemId, clock.GetUtcNow());
            await db.SaveChangesAsync(token);
            return true;
        }, ct);
    }

    // ----- notes and highlights: always filtered by the signed-in user -----

    public async Task<PagedResult<NoteDto>> NotesAsync(NoteQuery query, CancellationToken ct)
    {
        var me = Me;
        var mine = db.Notes.Where(n => n.UserId == me);
        if (query.KnowledgeItemId is { } item) mine = mine.Where(n => n.KnowledgeItemId == item);
        var total = await mine.CountAsync(ct);
        var rows = await mine.OrderByDescending(n => n.UpdatedAt).ThenBy(n => n.Id)
            .Skip(query.Skip).Take(query.PageSize).AsNoTracking().ToListAsync(ct);
        var lessons = await LessonsAsync(rows.Select(r => r.KnowledgeItemId), ct);
        return new PagedResult<NoteDto>(rows.Select(n => ToDto(n, lessons.GetValueOrDefault(n.KnowledgeItemId))).ToList(),
            query.Page, query.PageSize, total);
    }

    public async Task<NoteDto> CreateNoteAsync(CreateNoteRequest request, CancellationToken ct)
    {
        await RequirePublishedAsync(request.KnowledgeItemId, ct);
        var note = new Note { UserId = Me, KnowledgeItemId = request.KnowledgeItemId, Body = request.Body.Trim() };
        db.Notes.Add(note);
        await db.SaveChangesAsync(ct);
        return ToDto(note, null);
    }

    public async Task<NoteDto> UpdateNoteAsync(Guid id, UpdateNoteRequest request, CancellationToken ct)
    {
        var note = await OwnNoteAsync(id, ct);
        note.Body = request.Body.Trim();
        await db.SaveChangesAsync(ct);
        return ToDto(note, null);
    }

    public async Task DeleteNoteAsync(Guid id, CancellationToken ct)
    {
        var note = await OwnNoteAsync(id, ct);
        note.DeletedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<HighlightDto>> HighlightsAsync(Guid itemId, CancellationToken ct)
    {
        var me = Me;
        var current = await RequirePublishedAsync(itemId, ct);
        var versions = await catalogue.VersionIdsAsync(itemId, ct);
        var rows = await db.Highlights.AsNoTracking()
            .Where(h => h.UserId == me && versions.Contains(h.KnowledgeVersionId))
            .OrderBy(h => h.CreatedAt).ThenBy(h => h.Id).Take(500).ToListAsync(ct);
        return rows.Select(h => ToDto(h, current)).ToList();
    }

    public async Task<HighlightDto> CreateHighlightAsync(CreateHighlightRequest r, CancellationToken ct)
    {
        var current = await RequirePublishedAsync(r.KnowledgeItemId, ct);
        if (r.KnowledgeVersionId != current)
        {
            throw AppException.Conflict("lesson_updated", "The lesson changed. Reload it before highlighting.");
        }
        var highlight = new Highlight
        {
            UserId = Me, KnowledgeVersionId = current, Field = r.Field, BlockId = r.BlockId,
            StartOffset = r.StartOffset, EndOffset = r.EndOffset, QuotedText = r.QuotedText, Color = r.Color,
            Comment = string.IsNullOrWhiteSpace(r.Comment) ? null : r.Comment.Trim(),
        };
        db.Highlights.Add(highlight);
        await db.SaveChangesAsync(ct);
        return ToDto(highlight, current);
    }

    public async Task UpdateHighlightAsync(Guid id, UpdateHighlightRequest request, CancellationToken ct)
    {
        var highlight = await OwnHighlightAsync(id, ct);
        highlight.Color = request.Color;
        highlight.Comment = string.IsNullOrWhiteSpace(request.Comment) ? null : request.Comment.Trim();
        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteHighlightAsync(Guid id, CancellationToken ct)
    {
        db.Highlights.Remove(await OwnHighlightAsync(id, ct));
        await db.SaveChangesAsync(ct);
    }

    // ----- helpers -----

    private async Task<Guid> RequirePublishedAsync(Guid itemId, CancellationToken ct) =>
        await catalogue.PublishedVersionAsync(itemId, ct) ?? throw AppException.NotFound("Lesson");

    private async Task<LearningProgress> ProgressAsync(Guid itemId, DateTimeOffset now, CancellationToken ct)
    {
        var me = Me;
        var progress = await db.LearningProgress.FirstOrDefaultAsync(p => p.UserId == me && p.KnowledgeItemId == itemId, ct);
        if (progress is not null) return progress;
        progress = new LearningProgress
        {
            UserId = me, KnowledgeItemId = itemId, Status = ProgressStatus.InProgress,
            FirstViewedAt = now, LastViewedAt = now,
        };
        db.LearningProgress.Add(progress);
        return progress;
    }

    private async Task<Dictionary<Guid, LessonRef>> LessonsAsync(IEnumerable<Guid> ids, CancellationToken ct) =>
        (await knowledge.FindAsync(ids, ct)).Values.Where(k => k.IsPublished)
            .ToDictionary(k => k.Id, k => new LessonRef(k.Id, k.Slug, k.Title!));

    private void Log(ActivityType type, Guid itemId, DateTimeOffset now) => db.LearningActivities.Add(
        new LearningActivity { UserId = Me, Type = type, KnowledgeItemId = itemId, OccurredAt = now });

    private async Task<Note> OwnNoteAsync(Guid id, CancellationToken ct)
    {
        var me = Me;
        return await db.Notes.FirstOrDefaultAsync(n => n.Id == id && n.UserId == me, ct)
            ?? throw AppException.NotFound("Note");
    }

    private async Task<Highlight> OwnHighlightAsync(Guid id, CancellationToken ct)
    {
        var me = Me;
        return await db.Highlights.FirstOrDefaultAsync(h => h.Id == id && h.UserId == me, ct)
            ?? throw AppException.NotFound("Highlight");
    }

    private static NoteDto ToDto(Note n, LessonRef? lesson) => new(n.Id, n.KnowledgeItemId, lesson, n.Body, n.UpdatedAt);

    private static HighlightDto ToDto(Highlight h, Guid current) => new(h.Id, h.KnowledgeVersionId, h.Field, h.BlockId,
        h.StartOffset, h.EndOffset, h.QuotedText, h.Color, h.Comment, h.KnowledgeVersionId == current);
}
