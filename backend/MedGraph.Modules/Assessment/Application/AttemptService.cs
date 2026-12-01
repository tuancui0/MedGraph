using System.Text.Json;
using MedGraph.Modules.Assessment.Contracts;
using MedGraph.Modules.Assessment.Domain;
using MedGraph.Modules.Knowledge.Contracts;
using MedGraph.Modules.Learning.Contracts;
using MedGraph.Shared;
using Microsoft.EntityFrameworkCore;

namespace MedGraph.Modules.Assessment.Application;

/// <summary>Taking a quiz. Answers are checked against the snapshot made when the attempt started.</summary>
public class AttemptService(
    IAssessmentDbContext db,
    IKnowledgeLookup knowledge,
    ILearningRecorder learning,
    ITransactionRunner transactions,
    ICurrentUser user,
    TimeProvider clock)
{
    /// <summary>Allowance for network delay after the deadline.</summary>
    private static readonly TimeSpan Grace = TimeSpan.FromSeconds(5);

    private static readonly JsonSerializerOptions Json = JsonSerializerOptions.Web;

    /// <summary>Starting twice at once resumes the same attempt: a unique index allows only one to be open.</summary>
    public Task<AttemptView> StartAsync(Guid quizId, CancellationToken ct) =>
        transactions.RetryOnDuplicateAsync(token => OpenAsync(quizId, token), ct);

    private async Task<AttemptView> OpenAsync(Guid quizId, CancellationToken ct)
    {
        var me = user.RequireUserId();
        var quiz = await db.Quizzes.AsNoTracking().Include(q => q.Questions).ThenInclude(q => q.Options)
            .FirstOrDefaultAsync(q => q.Id == quizId && q.Status == QuizStatus.Published, ct)
            ?? throw AppException.NotFound("Quiz");

        var open = await db.QuizAttempts.AsNoTracking()
            .FirstOrDefaultAsync(a => a.QuizId == quizId && a.UserId == me && a.Status == AttemptStatus.InProgress, ct);
        if (open is not null)
        {
            if (!IsOverdue(open)) return await ViewAsync(open, quiz.Title, ct);
            await FinishAsync(open, ct);
        }

        // A unique index allows one open attempt, so two simultaneous starts cannot exceed the limit.
        if (quiz.MaxAttempts is { } max
            && await db.QuizAttempts.CountAsync(a => a.QuizId == quizId && a.UserId == me, ct) >= max)
        {
            throw AppException.Rule("no_attempts_left", "You have used all attempts for this quiz.");
        }

        var now = clock.GetUtcNow();
        var attempt = new QuizAttempt
        {
            QuizId = quizId,
            UserId = me,
            StartedAt = now,
            DeadlineAt = quiz.TimeLimitSeconds is { } seconds ? now.AddSeconds(seconds) : null,
            Snapshot = JsonSerializer.Serialize(Take(quiz), Json),
        };
        db.QuizAttempts.Add(attempt);
        await db.SaveChangesAsync(ct);
        return await ViewAsync(attempt, quiz.Title, ct);
    }

    public async Task<AttemptView> GetAsync(Guid attemptId, CancellationToken ct)
    {
        var attempt = await OwnAsync(attemptId, ct);
        if (attempt.Status == AttemptStatus.InProgress && IsOverdue(attempt))
        {
            await FinishAsync(attempt, ct);
            attempt = await OwnAsync(attemptId, ct);
        }
        return await ViewAsync(attempt, await TitleAsync(attempt.QuizId, ct), ct);
    }

    public async Task SaveAnswerAsync(Guid attemptId, Guid questionId, AnswerResponse response, CancellationToken ct)
    {
        var attempt = await OwnAsync(attemptId, ct);
        var question = Parse(attempt).Questions.FirstOrDefault(q => q.Id == questionId)
            ?? throw AppException.NotFound("Question");
        EnsureFits(question, response);

        await transactions.RunAsync(async token =>
        {
            // Touching the attempt locks it, so an answer cannot slip in while the attempt is being scored.
            var now = clock.GetUtcNow();
            var open = await db.QuizAttempts
                .Where(a => a.Id == attemptId && a.Status == AttemptStatus.InProgress
                    && (a.DeadlineAt == null || a.DeadlineAt >= now - Grace))
                .ExecuteUpdateAsync(s => s.SetProperty(a => a.UpdatedAt, now), token);
            if (open == 0) throw AppException.Conflict("attempt_closed", "This attempt is finished or out of time.");

            var answer = await db.QuizAttemptAnswers
                .FirstOrDefaultAsync(a => a.QuizAttemptId == attemptId && a.QuestionId == questionId, token);
            if (answer is null)
            {
                answer = new QuizAttemptAnswer
                {
                    QuizAttemptId = attemptId, QuestionId = questionId,
                    KnowledgeItemId = question.KnowledgeItemId, PointsPossible = question.Points,
                };
                db.QuizAttemptAnswers.Add(answer);
            }
            answer.Response = JsonSerializer.Serialize(response, Json);
            await db.SaveChangesAsync(token);
            return true;
        }, ct);
    }

    /// <summary>Scores the saved answers once; submitting again returns the same result.</summary>
    public async Task<AttemptView> SubmitAsync(Guid attemptId, CancellationToken ct)
    {
        var attempt = await OwnAsync(attemptId, ct);
        if (attempt.Status == AttemptStatus.InProgress) await FinishAsync(attempt, ct);
        attempt = await OwnAsync(attemptId, ct);
        return await ViewAsync(attempt, await TitleAsync(attempt.QuizId, ct), ct);
    }

    public async Task<PagedResult<AttemptSummary>> HistoryAsync(PageQuery query, CancellationToken ct)
    {
        var me = user.RequireUserId();
        var mine = db.QuizAttempts.Where(a => a.UserId == me);
        var total = await mine.CountAsync(ct);
        var rows = await (from a in mine
                          join q in db.Quizzes on a.QuizId equals q.Id
                          orderby a.StartedAt descending, a.Id
                          select new { a, q.Title }).Skip(query.Skip).Take(query.PageSize).AsNoTracking().ToListAsync(ct);
        return new PagedResult<AttemptSummary>(rows.Select(r => AssessmentResults.Summary(r.a, r.Title)).ToList(),
            query.Page, query.PageSize, total);
    }

    private async Task FinishAsync(QuizAttempt attempt, CancellationToken ct) =>
        await transactions.RunAsync(async token =>
        {
            var now = clock.GetUtcNow();
            var timedOut = IsOverdue(attempt);
            var status = timedOut ? AttemptStatus.Expired : AttemptStatus.Submitted;
            // Only the request that closes the attempt goes on to score it.
            var claimed = await db.QuizAttempts
                .Where(a => a.Id == attempt.Id && a.Status == AttemptStatus.InProgress)
                .ExecuteUpdateAsync(s => s.SetProperty(a => a.Status, status)
                    .SetProperty(a => a.SubmittedAt, now).SetProperty(a => a.UpdatedAt, now), token);
            if (claimed == 0) return false;

            var snapshot = Parse(attempt);
            var answers = await db.QuizAttemptAnswers.Where(a => a.QuizAttemptId == attempt.Id).ToListAsync(token);
            var byQuestion = answers.ToDictionary(a => a.QuestionId);
            decimal score = 0;
            foreach (var question in snapshot.Questions)
            {
                if (!byQuestion.TryGetValue(question.Id, out var answer))
                {
                    // Unanswered questions are recorded too, so concept scores count them.
                    answer = new QuizAttemptAnswer
                    {
                        QuizAttemptId = attempt.Id, QuestionId = question.Id,
                        KnowledgeItemId = question.KnowledgeItemId, PointsPossible = question.Points,
                        Response = JsonSerializer.Serialize(new AnswerResponse(null, null, null), Json),
                    };
                    db.QuizAttemptAnswers.Add(answer);
                }
                var mark = Scoring.Score(question, JsonSerializer.Deserialize<AnswerResponse>(answer.Response, Json));
                answer.IsCorrect = mark.IsCorrect;
                answer.PointsAwarded = mark.Points;
                score += mark.Points;
            }
            var max = snapshot.Questions.Sum(q => q.Points);
            var pass = await db.Quizzes.Where(q => q.Id == attempt.QuizId).Select(q => q.PassScorePercent).SingleAsync(token);
            var passed = max > 0 && score * 100 >= (decimal)pass * max;
            learning.QuizSubmitted(attempt.UserId, attempt.Id);
            await db.SaveChangesAsync(token);
            await db.QuizAttempts.Where(a => a.Id == attempt.Id).ExecuteUpdateAsync(s => s
                .SetProperty(a => a.Score, score).SetProperty(a => a.MaxScore, (decimal)max)
                .SetProperty(a => a.Passed, passed), token);
            return true;
        }, ct);

    private async Task<AttemptView> ViewAsync(QuizAttempt attempt, string title, CancellationToken ct)
    {
        var snapshot = Parse(attempt);
        var answers = (await db.QuizAttemptAnswers.AsNoTracking().Where(a => a.QuizAttemptId == attempt.Id).ToListAsync(ct))
            .ToDictionary(a => a.QuestionId);
        AnswerResponse? Response(Guid id) =>
            answers.TryGetValue(id, out var a) ? JsonSerializer.Deserialize<AnswerResponse>(a.Response, Json) : null;

        if (attempt.Status == AttemptStatus.InProgress)
        {
            var questions = snapshot.Questions.Select(q => new AttemptQuestion(q.Id, q.Type, q.Prompt, q.Points,
                Options(q), Matches(q), Response(q.Id))).ToList();
            return new AttemptView(attempt.Id, attempt.QuizId, title, attempt.Status, attempt.DeadlineAt,
                clock.GetUtcNow(), questions, null);
        }

        var concepts = await knowledge.FindAsync(
            snapshot.Questions.Where(q => q.KnowledgeItemId != null).Select(q => q.KnowledgeItemId!.Value), ct);
        var results = snapshot.Questions.Select(q =>
        {
            var answer = answers.GetValueOrDefault(q.Id);
            var correct = new AnswerResponse(
                q.Type is QuestionType.Matching or QuestionType.FillBlank ? null
                    : q.Options.Where(o => o.IsCorrect).Select(o => o.Id).ToList(),
                q.Type == QuestionType.Matching ? q.Options.Select(o => new MatchPair(o.Id, o.MatchId!.Value)).ToList() : null,
                null);
            var concept = q.KnowledgeItemId is { } k && concepts.TryGetValue(k, out var c) && c.IsPublished
                ? new ResultConcept(c.Id, c.Slug, c.Name) : null;
            return new ResultQuestion(q.Id, q.Type, q.Prompt, q.Points, Options(q), Matches(q), Response(q.Id), correct,
                q.Type == QuestionType.FillBlank ? q.Options.Select(o => o.Text).ToList() : null,
                answer?.IsCorrect ?? false, answer?.PointsAwarded ?? 0, q.Explanation, concept);
        }).ToList();

        return new AttemptView(attempt.Id, attempt.QuizId, title, attempt.Status, attempt.DeadlineAt, clock.GetUtcNow(),
            null, new AttemptResult(attempt.Score ?? 0, attempt.MaxScore ?? 0, attempt.Passed ?? false,
                attempt.SubmittedAt ?? attempt.StartedAt, attempt.Status == AttemptStatus.Expired, results));
    }

    /// <summary>Choices without the answer key. Fill-in questions have none, because their options are the answers.</summary>
    private static IReadOnlyList<Choice>? Options(SnapshotQuestion q) =>
        q.Type == QuestionType.FillBlank ? null : q.Options.Select(o => new Choice(o.Id, o.Text)).ToList();

    private static IReadOnlyList<Choice>? Matches(SnapshotQuestion q)
    {
        if (q.Type != QuestionType.Matching) return null;
        var byId = q.Options.ToDictionary(o => o.MatchId!.Value, o => o.MatchText!);
        return q.MatchOrder!.Select(id => new Choice(id, byId[id])).ToList();
    }

    private static Snapshot Take(Quiz quiz)
    {
        static List<T> Shuffled<T>(IEnumerable<T> source)
        {
            var list = source.ToArray();
            Random.Shared.Shuffle(list);
            return [.. list];
        }

        var questions = quiz.Questions.OrderBy(q => q.SortOrder).ToList();
        if (quiz.ShuffleQuestions) questions = Shuffled(questions);
        return new Snapshot(questions.Select(q =>
        {
            var options = q.Options.OrderBy(o => o.SortOrder).ToList();
            if (quiz.ShuffleOptions) options = Shuffled(options);
            // The right-hand column is always shuffled, otherwise row order would give the answers away.
            var matchOrder = q.Type == QuestionType.Matching ? Shuffled(options.Select(o => o.MatchId!.Value)) : null;
            return new SnapshotQuestion(q.Id, q.Type, q.Prompt, q.Explanation, q.Points, q.KnowledgeItemId,
                options.Select(o => new SnapshotOption(o.Id, o.Text, o.MatchId, o.MatchText, o.IsCorrect)).ToList(),
                matchOrder);
        }).ToList());
    }

    private static void EnsureFits(SnapshotQuestion question, AnswerResponse response)
    {
        var options = question.Options.Select(o => o.Id).ToHashSet();
        var valid = question.Type switch
        {
            QuestionType.Matching => response.Pairs is { } pairs && pairs.Count <= options.Count
                && pairs.All(p => options.Contains(p.OptionId) && question.Options.Any(o => o.MatchId == p.MatchId))
                && pairs.Select(p => p.OptionId).Distinct().Count() == pairs.Count,
            QuestionType.FillBlank => response.Texts is { Count: <= 1 } texts && texts.All(t => t is { Length: <= 500 }),
            _ => response.OptionIds is { } ids && ids.Count <= options.Count && ids.All(options.Contains)
                && ids.Distinct().Count() == ids.Count
                && (question.Type == QuestionType.MultipleChoice || ids.Count <= 1),
        };
        if (!valid) throw AppException.Invalid("response", "The answer does not fit this question.");
    }

    private bool IsOverdue(QuizAttempt attempt) => attempt.DeadlineAt is { } deadline && clock.GetUtcNow() > deadline + Grace;

    private static Snapshot Parse(QuizAttempt attempt) => JsonSerializer.Deserialize<Snapshot>(attempt.Snapshot, Json)!;

    private async Task<QuizAttempt> OwnAsync(Guid id, CancellationToken ct)
    {
        var me = user.RequireUserId();
        // Another user's attempt is reported as missing.
        return await db.QuizAttempts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id && a.UserId == me, ct)
            ?? throw AppException.NotFound("Attempt");
    }

    private Task<string> TitleAsync(Guid quizId, CancellationToken ct) =>
        db.Quizzes.Where(q => q.Id == quizId).Select(q => q.Title).SingleAsync(ct);
}

