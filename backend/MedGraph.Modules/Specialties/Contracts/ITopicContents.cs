namespace MedGraph.Modules.Specialties.Contracts;

public interface ITopicContents
{
    /// <summary>Concept ids listed in a live topic; empty when the topic does not exist.</summary>
    Task<IReadOnlyList<Guid>> GetKnowledgeIdsAsync(Guid topicId, CancellationToken ct);
}
