namespace MedGraph.Modules.Specialties.Contracts;

public record TopicOutline(Guid SpecialtyId, string SpecialtyName, string ChapterName, Guid TopicId, string TopicName,
    IReadOnlyList<Guid> KnowledgeItemIds);

public interface ITaxonomyOutline
{
    /// <summary>Every live topic with its place in the hierarchy and its lessons.</summary>
    Task<IReadOnlyList<TopicOutline>> TopicsAsync(CancellationToken ct);

    Task<bool> TopicExistsAsync(Guid topicId, CancellationToken ct);
}
