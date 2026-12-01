using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using MedGraph.Shared;

namespace MedGraph.Modules.Knowledge.Application;

public record LearningObjective(Guid? Id, string Text);
public record KeyConcept(Guid? Id, string Term, string Explanation, Guid? KnowledgeItemId);

/// <summary>Content schema version 1. Rich-text fields hold ProseMirror (Tiptap) JSON documents.</summary>
public record LessonContent(
    IReadOnlyList<LearningObjective>? LearningObjectives,
    JsonElement? Introduction,
    JsonElement? MainTheory,
    IReadOnlyList<KeyConcept>? KeyConcepts)
{
    public static readonly LessonContent Empty = new([], null, null, []);
}

public record ProcessedContent(string Json, string PlainText, bool HasMainTheory, IReadOnlyList<Guid> LinkedItemIds);

/// <summary>
/// Rebuilds lesson content from an allow-list. Anything not listed is rejected or dropped, so stored content can be
/// rendered without carrying markup or script supplied by a client.
/// </summary>
public static class LessonContentProcessor
{
    public const int MaxBytes = 1_000_000;
    private const int MaxDepth = 20;

    private static readonly HashSet<string> ContainerBlocks =
        ["paragraph", "heading", "bulletList", "orderedList", "listItem", "blockquote", "codeBlock",
         "table", "tableRow", "tableHeader", "tableCell"];

    private static readonly HashSet<string> SimpleMarks =
        ["bold", "italic", "underline", "strike", "code", "superscript", "subscript"];

    public static ProcessedContent Process(LessonContent content)
    {
        var text = new StringBuilder();
        var blockIds = new HashSet<string>();

        var objectives = new JsonArray();
        foreach (var objective in Limit(content.LearningObjectives, 30, "learningObjectives"))
        {
            var value = Required(objective.Text, 500, "learningObjectives");
            objectives.Add(new JsonObject { ["id"] = (objective.Id ?? Guid.CreateVersion7()).ToString(), ["text"] = value });
            text.AppendLine(value);
        }

        var introduction = Document(content.Introduction, "introduction", blockIds, text);
        var beforeTheory = text.Length;
        var theory = Document(content.MainTheory, "mainTheory", blockIds, text);
        var hasTheory = text.ToString(beforeTheory, text.Length - beforeTheory).Trim().Length > 0;

        var concepts = new JsonArray();
        var linked = new List<Guid>();
        foreach (var concept in Limit(content.KeyConcepts, 100, "keyConcepts"))
        {
            var term = Required(concept.Term, 200, "keyConcepts");
            var explanation = Required(concept.Explanation, 2000, "keyConcepts");
            if (concept.KnowledgeItemId is { } id) linked.Add(id);
            concepts.Add(new JsonObject
            {
                ["id"] = (concept.Id ?? Guid.CreateVersion7()).ToString(),
                ["term"] = term,
                ["explanation"] = explanation,
                ["knowledgeItemId"] = concept.KnowledgeItemId?.ToString(),
            });
            text.AppendLine(term).AppendLine(explanation);
        }

        var json = new JsonObject
        {
            ["learningObjectives"] = objectives,
            ["introduction"] = introduction,
            ["mainTheory"] = theory,
            ["keyConcepts"] = concepts,
        }.ToJsonString();

        if (Encoding.UTF8.GetByteCount(json) > MaxBytes)
        {
            throw AppException.Invalid("content", "The lesson is larger than 1 MB.");
        }

        return new ProcessedContent(json, text.ToString(), hasTheory, linked.Distinct().ToList());
    }

    public static LessonContent Parse(string json)
    {
        var parsed = JsonSerializer.Deserialize<LessonContent>(json, JsonSerializerOptions.Web);
        return parsed is null
            ? LessonContent.Empty
            : parsed with
            {
                LearningObjectives = parsed.LearningObjectives ?? [],
                KeyConcepts = parsed.KeyConcepts ?? [],
            };
    }

    private static IReadOnlyList<T> Limit<T>(IReadOnlyList<T>? list, int max, string field) =>
        list is null ? []
        : list.Count > max ? throw AppException.Invalid("content." + field, $"At most {max} entries.")
        : list.Any(x => x is null) ? throw AppException.Invalid("content." + field, "Entries must not be null.")
        : list;

    private static string Required(string? value, int max, string field)
    {
        var trimmed = value?.Trim();
        return trimmed is { Length: > 0 } && trimmed.Length <= max
            ? trimmed
            : throw AppException.Invalid("content." + field, $"Text is required and limited to {max} characters.");
    }

    private static JsonObject? Document(JsonElement? element, string field, HashSet<string> blockIds, StringBuilder text)
    {
        if (element is not { } value || value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined) return null;
        if (TypeOf(value, field) != "doc") throw Bad(field, "The document must start with a 'doc' node.");

        var doc = new JsonObject { ["type"] = "doc" };
        if (Children(value, field, 1, blockIds, text) is { } children) doc["content"] = children;
        return doc;
    }

