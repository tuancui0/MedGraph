using MedGraph.Shared;

namespace MedGraph.Modules.Assessment.Domain;

public enum QuizStatus { Draft, Submitted, Published, Archived }

public enum QuestionType { SingleChoice, MultipleChoice, TrueFalse, Matching, FillBlank }

public enum AttemptStatus { InProgress, Submitted, Expired }

public class Quiz : Entity, IVersioned
{
    public string Title { get; set; } = "";
    public string? Description { get; set; }
    public Guid? TopicId { get; set; }
    public QuizStatus Status { get; private set; } = QuizStatus.Draft;
    public int PassScorePercent { get; set; } = 70;
    public int? TimeLimitSeconds { get; set; }
    public int? MaxAttempts { get; set; }
    public bool ShuffleQuestions { get; set; }
    public bool ShuffleOptions { get; set; }
    public Guid CreatedBy { get; set; }
    public List<Guid> ContributorIds { get; set; } = [];
    public Guid? PublishedBy { get; private set; }
    public DateTimeOffset? PublishedAt { get; private set; }
    public uint Version { get; set; }
    public List<Question> Questions { get; set; } = [];

    public void EnsureEditable() => ReviewRules.RequireStatus(Status, QuizStatus.Draft, "quiz", "edited");

    public void AddContributor(Guid userId)
    {
        EnsureEditable();
        if (!ContributorIds.Contains(userId)) ContributorIds = [.. ContributorIds, userId];
    }

    public void Submit()
    {
        ReviewRules.RequireStatus(Status, QuizStatus.Draft, "quiz", "submitted");
        Status = QuizStatus.Submitted;
    }

    public void Withdraw()
    {
        ReviewRules.RequireStatus(Status, QuizStatus.Submitted, "quiz", "withdrawn");
        Status = QuizStatus.Draft;
    }

    public void RequestChanges(Guid reviewer)
    {
        ReviewRules.RequireStatus(Status, QuizStatus.Submitted, "quiz", "returned for changes");
        ReviewRules.EnsureIndependent(ContributorIds, reviewer);
        Status = QuizStatus.Draft;
    }

    public void Publish(Guid reviewer, DateTimeOffset now)
    {
        ReviewRules.RequireStatus(Status, QuizStatus.Submitted, "quiz", "published");
        ReviewRules.EnsureIndependent(ContributorIds, reviewer);
        Status = QuizStatus.Published;
        PublishedBy = reviewer;
        PublishedAt = now;
    }

    public void Unpublish()
    {
        ReviewRules.RequireStatus(Status, QuizStatus.Published, "quiz", "unpublished");
        Status = QuizStatus.Draft;
        PublishedBy = null;
        PublishedAt = null;
    }

    public void Archive()
    {
        if (Status == QuizStatus.Archived) ReviewRules.RequireStatus(Status, QuizStatus.Draft, "quiz", "archived");
        Status = QuizStatus.Archived;
    }
}

public class Question : Entity
{
    public Guid QuizId { get; set; }
    public Guid? KnowledgeItemId { get; set; }
    public QuestionType Type { get; set; }
    public string Prompt { get; set; } = "";
    public string Explanation { get; set; } = "";
    public int Points { get; set; } = 1;
    public int SortOrder { get; set; }
    public List<QuizOption> Options { get; set; } = [];
}

public class QuizOption : Entity
{
    public Guid QuestionId { get; set; }
    public string Text { get; set; } = "";

    /// <summary>Random id of the right-hand side of a matching pair, so ids do not reveal the pairing.</summary>
    public Guid? MatchId { get; set; }

    public string? MatchText { get; set; }
    public bool IsCorrect { get; set; }
    public int SortOrder { get; set; }
}

public class QuizAttempt : Entity
{
    public Guid QuizId { get; set; }
    public Guid UserId { get; set; }
    public AttemptStatus Status { get; set; } = AttemptStatus.InProgress;
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? DeadlineAt { get; set; }
    public DateTimeOffset? SubmittedAt { get; set; }

    /// <summary>Questions and answer key as they were when the attempt started. Never sent before submission.</summary>
    public string Snapshot { get; set; } = "{}";

    public decimal? Score { get; set; }
    public decimal? MaxScore { get; set; }
    public bool? Passed { get; set; }
}

public class QuizAttemptAnswer : Entity
{
    public Guid QuizAttemptId { get; set; }

    /// <summary>Refers to the snapshot; the live question may since have been replaced.</summary>
    public Guid QuestionId { get; set; }

    public Guid? KnowledgeItemId { get; set; }
    public string Response { get; set; } = "{}";
    public bool? IsCorrect { get; set; }
    public decimal? PointsAwarded { get; set; }
    public int PointsPossible { get; set; }
}
