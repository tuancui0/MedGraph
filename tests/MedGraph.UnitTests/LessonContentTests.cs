using System.Text.Json;
using MedGraph.Modules.Knowledge.Application;
using MedGraph.Shared;

namespace MedGraph.UnitTests;

public class LessonContentTests
{
    private static JsonElement Json(string value) => JsonSerializer.Deserialize<JsonElement>(value);

    private static LessonContent Theory(string document) => new([], null, Json(document), []);

    private static string Paragraph(string inner) =>
        $$"""{"type":"doc","content":[{"type":"paragraph","content":[{{inner}}]}]}""";

    [Fact]
    public void Unknown_attributes_are_dropped_and_blocks_receive_stable_ids()
    {
        var first = LessonContentProcessor.Process(Theory(
            """{"type":"doc","content":[{"type":"paragraph","attrs":{"onclick":"x()","style":"a"},"content":[{"type":"text","text":"Hello","extra":1}]}]}"""));

        Assert.DoesNotContain("onclick", first.Json);
        Assert.DoesNotContain("style", first.Json);
        Assert.DoesNotContain("extra", first.Json);
        Assert.Contains("blockId", first.Json);
        Assert.True(first.HasMainTheory);
        Assert.Contains("Hello", first.PlainText);

        var second = LessonContentProcessor.Process(LessonContentProcessor.Parse(first.Json));
        Assert.Equal(first.Json, second.Json);
    }

    [Fact]
    public void Duplicate_block_ids_are_replaced()
    {
        var id = Guid.NewGuid().ToString();
        var result = LessonContentProcessor.Process(Theory(
            """{"type":"doc","content":[{"type":"paragraph","attrs":{"blockId":"ID"}},{"type":"paragraph","attrs":{"blockId":"ID"}}]}"""
                .Replace("ID", id)));

        Assert.Equal(1, result.Json.Split(id).Length - 1);
    }

    [Theory]
    [InlineData("""{"type":"doc","content":[{"type":"script"}]}""")]
    [InlineData("""{"type":"doc","content":[{"type":"image","attrs":{"src":"x"}}]}""")]
    [InlineData("""{"type":"paragraph"}""")]
    [InlineData("""{"type":"doc","content":"text"}""")]
    [InlineData("""{"type":"doc","content":[{"type":"text","text":""}]}""")]
    [InlineData("""[1,2]""")]
    public void Disallowed_structures_are_rejected(string document) =>
        Assert.Throws<AppException>(() => LessonContentProcessor.Process(Theory(document)));

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("JaVaScRiPt:alert(1)")]
    [InlineData("data:text/html;base64,AAAA")]
    [InlineData("http://example.test")]
    [InlineData("/relative")]
    public void Unsafe_links_are_rejected(string href) =>
        Assert.Throws<AppException>(() => LessonContentProcessor.Process(Theory(Paragraph(
            """{"type":"text","text":"x","marks":[{"type":"link","attrs":{"href":"HREF"}}]}""".Replace("HREF", href)))));

    [Fact]
    public void Https_links_are_kept_without_other_attributes()
    {
        var result = LessonContentProcessor.Process(Theory(Paragraph(
            """{"type":"text","text":"x","marks":[{"type":"link","attrs":{"href":"https://example.test/a","target":"_blank"}}]}""")));

        Assert.Contains("https://example.test/a", result.Json);
        Assert.DoesNotContain("target", result.Json);
    }

    [Fact]
    public void Deep_nesting_and_oversized_content_are_rejected()
    {
        var node = """{"type":"paragraph"}""";
        for (var i = 0; i < 25; i++) node = $$"""{"type":"blockquote","content":[{{node}}]}""";
        Assert.Throws<AppException>(() => LessonContentProcessor.Process(Theory($$"""{"type":"doc","content":[{{node}}]}""")));

        var huge = new string('a', LessonContentProcessor.MaxBytes);
        Assert.Throws<AppException>(() => LessonContentProcessor.Process(
            Theory(Paragraph($$"""{"type":"text","text":"{{huge}}"}"""))));
    }

    [Fact]
    public void An_empty_document_does_not_count_as_theory() =>
        Assert.False(LessonContentProcessor.Process(Theory("""{"type":"doc","content":[{"type":"paragraph"}]}""")).HasMainTheory);
}
