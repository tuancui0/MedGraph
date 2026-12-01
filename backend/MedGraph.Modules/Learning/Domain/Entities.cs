using MedGraph.Shared;

namespace MedGraph.Modules.Learning.Domain;

public enum ProgressStatus { InProgress, Completed }

public enum ActivityType { LessonViewed, LessonCompleted, LessonReopened, QuizSubmitted, BookmarkAdded }

public class LearningProgress : Entity
{
    public Guid UserId { get; set; }
    public Guid KnowledgeItemId { get; set; }
    public ProgressStatus Status { get; set; }
    public DateTimeOffset FirstViewedAt { get; set; }
    public DateTimeOffset LastViewedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }

    /// <summary>The version that was read when the student declared the lesson complete.</summary>
    public Guid? CompletedVersionId { get; set; }
}

public class LearningActivity : Entity
{
    public Guid UserId { get; set; }
    public ActivityType Type { get; set; }
    public Guid? KnowledgeItemId { get; set; }
    public Guid? QuizAttemptId { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
}

public class Bookmark : Entity
{
    public Guid UserId { get; set; }
    public Guid KnowledgeItemId { get; set; }
}

public class Note : Entity, ISoftDeletable
{
    public Guid UserId { get; set; }
    public Guid KnowledgeItemId { get; set; }
    public string Body { get; set; } = "";
    public DateTimeOffset? DeletedAt { get; set; }
}

/// <summary>A marked passage of one version, identified by block and character range.</summary>
public class Highlight : Entity
{
    public Guid UserId { get; set; }
    public Guid KnowledgeVersionId { get; set; }
    public string Field { get; set; } = "";
    public Guid BlockId { get; set; }
    public int StartOffset { get; set; }
    public int EndOffset { get; set; }
    public string QuotedText { get; set; } = "";
    public string Color { get; set; } = "yellow";
    public string? Comment { get; set; }
}
