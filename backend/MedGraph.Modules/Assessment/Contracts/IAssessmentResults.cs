namespace MedGraph.Modules.Assessment.Contracts;

public record AttemptSummary(Guid AttemptId, Guid QuizId, string QuizTitle, string Status, decimal? Score,
    decimal? MaxScore, bool? Passed, DateTimeOffset StartedAt, DateTimeOffset? SubmittedAt);

public record ItemScore(Guid KnowledgeItemId, decimal Awarded, int Possible, int Questions, DateTimeOffset LastAnsweredAt);

public record QuizRef(Guid Id, string Title);

public interface IAssessmentResults
{
    Task<IReadOnlyList<AttemptSummary>> RecentAsync(Guid userId, int count, CancellationToken ct);

    /// <summary>Points per concept, using only the latest finished attempt of each quiz.</summary>
    Task<IReadOnlyList<ItemScore>> LatestItemScoresAsync(Guid userId, CancellationToken ct);
}