    private static JsonArray? Children(JsonElement node, string field, int depth, HashSet<string> blockIds, StringBuilder text)
    {
        if (!node.TryGetProperty("content", out var content)) return null;
        if (content.ValueKind != JsonValueKind.Array) throw Bad(field, "'content' must be a list.");

        var result = new JsonArray();
        foreach (var child in content.EnumerateArray()) result.Add(Node(child, field, depth + 1, blockIds, text));
        return result;
    }

    private static JsonObject Node(JsonElement node, string field, int depth, HashSet<string> blockIds, StringBuilder text)
    {
        if (depth > MaxDepth) throw Bad(field, "The document is nested too deeply.");
        var type = TypeOf(node, field);

        if (type == "text") return TextNode(node, field, text);
        if (type == "hardBreak") return new JsonObject { ["type"] = type };
        if (type != "horizontalRule" && !ContainerBlocks.Contains(type))
        {
            throw Bad(field, $"The element '{Shorten(type)}' is not allowed.");
        }

        var attributes = new JsonObject { ["blockId"] = BlockId(node, blockIds) };
        if (type == "heading") attributes["level"] = Integer(node, "level", 1, 4, 2);
        if (type == "orderedList") attributes["start"] = Integer(node, "start", 1, 10_000, 1);
        if (type is "tableCell" or "tableHeader")
        {
            attributes["colspan"] = Integer(node, "colspan", 1, 50, 1);
            attributes["rowspan"] = Integer(node, "rowspan", 1, 50, 1);
        }

        var result = new JsonObject { ["type"] = type, ["attrs"] = attributes };
        if (type != "horizontalRule" && Children(node, field, depth, blockIds, text) is { } children)
        {
            result["content"] = children;
            text.AppendLine();
        }
        return result;
    }

    private static JsonObject TextNode(JsonElement node, string field, StringBuilder text)
    {
        if (!node.TryGetProperty("text", out var value) || value.ValueKind != JsonValueKind.String
            || value.GetString() is not { Length: > 0 } content)
        {
            throw Bad(field, "Text nodes need text.");
        }

        var result = new JsonObject { ["type"] = "text", ["text"] = content };
        text.Append(content);

        if (!node.TryGetProperty("marks", out var marks)) return result;
        if (marks.ValueKind != JsonValueKind.Array) throw Bad(field, "'marks' must be a list.");

        var clean = new JsonArray();
        foreach (var mark in marks.EnumerateArray())
        {
            var type = TypeOf(mark, field);
            if (SimpleMarks.Contains(type)) clean.Add(new JsonObject { ["type"] = type });
            else if (type == "link") clean.Add(Link(mark, field));
            else throw Bad(field, $"The style '{Shorten(type)}' is not allowed.");
        }
        result["marks"] = clean;
        return result;
    }

    private static JsonObject Link(JsonElement mark, string field)
    {
        if (mark.TryGetProperty("attrs", out var attributes) && attributes.ValueKind == JsonValueKind.Object
            && attributes.TryGetProperty("href", out var href) && href.ValueKind == JsonValueKind.String
            && Uri.TryCreate(href.GetString(), UriKind.Absolute, out var uri)
            && uri.Scheme is "https" or "mailto")
        {
            return new JsonObject { ["type"] = "link", ["attrs"] = new JsonObject { ["href"] = uri.AbsoluteUri } };
        }
        throw Bad(field, "Links must be https or mailto addresses.");
    }

    private static string TypeOf(JsonElement node, string field) =>
        node.ValueKind == JsonValueKind.Object && node.TryGetProperty("type", out var type)
            && type.ValueKind == JsonValueKind.String
            ? type.GetString()!
            : throw Bad(field, "Every element needs a type.");

    private static string BlockId(JsonElement node, HashSet<string> used)
    {
        if (node.TryGetProperty("attrs", out var attributes) && attributes.ValueKind == JsonValueKind.Object
            && attributes.TryGetProperty("blockId", out var id) && id.ValueKind == JsonValueKind.String
            && Guid.TryParse(id.GetString(), out var parsed) && used.Add(parsed.ToString()))
        {
            return parsed.ToString();
        }
        var created = Guid.CreateVersion7().ToString();
        used.Add(created);
        return created;
    }

    private static int Integer(JsonElement node, string name, int min, int max, int fallback) =>
        node.TryGetProperty("attrs", out var attributes) && attributes.ValueKind == JsonValueKind.Object
            && attributes.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number
            && value.TryGetInt32(out var number)
            ? Math.Clamp(number, min, max)
            : fallback;

    private static string Shorten(string value) => value.Length > 40 ? value[..40] : value;

    private static AppException Bad(string field, string message) => AppException.Invalid("content." + field, message);
}
