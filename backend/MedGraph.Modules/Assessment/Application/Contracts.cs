using FluentValidation;
using MedGraph.Modules.Assessment.Domain;
using MedGraph.Shared;
using Microsoft.EntityFrameworkCore;

namespace MedGraph.Modules.Assessment.Application;

public interface IAssessmentDbContext
{
    DbSet<Quiz> Quizzes { get; }
    DbSet<Question> Questions { get; }
    DbSet<QuizOption> QuizOptions { get; }
    DbSet<QuizAttempt> QuizAttempts { get; }
    DbSet<QuizAttemptAnswer> QuizAttemptAnswers { get; }
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}

public record QuizRequest(string Title, string? Description, Guid? TopicId, int PassScorePercent, int? TimeLimitSeconds,
    int? MaxAttempts, bool ShuffleQuestions, bool ShuffleOptions);

public record OptionInput(string Text, string? MatchText, bool IsCorrect);

public record QuestionInput(QuestionType Type, string Prompt, string Explanation, int Points, Guid? KnowledgeItemId,
    IReadOnlyList<OptionInput> Options);

/// <summary>The complete ordered list of a quiz's questions.</summary>
public record SetQuestionsRequest(IReadOnlyList<QuestionInput> Questions);

public class QuizListQuery : PageQuery
{
    public Guid? TopicId { get; set; }
    public Guid? KnowledgeItemId { get; set; }
}

public class ManageQuizQuery : PageQuery
{
    public QuizStatus? Status { get; set; }
}

public record QuizOverview(Guid Id, string Title, string? Description, Guid? TopicId, int QuestionCount, int TotalPoints,
    int PassScorePercent, int? TimeLimitSeconds, int? MaxAttempts, int AttemptsUsed, Guid? OpenAttemptId,
    decimal? BestScore);

public record QuizRow(Guid Id, string Title, QuizStatus Status, int QuestionCount, Guid CreatedBy, DateTimeOffset UpdatedAt);

public record ManageOption(string Text, string? MatchText, bool IsCorrect);

public record ManageQuestion(Guid Id, QuestionType Type, string Prompt, string Explanation, int Points,
    Guid? KnowledgeItemId, string? KnowledgeName, IReadOnlyList<ManageOption> Options);

public record QuizReview(string Decision, string? Comment, string ReviewerName, DateTimeOffset At);

public record ManageQuiz(Guid Id, string Title, string? Description, Guid? TopicId, QuizStatus Status,
    int PassScorePercent, int? TimeLimitSeconds, int? MaxAttempts, bool ShuffleQuestions, bool ShuffleOptions,
    Guid CreatedBy, IReadOnlyList<ManageQuestion> Questions, IReadOnlyList<QuizReview> Reviews, bool CanReview);

public record Choice(Guid Id, string Text);

/// <summary>A question as shown before submission: no answer key, explanation or pairing.</summary>
public record AttemptQuestion(Guid Id, QuestionType Type, string Prompt, int Points, IReadOnlyList<Choice>? Options,
    IReadOnlyList<Choice>? MatchChoices, AnswerResponse? Response);

public record ResultQuestion(Guid Id, QuestionType Type, string Prompt, int Points, IReadOnlyList<Choice>? Options,
    IReadOnlyList<Choice>? MatchChoices, AnswerResponse? Response, AnswerResponse Correct,
    IReadOnlyList<string>? AcceptedTexts, bool IsCorrect, decimal PointsAwarded, string Explanation,
    ResultConcept? Concept);

public record ResultConcept(Guid Id, string Slug, string Name);

public record AttemptResult(decimal Score, decimal MaxScore, bool Passed, DateTimeOffset SubmittedAt, bool TimedOut,
    IReadOnlyList<ResultQuestion> Questions);

/// <summary>Exactly one of <c>questions</c> (in progress) and <c>result</c> (finished) is present.</summary>
public record AttemptView(Guid AttemptId, Guid QuizId, string QuizTitle, AttemptStatus Status, DateTimeOffset? DeadlineAt,
    DateTimeOffset ServerTime, IReadOnlyList<AttemptQuestion>? Questions, AttemptResult? Result);

public record Versioned<T>(T Value, uint Version);

public class QuizRequestValidator : AbstractValidator<QuizRequest>
{
    public QuizRequestValidator()
    {
        RuleFor(x => x.Title).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Description).MaximumLength(2000);
        RuleFor(x => x.PassScorePercent).InclusiveBetween(1, 100);
        RuleFor(x => x.TimeLimitSeconds).InclusiveBetween(30, 14_400);
        RuleFor(x => x.MaxAttempts).InclusiveBetween(1, 100);
    }
}

public class SetQuestionsRequestValidator : AbstractValidator<SetQuestionsRequest>
{
    public SetQuestionsRequestValidator()
    {
        RuleFor(x => x.Questions).NotNull().Must(q => q is null || q.Count <= 100).WithMessage("At most 100 questions.");
        RuleForEach(x => x.Questions).NotNull().SetValidator(new QuestionInputValidator());
    }
}

public class QuestionInputValidator : AbstractValidator<QuestionInput>
{
    public QuestionInputValidator()
    {
        RuleFor(x => x.Type).IsInEnum();
        RuleFor(x => x.Prompt).NotEmpty().MaximumLength(2000);
        RuleFor(x => x.Explanation).NotEmpty().MaximumLength(4000);
        RuleFor(x => x.Points).InclusiveBetween(1, 100);
        RuleFor(x => x.Options).NotEmpty().Must(o => o is null || o.Count <= 10).WithMessage("At most 10 options.");
        RuleForEach(x => x.Options).NotNull().ChildRules(option =>
        {
            option.RuleFor(o => o.Text).NotEmpty().MaximumLength(500);
            option.RuleFor(o => o.MatchText).MaximumLength(500);
        });
        RuleFor(x => x).Custom((question, context) =>
        {
            if (question.Options is null or { Count: 0 } || question.Options.Any(o => o is null)) return;
            if (Problem(question) is { } problem) context.AddFailure("Options", problem);
        });
    }

    private static string? Problem(QuestionInput q)
    {
        var count = q.Options.Count;
        var correct = q.Options.Count(o => o.IsCorrect);
        bool Distinct(IEnumerable<string?> values) => values.Select(Scoring.Fold).Distinct().Count() == count;
        return q.Type switch
        {
            QuestionType.SingleChoice when count < 2 || correct != 1 => "Give at least two options with exactly one correct.",
            QuestionType.MultipleChoice when count < 2 || correct < 1 => "Give at least two options with one or more correct.",
            QuestionType.TrueFalse when count != 2 || correct != 1 => "Give two options with exactly one correct.",
            QuestionType.Matching when count < 2 || q.Options.Any(o => string.IsNullOrWhiteSpace(o.MatchText)) =>
                "Give at least two complete pairs.",
            QuestionType.Matching when !Distinct(q.Options.Select(o => o.MatchText)) => "Each match must be different.",
            QuestionType.FillBlank when correct != count => "Every listed answer must be marked correct.",
            _ when !Distinct(q.Options.Select(o => (string?)o.Text)) => "Options must be different.",
            _ => null,
        };
    }
}
