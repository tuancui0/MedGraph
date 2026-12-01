using MedGraph.Modules.Administration.Contracts;
using MedGraph.Modules.Assessment.Domain;
using MedGraph.Modules.Identity.Contracts;
using MedGraph.Modules.Knowledge.Contracts;
using MedGraph.Modules.Specialties.Contracts;
using MedGraph.Shared;
using Microsoft.EntityFrameworkCore;

namespace MedGraph.Modules.Assessment.Application;

public enum QuizAction { Submit, Withdraw, RequestChanges, Publish, Unpublish, Archive }

/// <summary>Authoring and review of quizzes.</summary>
public class QuizService(
    IAssessmentDbContext db,
    IKnowledgeLookup knowledge,
    ITaxonomyOutline taxonomy,
    IReviewLog reviews,
    IUserDirectory users,
    ITransactionRunner transactions,
    IAuditWriter audit,
    ICurrentUser user,
    TimeProvider clock)
{
    public async Task<PagedResult<QuizOverview>> ListPublishedAsync(QuizListQuery query, CancellationToken ct)
    {
        var source = db.Quizzes.AsNoTracking().Where(q => q.Status == QuizStatus.Published);
        if (query.TopicId is { } topic) source = source.Where(q => q.TopicId == topic);
        if (query.KnowledgeItemId is { } item) source = source.Where(q => q.Questions.Any(x => x.KnowledgeItemId == item));
        if (!string.IsNullOrWhiteSpace(query.Q))
        {
            var term = query.Q.Trim().ToLowerInvariant();
            source = source.Where(q => q.Title.ToLower().Contains(term));
        }
        var total = await source.CountAsync(ct);
        var quizzes = await source.OrderBy(q => q.Title).ThenBy(q => q.Id).Skip(query.Skip).Take(query.PageSize)
            .Include(q => q.Questions).ToListAsync(ct);
        return new PagedResult<QuizOverview>(await OverviewsAsync(quizzes, ct), query.Page, query.PageSize, total);
    }

    public async Task<QuizOverview> GetPublishedAsync(Guid id, CancellationToken ct)
    {
        var quiz = await db.Quizzes.AsNoTracking().Include(q => q.Questions)
            .FirstOrDefaultAsync(q => q.Id == id && q.Status == QuizStatus.Published, ct)
            ?? throw AppException.NotFound("Quiz");
        return (await OverviewsAsync([quiz], ct)).Single();
    }

    public async Task<PagedResult<QuizRow>> ListForManagementAsync(ManageQuizQuery query, CancellationToken ct)
    {
        IQueryable<Quiz> source = db.Quizzes.AsNoTracking();
        if (query.Status is { } status) source = source.Where(q => q.Status == status);
        if (!string.IsNullOrWhiteSpace(query.Q))
        {
            var term = query.Q.Trim().ToLowerInvariant();
            source = source.Where(q => q.Title.ToLower().Contains(term));
        }
        var total = await source.CountAsync(ct);
        var rows = await source.OrderByDescending(q => q.UpdatedAt).ThenBy(q => q.Id).Skip(query.Skip).Take(query.PageSize)
            .Select(q => new QuizRow(q.Id, q.Title, q.Status, q.Questions.Count, q.CreatedBy, q.UpdatedAt)).ToListAsync(ct);
        return new PagedResult<QuizRow>(rows, query.Page, query.PageSize, total);
    }

    public async Task<Versioned<ManageQuiz>> GetForManagementAsync(Guid id, CancellationToken ct)
    {
        var quiz = await db.Quizzes.AsNoTracking().Include(q => q.Questions).ThenInclude(q => q.Options)
            .FirstOrDefaultAsync(q => q.Id == id, ct) ?? throw AppException.NotFound("Quiz");
        var concepts = await knowledge.FindAsync(
            quiz.Questions.Where(q => q.KnowledgeItemId != null).Select(q => q.KnowledgeItemId!.Value), ct);
        var history = await reviews.ListAsync(ReviewTargetKind.Quiz, id, ct);
        var names = await users.GetDisplayNamesAsync(history.Select(h => h.ReviewerId), ct);

        var dto = new ManageQuiz(quiz.Id, quiz.Title, quiz.Description, quiz.TopicId, quiz.Status, quiz.PassScorePercent,
            quiz.TimeLimitSeconds, quiz.MaxAttempts, quiz.ShuffleQuestions, quiz.ShuffleOptions, quiz.CreatedBy,
            quiz.Questions.OrderBy(q => q.SortOrder).Select(q => new ManageQuestion(q.Id, q.Type, q.Prompt, q.Explanation,
                q.Points, q.KnowledgeItemId,
                q.KnowledgeItemId is { } k && concepts.TryGetValue(k, out var concept) ? concept.Name : null,
                q.Options.OrderBy(o => o.SortOrder).Select(o => new ManageOption(o.Text, o.MatchText, o.IsCorrect)).ToList()))
                .ToList(),
            history.Select(h => new QuizReview(h.Decision, h.Comment, names.GetValueOrDefault(h.ReviewerId, "Unknown"), h.At))
                .ToList(),
            user.IsMedicalReviewer && !quiz.ContributorIds.Contains(user.RequireUserId()));
        return new(dto, quiz.Version);
    }

    public async Task<Versioned<ManageQuiz>> CreateAsync(QuizRequest request, CancellationToken ct)
    {
        var author = user.RequireUserId();
        var quiz = new Quiz { CreatedBy = author, ContributorIds = [author] };
        await ApplyAsync(quiz, request, ct);
        db.Quizzes.Add(quiz);
        audit.Record("quiz.created", "quiz", quiz.Id, new { quiz.Title });
        await db.SaveChangesAsync(ct);
        return await GetForManagementAsync(quiz.Id, ct);
    }

    public async Task<Versioned<ManageQuiz>> UpdateAsync(Guid id, QuizRequest request, uint version, CancellationToken ct)
    {
        var quiz = await LoadForEditAsync(id, version, ct);
        await ApplyAsync(quiz, request, ct);
        quiz.UpdatedAt = clock.GetUtcNow();
        audit.Record("quiz.updated", "quiz", quiz.Id);
        await db.SaveChangesAsync(ct);
        return await GetForManagementAsync(id, ct);
    }

    public async Task<Versioned<ManageQuiz>> SetQuestionsAsync(Guid id, SetQuestionsRequest request, uint version,
        CancellationToken ct)
    {
        var linked = request.Questions.Where(q => q.KnowledgeItemId != null).Select(q => q.KnowledgeItemId!.Value)
            .Distinct().ToList();
        if ((await knowledge.FindAsync(linked, ct)).Count != linked.Count)
        {
            throw AppException.Invalid("questions", "A linked concept was not found or is archived.");
        }

        await transactions.RunAsync(async token =>
        {
            var quiz = await LoadForEditAsync(id, version, token);
            // Attempts hold their own snapshot, so replacing rows does not change past results.
            db.Questions.RemoveRange(await db.Questions.Where(q => q.QuizId == id).ToListAsync(token));
            db.Questions.AddRange(request.Questions.Select((q, index) =>
            {
                var question = new Question
                {
                    QuizId = id, Type = q.Type, Prompt = q.Prompt.Trim(), Explanation = q.Explanation.Trim(),
                    Points = q.Points, KnowledgeItemId = q.KnowledgeItemId, SortOrder = index,
                };
                question.Options = q.Options.Select((o, i) => new QuizOption
                {
                    QuestionId = question.Id, Text = o.Text.Trim(), IsCorrect = o.IsCorrect, SortOrder = i,
                    MatchText = q.Type == QuestionType.Matching ? o.MatchText!.Trim() : null,
                    MatchId = q.Type == QuestionType.Matching ? Guid.NewGuid() : null,
                }).ToList();
                return question;
            }));
            quiz.UpdatedAt = clock.GetUtcNow();
            audit.Record("quiz.questions_changed", "quiz", id, new { count = request.Questions.Count });
            await db.SaveChangesAsync(token);
            return true;
        }, ct);
        return await GetForManagementAsync(id, ct);
    }

    public async Task<Versioned<ManageQuiz>> ActAsync(Guid id, QuizAction action, string? comment, uint version,
        CancellationToken ct)
    {
        var actor = user.RequireUserId();
        var quiz = await db.Quizzes.FirstOrDefaultAsync(q => q.Id == id, ct) ?? throw AppException.NotFound("Quiz");
        Concurrency.Ensure(quiz, version);
        ReviewStep? step = null;
        switch (action)
        {
            case QuizAction.Submit:
                EnsureOwnerOrAdmin(quiz);
                if (!await db.Questions.AnyAsync(q => q.QuizId == id, ct))
                {
                    throw AppException.Rule("quiz_empty", "Add at least one question first.");
                }
                quiz.Submit();
                break;
            case QuizAction.Withdraw:
                EnsureOwnerOrAdmin(quiz);
                quiz.Withdraw();
                break;
            case QuizAction.RequestChanges:
                comment = ReviewRules.RequireComment(comment);
                quiz.RequestChanges(actor);
                step = ReviewStep.ChangesRequested;
                break;
            case QuizAction.Publish:
                quiz.Publish(actor, clock.GetUtcNow());
                step = ReviewStep.Published;
                break;
            case QuizAction.Unpublish:
                EnsureOwnerOrAdmin(quiz);
                quiz.Unpublish();
                break;
            case QuizAction.Archive:
                EnsureOwnerOrAdmin(quiz);
                quiz.Archive();
                break;
        }
        if (step is { } s) reviews.Record(ReviewTargetKind.Quiz, id, actor, s, comment);
        audit.Record($"quiz.{action.ToString().ToLowerInvariant()}", "quiz", id);
        await db.SaveChangesAsync(ct);
        return await GetForManagementAsync(id, ct);
    }

    private async Task<IReadOnlyList<QuizOverview>> OverviewsAsync(IReadOnlyList<Quiz> quizzes, CancellationToken ct)
    {
        var me = user.RequireUserId();
        var ids = quizzes.Select(q => q.Id).ToList();
        var attempts = await db.QuizAttempts.AsNoTracking().Where(a => a.UserId == me && ids.Contains(a.QuizId))
            .Select(a => new { a.Id, a.QuizId, a.Status, a.Score }).ToListAsync(ct);
        var mine = attempts.ToLookup(a => a.QuizId);
        return quizzes.Select(q => new QuizOverview(q.Id, q.Title, q.Description, q.TopicId, q.Questions.Count,
            q.Questions.Sum(x => x.Points), q.PassScorePercent, q.TimeLimitSeconds, q.MaxAttempts,
            mine[q.Id].Count(),
            mine[q.Id].Where(a => a.Status == AttemptStatus.InProgress).Select(a => (Guid?)a.Id).FirstOrDefault(),
            mine[q.Id].Max(a => a.Score))).ToList();
    }

    private async Task ApplyAsync(Quiz quiz, QuizRequest request, CancellationToken ct)
    {
        if (request.TopicId is { } topic && !await taxonomy.TopicExistsAsync(topic, ct))
        {
            throw AppException.Invalid("topicId", "The topic was not found.");
        }
        quiz.Title = request.Title.Trim();
        quiz.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
        quiz.TopicId = request.TopicId;
        quiz.PassScorePercent = request.PassScorePercent;
        quiz.TimeLimitSeconds = request.TimeLimitSeconds;
        quiz.MaxAttempts = request.MaxAttempts;
        quiz.ShuffleQuestions = request.ShuffleQuestions;
        quiz.ShuffleOptions = request.ShuffleOptions;
    }

    private async Task<Quiz> LoadForEditAsync(Guid id, uint version, CancellationToken ct)
    {
        var quiz = await db.Quizzes.FirstOrDefaultAsync(q => q.Id == id, ct) ?? throw AppException.NotFound("Quiz");
        Concurrency.Ensure(quiz, version);
        EnsureOwnerOrAdmin(quiz);
        quiz.AddContributor(user.RequireUserId());
        return quiz;
    }

    private void EnsureOwnerOrAdmin(Quiz quiz)
    {
        if (!user.IsAdmin() && quiz.CreatedBy != user.RequireUserId())
        {
            throw AppException.Forbidden("Only the author of this quiz or an administrator can change it.");
        }
    }
}
