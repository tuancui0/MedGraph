using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using MedGraph.Modules.Assessment.Application;
using MedGraph.Modules.Knowledge.Application;
using MedGraph.Modules.KnowledgeGraph.Application;
using MedGraph.Modules.Learning.Application;
using MedGraph.Modules.References.Application;
using MedGraph.Modules.Specialties.Application;

namespace MedGraph.IntegrationTests;

/// <summary>Walks every operation in the OpenAPI document, so new endpoints are covered automatically.</summary>
public class ApiSurfaceTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    private sealed record Operation(string Method, string Path, JsonElement Definition);

    private async Task<(JsonElement Document, List<Operation> Operations)> ContractAsync()
    {
        var document = await api.NewClient().GetOkAsync<JsonElement>("/swagger/v1/swagger.json");
        var operations = document.GetProperty("paths").EnumerateObject()
            .SelectMany(p => p.Value.EnumerateObject().Select(o => new Operation(o.Name.ToUpperInvariant(), p.Name, o.Value)))
            .ToList();
        return (document, operations);
    }

    private static string Fill(string path, Func<string, string> value) =>
        System.Text.RegularExpressions.Regex.Replace(path, @"\{(\w+)\}", m => value(m.Groups[1].Value));

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, string method, string url,
        string? body = null, string? etag = null, string contentType = "application/json")
    {
        var request = new HttpRequestMessage(new HttpMethod(method), url);
        if (body is not null) request.Content = new StringContent(body, Encoding.UTF8, contentType);
        if (etag is not null) request.Headers.TryAddWithoutValidation("If-Match", etag);
        return await client.SendAsync(request);
    }

    [Fact]
    public async Task Anonymous_callers_reach_only_the_sign_in_endpoints()
    {
        var (_, operations) = await ContractAsync();
        string[] open = ["/api/v1/auth/login", "/api/v1/auth/register", "/api/v1/auth/refresh", "/api/v1/auth/logout"];
        var client = api.NewClient();
        var leaks = new List<string>();

        foreach (var op in operations.Where(o => !open.Contains(o.Path)))
        {
            var response = await SendAsync(client, op.Method, Fill(op.Path, _ => Guid.NewGuid().ToString()), "{}");
            if (response.StatusCode != HttpStatusCode.Unauthorized) leaks.Add($"{op.Method} {op.Path} -> {(int)response.StatusCode}");
        }

        Assert.Empty(leaks);
        Assert.True(operations.Count > 100, $"Only {operations.Count} operations were found.");
    }

    /// <summary>Everything a signed-in student may call. Anything else must be refused.</summary>
    private static bool StudentMay(Operation op)
    {
        var path = op.Path["/api/v1/".Length..];
        var area = path.Split('/')[0];
        if (area is "auth" or "users" or "learning" or "bookmarks" or "notes" or "highlights") return true;
        if (area == "quizzes")
        {
            if (path.Contains("manage")) return false;
            return op.Method == "GET" || path.Contains("attempts");
        }
        if (op.Method != "GET") return false;
        return area switch
        {
            "specialties" or "subjects" or "chapters" or "topics" or "knowledge-types" or "unreviewed" => true,
            "knowledge" => path is "knowledge" or "knowledge/{idOrSlug}",
            "graph" => !path.StartsWith("graph/relations"),
            _ => false,
        };
    }

    [Fact]
    public async Task Students_are_refused_every_authoring_review_and_admin_operation()
    {
        var (_, operations) = await ContractAsync();
        var student = await api.RegisterAsync();
        var wrong = new List<string>();

        foreach (var op in operations.Where(o => !o.Path.Contains("/auth/")))
        {
            var response = await SendAsync(student.Client, op.Method, Fill(op.Path, _ => Guid.NewGuid().ToString()), "{}", "\"1\"");
            var refused = response.StatusCode == HttpStatusCode.Forbidden;
            if (refused == StudentMay(op)) wrong.Add($"{op.Method} {op.Path} -> {(int)response.StatusCode}");
        }

        Assert.Empty(wrong);
    }

    [Fact]
    public async Task Teachers_without_the_permission_cannot_review_or_administer()
    {
        var (_, operations) = await ContractAsync();
        var teacher = await api.TeacherAsync();
        var restricted = operations.Where(o => o.Path.StartsWith("/api/v1/admin/") || o.Path == "/api/v1/reviews/queue"
            || System.Text.RegularExpressions.Regex.IsMatch(o.Path, @"/(claim|approve|request-changes|reject|reopen|verify|publish)$"))
            .ToList();
        var allowed = new List<string>();

        foreach (var op in restricted)
        {
            var response = await SendAsync(teacher.Client, op.Method, Fill(op.Path, _ => Guid.NewGuid().ToString()), "{}", "\"1\"");
            if (response.StatusCode != HttpStatusCode.Forbidden) allowed.Add($"{op.Method} {op.Path} -> {(int)response.StatusCode}");
        }

        Assert.NotEmpty(restricted);
        Assert.Empty(allowed);
    }

    // ----- hostile input -----

    private async Task<Dictionary<string, Guid>> RealIdsAsync(TestUser admin)
    {
        var c = admin.Client;
        var (specialty, _) = await c.PostCreatedAsync<SpecialtyDto>("/api/v1/specialties", new { name = $"Fuzz {Guid.NewGuid():N}" });
        var (subject, _) = await c.PostCreatedAsync<SubjectDto>("/api/v1/subjects", new { specialtyId = specialty.Id, name = "S" });
        var (chapter, _) = await c.PostCreatedAsync<ChapterDto>("/api/v1/chapters", new { subjectId = subject.Id, name = "C" });
        var (topic, _) = await c.PostCreatedAsync<TopicDto>("/api/v1/topics", new { chapterId = chapter.Id, name = "T" });
        var types = await c.GetOkAsync<List<KnowledgeTypeDto>>("/api/v1/knowledge-types");
        var relationTypes = await c.GetOkAsync<List<RelationTypeDto>>("/api/v1/graph/relation-types");
        var (source, _) = await c.PostCreatedAsync<ReferenceDto>("/api/v1/references",
            new { type = "Website", title = $"Fuzz {Guid.NewGuid():N}", url = "https://example.test/f" });
        var (item, _) = await c.PostCreatedAsync<ManageKnowledgeDto>("/api/v1/knowledge",
            new { typeId = types[0].Id, name = $"Fuzz {Guid.NewGuid():N}" });
        var (other, _) = await c.PostCreatedAsync<ManageKnowledgeDto>("/api/v1/knowledge",
            new { typeId = types[0].Id, name = $"Fuzz {Guid.NewGuid():N}" });
        var (relation, _) = await c.PostCreatedAsync<RelationDto>("/api/v1/graph/relations", new
        {
            sourceItemId = item.Id, targetItemId = other.Id, relationTypeId = relationTypes[0].Id, certainty = "Established",
        });
        var (quiz, _) = await c.PostCreatedAsync<ManageQuiz>("/api/v1/quizzes", new { title = "Fuzz", passScorePercent = 50 });
        var note = Guid.NewGuid();

        return new Dictionary<string, Guid>
        {
            ["specialty"] = specialty.Id, ["subject"] = subject.Id, ["chapter"] = chapter.Id, ["topic"] = topic.Id,
            ["type"] = types[0].Id, ["relationType"] = relationTypes[0].Id, ["reference"] = source.Id, ["item"] = item.Id,
            ["other"] = other.Id, ["version"] = item.LatestVersion.Id, ["relation"] = relation.Relation.Id,
            ["quiz"] = quiz.Id, ["note"] = note, ["user"] = admin.Id,
        };
    }

    private static string PathValue(string path, string name, Dictionary<string, Guid> ids)
    {
        var area = path["/api/v1/".Length..];
        var key = name switch
        {
            "versionId" => "version",
            "knowledgeItemId" => "item",
            _ when area.StartsWith("specialties") => "specialty",
            _ when area.StartsWith("subjects") => "subject",
            _ when area.StartsWith("chapters") => "chapter",
            _ when area.StartsWith("topics") => "topic",
            _ when area.StartsWith("knowledge-types") => "type",
            _ when area.StartsWith("knowledge") || area.StartsWith("learning") || area.StartsWith("graph/nodes") => "item",
            _ when area.StartsWith("graph/relation-types") => "relationType",
            _ when area.StartsWith("graph/relations") => "relation",
            _ when area.StartsWith("references") => "reference",
            _ when area.StartsWith("quizzes") => "quiz",
            // Never deactivate or demote the account that is doing the probing.
            _ => "none",
        };
        return ids.TryGetValue(key, out var id) ? id.ToString() : Guid.NewGuid().ToString();
    }

    private static JsonNode? Sample(JsonElement document, JsonElement schema, Dictionary<string, Guid> ids, string name, int depth)
    {
        if (schema.TryGetProperty("$ref", out var reference))
        {
            var target = reference.GetString()!.Split('/')[^1];
            return Sample(document, document.GetProperty("components").GetProperty("schemas").GetProperty(target), ids, name, depth);
        }
        foreach (var combined in new[] { "allOf", "oneOf", "anyOf" })
        {
            if (schema.TryGetProperty(combined, out var list))
            {
                var first = list.EnumerateArray().FirstOrDefault(e => !e.TryGetProperty("type", out var t) || t.ToString() != "null");
                return first.ValueKind == JsonValueKind.Undefined ? null : Sample(document, first, ids, name, depth);
            }
        }
        if (schema.TryGetProperty("enum", out var values)) return JsonValue.Create(values[0].ToString());
        var type = schema.TryGetProperty("type", out var typed)
            ? typed.ValueKind == JsonValueKind.Array
                ? typed.EnumerateArray().Select(t => t.GetString()).First(t => t != "null")
                : typed.GetString()
            : "object";
        var format = schema.TryGetProperty("format", out var f) ? f.GetString() : null;

        switch (type)
        {
            case "integer": return JsonValue.Create(1);
            case "number": return JsonValue.Create(1);
            case "boolean": return JsonValue.Create(false);
            case "array":
                return depth > 4 ? new JsonArray()
                    : new JsonArray(Sample(document, schema.GetProperty("items"), ids, name.TrimEnd('s'), depth + 1));
            case "string":
                if (format == "uuid")
                {
                    var key = ids.Keys.FirstOrDefault(k => name.StartsWith(k, StringComparison.OrdinalIgnoreCase))
                        ?? (name.Contains("source") || name.Contains("knowledge") ? "item" : "other");
                    return JsonValue.Create(ids[key].ToString());
                }
                return JsonValue.Create(format == "date-time" ? "2099-01-01T00:00:00Z" : format == "date" ? "2020-01-01" : "x");
            default:
                var result = new JsonObject();
                if (depth <= 4 && schema.TryGetProperty("properties", out var properties))
                {
                    foreach (var p in properties.EnumerateObject())
                    {
                        result[p.Name] = Sample(document, p.Value, ids, p.Name, depth + 1);
                    }
                }
                return result;
        }
    }

    /// <summary>Copies of the body with one value, at any depth, replaced by something awkward.</summary>
    private static IEnumerable<string> Mutations(JsonNode body)
    {
        yield return body.ToJsonString();
        string[] replacements = ["null", "[null]", "\"\\u0000\"", "\"\"", "-2147483648", "99999999999", "{}", "[]",
            "\"" + new string('a', 20_000) + "\""];

        var paths = new List<List<object>>();
        void Walk(JsonNode? node, List<object> path)
        {
            if (path.Count > 0) paths.Add(path);
            if (node is JsonObject o) foreach (var p in o) Walk(p.Value, [.. path, p.Key]);
            if (node is JsonArray a) for (var i = 0; i < a.Count; i++) Walk(a[i], [.. path, i]);
        }
        Walk(body, []);

        foreach (var path in paths)
        {
            foreach (var replacement in replacements)
            {
                var copy = body.DeepClone();
                var parent = copy;
                foreach (var step in path.Take(path.Count - 1)) parent = step is string s ? parent![s]! : parent![(int)step]!;
                var value = JsonNode.Parse(replacement);
                if (path[^1] is string key) parent![key] = value;
                else parent![(int)path[^1]] = value;
                yield return copy.ToJsonString();
            }
        }
    }

    [Fact]
    public async Task Hostile_input_never_causes_a_server_error()
    {
        var (document, operations) = await ContractAsync();
        var admin = await api.AdminAsync();
        await (await admin.Client.PutAsJsonAsync($"/api/v1/admin/users/{admin.Id}/reviewer", new { isMedicalReviewer = true }))
            .ShouldBe(HttpStatusCode.OK);
        admin = await api.AdminAsync();
        var ids = await RealIdsAsync(admin);
        var failures = new SortedSet<string>();
        var sent = 0;

        async Task ProbeAsync(Operation op, string url, string? body, string? etag, string contentType = "application/json")
        {
            sent++;
            var response = await SendAsync(admin.Client, op.Method, url, body, etag, contentType);
            if ((int)response.StatusCode >= 500)
            {
                failures.Add($"{op.Method} {op.Path} -> {(int)response.StatusCode} for {(body is { Length: > 300 } ? body[..300] : body ?? url)}");
            }
        }

        // Reads first, then writes; deletions and role changes last so that fixtures survive.
        foreach (var op in operations.Where(o => !o.Path.Contains("/auth/") && !o.Path.EndsWith("/me/password"))
                     .OrderBy(o => o.Method switch { "GET" => 0, "PUT" => 1, "POST" => 2, _ => 3 }))
        {
            var url = Fill(op.Path, name => PathValue(op.Path, name, ids));

            if (op.Definition.TryGetProperty("parameters", out var parameters))
            {
                foreach (var parameter in parameters.EnumerateArray().Where(p => p.GetProperty("in").GetString() == "query"))
                {
                    var name = parameter.GetProperty("name").GetString();
                    foreach (var value in new[] { "%00", "-1", "999999999999999999", "abc", "%27%22%25_", new string('z', 3000), "" })
                    {
                        await ProbeAsync(op, $"{url}?{name}={value}&q=ab&rootId={ids["item"]}&from={ids["item"]}&to={ids["other"]}", null, null);
                    }
                }
            }
            if (op.Method == "GET") continue;

            // A current ETag lets the request travel beyond the version check.
            string? etag = null;
            var readable = url;
            while (etag is null && readable.Length > "/api/v1/".Length)
            {
                foreach (var candidate in new[] { readable + "/manage", readable })
                {
                    var current = await admin.Client.GetAsync(candidate);
                    if (current.IsSuccessStatusCode && current.Headers.ETag is { } tag) { etag = tag.Tag; break; }
                }
                readable = readable[..readable.LastIndexOf('/')];
            }
            etag ??= "\"1\"";

            foreach (var body in new[] { "", "{", "null", "[]", "\"text\"", "{}", "{\"\":1}" })
            {
                await ProbeAsync(op, url, body, etag);
            }
            await ProbeAsync(op, url, "plain", etag, "text/plain");
            await ProbeAsync(op, url, "{}", "not-a-version");

            if (op.Definition.TryGetProperty("requestBody", out var requestBody))
            {
                var schema = requestBody.GetProperty("content").GetProperty("application/json").GetProperty("schema");
                if (Sample(document, schema, ids, "body", 0) is { } sample)
                {
                    foreach (var body in Mutations(sample)) await ProbeAsync(op, url, body, etag);
                }
            }
        }

        Assert.True(failures.Count == 0, $"{failures.Count} server errors in {sent} requests:\n" + string.Join('\n', failures.Take(60)));
    }

    [Fact]
    public async Task Unknown_routes_methods_and_oversized_bodies_give_problem_details()
    {
        var student = await api.RegisterAsync();

        var missing = await student.Client.GetAsync("/api/v1/does-not-exist");
        await missing.ShouldBe(HttpStatusCode.NotFound);
        Assert.Equal("not_found", await missing.ErrorCodeAsync());
        await (await student.Client.DeleteAsync("/api/v1/knowledge-types")).ShouldBe(HttpStatusCode.MethodNotAllowed);

        var huge = await student.Client.PostAsync("/api/v1/notes",
            new StringContent("{\"body\":\"" + new string('a', 3_000_000) + "\"}", Encoding.UTF8, "application/json"));
        Assert.True((int)huge.StatusCode is 400 or 413, $"Got {(int)huge.StatusCode}");
        Assert.Equal("application/problem+json", huge.Content.Headers.ContentType?.MediaType);
    }

    // ----- simultaneous requests -----

    [Fact]
    public async Task Repeating_a_request_at_the_same_moment_is_harmless()
    {
        var author = await api.TeacherAsync();
        var reviewer = await api.TeacherAsync(reviewer: true);
        var student = await api.RegisterAsync();
        var types = await author.Client.GetOkAsync<List<KnowledgeTypeDto>>("/api/v1/knowledge-types");
        var (source, _) = await author.Client.PostCreatedAsync<ReferenceDto>("/api/v1/references",
            new { type = "Website", title = $"Race {Guid.NewGuid():N}", url = "https://example.test/r" });
        var (item, _) = await author.Client.PostCreatedAsync<ManageKnowledgeDto>("/api/v1/knowledge",
            new { typeId = types[0].Id, name = $"Race {Guid.NewGuid():N}" });
        var url = $"/api/v1/knowledge/{item.Id}/versions/{item.LatestVersion.Id}";
        var response = await author.Client.SendWithETagAsync(HttpMethod.Put, url,
            (await author.Client.GetAsync(url)).Headers.ETag!.Tag, new
            {
                title = "Race", summary = "s",
                content = new { mainTheory = new { type = "doc", content = new[] { new { type = "paragraph", content = new[] { new { type = "text", text = "x" } } } } } },
            });
        response = await author.Client.SendWithETagAsync(HttpMethod.Put, url + "/references", response.Headers.ETag!.Tag,
            new { references = new[] { new { referenceId = source.Id } } });
        foreach (var (who, action) in new[] { (author, "submit"), (reviewer, "claim"), (reviewer, "approve"), (reviewer, "publish") })
        {
            response = await who.Client.SendWithETagAsync(HttpMethod.Post, $"{url}/{action}", response.Headers.ETag!.Tag);
            await response.ShouldBe(HttpStatusCode.OK);
        }

        static async Task AllSucceedAsync(string what, Func<Task<HttpResponseMessage>> send)
        {
            var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => send()));
            var failed = results.Where(r => !r.IsSuccessStatusCode).Select(r => (int)r.StatusCode).ToList();
            Assert.True(failed.Count == 0, $"{what}: {failed.Count} of 6 failed with {string.Join(',', failed)}");
        }

        await AllSucceedAsync("view", () => student.Client.PutAsync($"/api/v1/learning/knowledge/{item.Id}/view", null));
        var second = await api.RegisterAsync();
        await AllSucceedAsync("complete", () => second.Client.PutAsync($"/api/v1/learning/knowledge/{item.Id}/completion", null));
        await AllSucceedAsync("bookmark", () => student.Client.PutAsync($"/api/v1/bookmarks/{item.Id}", null));
        await AllSucceedAsync("unbookmark", () => student.Client.DeleteAsync($"/api/v1/bookmarks/{item.Id}"));
        await AllSucceedAsync("sign in", () => api.NewClient().PostAsJsonAsync("/api/v1/auth/login",
            new { email = student.Email, password = ApiFixture.Password }));

        // A mistyped password beforehand must not make the correct, repeated sign-in collide with itself.
        await api.NewClient().PostAsJsonAsync("/api/v1/auth/login", new { email = student.Email, password = "Wrong-Passw0rd" });
        await AllSucceedAsync("sign in after a failure", () => api.NewClient().PostAsJsonAsync("/api/v1/auth/login",
            new { email = student.Email, password = ApiFixture.Password }));

        var (quiz, etag) = await author.Client.PostCreatedAsync<ManageQuiz>("/api/v1/quizzes", new { title = "Race", passScorePercent = 50 });
        var quizUrl = $"/api/v1/quizzes/{quiz.Id}";
        response = await author.Client.SendWithETagAsync(HttpMethod.Put, quizUrl + "/questions", etag, new
        {
            questions = new[] { new { type = "FillBlank", prompt = "p", explanation = "e", points = 1,
                options = new[] { new { text = "a", isCorrect = true } } } },
        });
        response = await author.Client.SendWithETagAsync(HttpMethod.Post, quizUrl + "/submit", response.Headers.ETag!.Tag);
        await (await reviewer.Client.SendWithETagAsync(HttpMethod.Post, quizUrl + "/publish", response.Headers.ETag!.Tag))
            .ShouldBe(HttpStatusCode.OK);

        await AllSucceedAsync("start quiz", () => student.Client.PostAsync(quizUrl + "/attempts", null));
        var attempt = await (await student.Client.PostAsync(quizUrl + "/attempts", null)).ReadAsync<AttemptView>();
        await AllSucceedAsync("save answer", () => student.Client.PutAsJsonAsync(
            $"/api/v1/quizzes/attempts/{attempt.AttemptId}/answers/{attempt.Questions![0].Id}", new { texts = new[] { "a" } }));

        var state = await student.Client.GetOkAsync<ViewerState>($"/api/v1/learning/knowledge/{item.Id}");
        Assert.False(state.IsBookmarked);
    }
}
