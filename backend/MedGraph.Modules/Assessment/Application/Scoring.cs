using System.Text;
using MedGraph.Modules.Assessment.Domain;

namespace MedGraph.Modules.Assessment.Application;

public record MatchPair(Guid OptionId, Guid MatchId);

/// <summary>An answer. Which field is used depends on the question type.</summary>
public record AnswerResponse(IReadOnlyList<Guid>? OptionIds, IReadOnlyList<MatchPair>? Pairs, IReadOnlyList<string>? Texts);

public record SnapshotOption(Guid Id, string Text, Guid? MatchId, string? MatchText, bool IsCorrect);

public record SnapshotQuestion(Guid Id, QuestionType Type, string Prompt, string Explanation, int Points,
    Guid? KnowledgeItemId, IReadOnlyList<SnapshotOption> Options, IReadOnlyList<Guid>? MatchOrder);

public record Snapshot(IReadOnlyList<SnapshotQuestion> Questions);

public record Mark(bool IsCorrect, decimal Points);

public static class Scoring
{
    /// <summary>Choice questions are all or nothing; matching earns points for each correct pair.</summary>
    public static Mark Score(SnapshotQuestion question, AnswerResponse? answer)
    {
        switch (question.Type)
        {
            case QuestionType.SingleChoice or QuestionType.MultipleChoice or QuestionType.TrueFalse:
            {
                var correct = question.Options.Where(o => o.IsCorrect).Select(o => o.Id).ToHashSet();
                var right = answer?.OptionIds is { Count: > 0 } chosen && correct.SetEquals(chosen);
                return new Mark(right, right ? question.Points : 0);
            }
            case QuestionType.Matching:
            {
                // Only the first pair given for an option counts, so listing every combination earns nothing extra.
                var chosen = (answer?.Pairs ?? []).DistinctBy(p => p.OptionId).ToDictionary(p => p.OptionId, p => p.MatchId);
                var hits = question.Options.Count(o => chosen.TryGetValue(o.Id, out var m) && m == o.MatchId);
                var points = Math.Round((decimal)question.Points * hits / question.Options.Count, 2);
                return new Mark(hits == question.Options.Count, points);
            }
            default:
            {
                var given = Fold(answer?.Texts?.FirstOrDefault());
                var right = given.Length > 0 && question.Options.Any(o => Fold(o.Text) == given);
                return new Mark(right, right ? question.Points : 0);
            }
        }
    }

    /// <summary>
    /// Ignores case and extra spacing but keeps diacritics, which distinguish words in many languages.
    /// </summary>
    public static string Fold(string? value) =>
        string.Join(' ', (value ?? "").Normalize(NormalizationForm.FormC)
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();
}