public class AssessmentResults(IAssessmentDbContext db) : IAssessmentResults
{
    public async Task<IReadOnlyList<AttemptSummary>> RecentAsync(Guid userId, int count, CancellationToken ct)
    {
        var rows = await (from a in db.QuizAttempts
                          join q in db.Quizzes on a.QuizId equals q.Id
                          where a.UserId == userId
                          orderby a.StartedAt descending, a.Id
                          select new { a, q.Title }).Take(count).AsNoTracking().ToListAsync(ct);
        return rows.Select(r => Summary(r.a, r.Title)).ToList();
    }

    public async Task<IReadOnlyList<ItemScore>> LatestItemScoresAsync(Guid userId, CancellationToken ct)
    {
        var finished = db.QuizAttempts.Where(a => a.UserId == userId && a.Status != AttemptStatus.InProgress);
        var latest = finished.Where(a => !finished.Any(b => b.QuizId == a.QuizId
            && (b.SubmittedAt > a.SubmittedAt || (b.SubmittedAt == a.SubmittedAt && b.Id.CompareTo(a.Id) > 0))));
        var rows = await (from answer in db.QuizAttemptAnswers
                          join attempt in latest on answer.QuizAttemptId equals attempt.Id
                          where answer.KnowledgeItemId != null
                          select new { answer.KnowledgeItemId, answer.PointsAwarded, answer.PointsPossible, attempt.SubmittedAt })
            .ToListAsync(ct);
        return rows.GroupBy(r => r.KnowledgeItemId!.Value).Select(g => new ItemScore(g.Key,
            g.Sum(x => x.PointsAwarded ?? 0), g.Sum(x => x.PointsPossible), g.Count(),
            g.Max(x => x.SubmittedAt!.Value))).ToList();
    }

    internal static AttemptSummary Summary(QuizAttempt a, string title) => new(a.Id, a.QuizId, title, a.Status.ToString(),
        a.Score, a.MaxScore, a.Passed, a.StartedAt, a.SubmittedAt);
}
