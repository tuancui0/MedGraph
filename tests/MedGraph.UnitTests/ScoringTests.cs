using MedGraph.Modules.Assessment.Application;
using MedGraph.Modules.Assessment.Domain;

namespace MedGraph.UnitTests;

public class ScoringTests
{
    private static SnapshotOption Option(bool correct = false, string text = "o") =>
        new(Guid.NewGuid(), text, Guid.NewGuid(), "m", correct);

    private static SnapshotQuestion Question(QuestionType type, int points, params SnapshotOption[] options) =>
        new(Guid.NewGuid(), type, "p", "e", points, null, options, null);

    private static AnswerResponse Chose(params SnapshotOption[] options) => new(options.Select(o => o.Id).ToList(), null, null);

    [Theory]
    [InlineData(QuestionType.SingleChoice)]
    [InlineData(QuestionType.TrueFalse)]
    public void A_single_answer_is_right_or_wrong(QuestionType type)
    {
        var (right, wrong) = (Option(true), Option());
        var question = Question(type, 3, right, wrong);

        Assert.Equal(new Mark(true, 3), Scoring.Score(question, Chose(right)));
        Assert.Equal(new Mark(false, 0), Scoring.Score(question, Chose(wrong)));
        Assert.Equal(new Mark(false, 0), Scoring.Score(question, Chose(right, wrong)));
        Assert.Equal(new Mark(false, 0), Scoring.Score(question, null));
    }

    [Fact]
    public void Multiple_choice_needs_exactly_the_correct_set()
    {
        var (a, b, c) = (Option(true), Option(true), Option());
        var question = Question(QuestionType.MultipleChoice, 2, a, b, c);

        Assert.Equal(2, Scoring.Score(question, Chose(b, a)).Points);
        Assert.Equal(0, Scoring.Score(question, Chose(a)).Points);
        Assert.Equal(0, Scoring.Score(question, Chose(a, b, c)).Points);
    }

    [Fact]
    public void Matching_awards_each_correct_pair_once()
    {
        var (a, b, c) = (Option(), Option(), Option());
        var question = Question(QuestionType.Matching, 2, a, b, c);
        AnswerResponse Pairs(params (SnapshotOption, SnapshotOption)[] pairs) =>
            new(null, pairs.Select(p => new MatchPair(p.Item1.Id, p.Item2.MatchId!.Value)).ToList(), null);

        Assert.Equal(new Mark(true, 2), Scoring.Score(question, Pairs((a, a), (b, b), (c, c))));
        Assert.Equal(new Mark(false, 0.67m), Scoring.Score(question, Pairs((a, a), (b, c), (c, b))));
        // Listing every combination does not help.
        Assert.Equal(0, Scoring.Score(question, Pairs((a, b), (a, a))).Points);
    }

    [Theory]
    [InlineData("  FIXTURE   answer ", true)]
    [InlineData("fixture answers", false)]
    [InlineData("", false)]
    [InlineData("ma", true)]
    [InlineData("má", false)]
    public void Fill_blank_ignores_case_and_spacing_but_not_diacritics(string given, bool correct)
    {
        var question = Question(QuestionType.FillBlank, 1, Option(true, "Fixture answer"), Option(true, "ma"));

        Assert.Equal(correct, Scoring.Score(question, new AnswerResponse(null, null, [given])).IsCorrect);
    }
}
