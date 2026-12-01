namespace MedGraph.Modules.Learning.Contracts;

public interface ILearningRecorder
{
    /// <summary>Adds a history entry that is saved by the caller.</summary>
    void QuizSubmitted(Guid userId, Guid attemptId);
}
