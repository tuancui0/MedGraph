using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MedGraph.Modules.Knowledge.Application;
using MedGraph.Modules.Knowledge.Domain;
using MedGraph.Modules.References.Application;
using MedGraph.Modules.Specialties.Application;
using MedGraph.Shared;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MedGraph.IntegrationTests;

public class KnowledgeTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    // All content is synthetic nonsense: tests never state medical facts.
    private static string Name(string prefix = "Fixture concept") => $"{prefix} {Guid.NewGuid():N}";

    private static object Doc(string text) => new
    {
        type = "doc",
        content = new[] { new { type = "paragraph", content = new[] { new { type = "text", text } } } },
    };

    private static object Content(string theory) => new { mainTheory = Doc(theory), keyConcepts = Array.Empty<object>() };

    private sealed record Team(TestUser Admin, TestUser Author, TestUser Reviewer, TestUser Student, Guid TypeId);

    private async Task<Team> TeamAsync()
    {
        var author = await api.TeacherAsync();
        var types = await author.Client.GetOkAsync<List<KnowledgeTypeDto>>("/api/v1/knowledge-types");
        return new Team(await api.AdminAsync(), author, await api.TeacherAsync(reviewer: true), await api.RegisterAsync(),
            types.Single(t => t.Code == "Concept").Id);
    }

    /// <summary>A concept with one version, tracked together with the latest ETag.</summary>
    private sealed class Draft
    {
        public required Guid ItemId { get; init; }
        public required Guid VersionId { get; init; }
        public required string ETag { get; set; }
        public string Url => $"/api/v1/knowledge/{ItemId}/versions/{VersionId}";

        public async Task<HttpResponseMessage> DoAsync(TestUser user, string action, object? body = null)
        {
            var response = await user.Client.SendWithETagAsync(HttpMethod.Post, $"{Url}/{action}", ETag, body);
            if (response.Headers.ETag is { } tag) ETag = tag.Tag;
            return response;
        }

        public async Task<HttpResponseMessage> PutAsync(TestUser user, string suffix, object body)
        {
            var response = await user.Client.SendWithETagAsync(HttpMethod.Put, Url + suffix, ETag, body);
            if (response.Headers.ETag is { } tag) ETag = tag.Tag;
            return response;
        }
    }

    private static async Task<Draft> OpenDraftAsync(TestUser user, Guid itemId, Guid versionId)
    {
        var response = await user.Client.GetAsync($"/api/v1/knowledge/{itemId}/versions/{versionId}");
        await response.ShouldBe(HttpStatusCode.OK);
        return new Draft { ItemId = itemId, VersionId = versionId, ETag = response.Headers.ETag!.Tag };
    }

    private static async Task<Draft> CreateAsync(Team team, string? name = null, object? extra = null)
    {
        var (item, _) = await team.Author.Client.PostCreatedAsync<ManageKnowledgeDto>("/api/v1/knowledge",
            extra ?? new { typeId = team.TypeId, name = name ?? Name() });
        return await OpenDraftAsync(team.Author, item.Id, item.LatestVersion.Id);
    }

    private static async Task<Guid> CiteAsync(Team team, Draft draft)
    {
        var (source, _) = await team.Author.Client.PostCreatedAsync<ReferenceDto>("/api/v1/references",
            new { type = "Website", title = Name("Fixture source"), url = "https://example.test/s" });
        await (await draft.PutAsync(team.Author, "/references",
            new { references = new[] { new { referenceId = source.Id, locator = "p. 1" } } })).ShouldBe(HttpStatusCode.OK);
        return source.Id;
    }

    private static async Task<Guid> WriteAsync(Team team, Draft draft, string theory = "Synthetic theory text.", string? title = null)
    {
        await (await draft.PutAsync(team.Author, "",
            new { title = title ?? Name("Title"), summary = "Synthetic summary.", content = Content(theory) }))
            .ShouldBe(HttpStatusCode.OK);
        return await CiteAsync(team, draft);
    }

    private static async Task PublishAsync(Team team, Draft draft)
    {
        await (await draft.DoAsync(team.Author, "submit")).ShouldBe(HttpStatusCode.OK);
        await (await draft.DoAsync(team.Reviewer, "claim")).ShouldBe(HttpStatusCode.OK);
        await (await draft.DoAsync(team.Reviewer, "approve")).ShouldBe(HttpStatusCode.OK);
        await (await draft.DoAsync(team.Reviewer, "publish")).ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Content_reaches_students_only_after_independent_approval_and_publication()
    {
        var team = await TeamAsync();
        var draft = await CreateAsync(team);
        await WriteAsync(team, draft);
        var publicUrl = $"/api/v1/knowledge/{draft.ItemId}";

        await (await team.Student.Client.GetAsync(publicUrl)).ShouldBe(HttpStatusCode.NotFound);
        await (await draft.DoAsync(team.Author, "submit")).ShouldBe(HttpStatusCode.OK);
        await (await draft.DoAsync(team.Reviewer, "claim")).ShouldBe(HttpStatusCode.OK);
        await (await draft.DoAsync(team.Reviewer, "approve", new { comment = "Checked." })).ShouldBe(HttpStatusCode.OK);
        await (await team.Student.Client.GetAsync(publicUrl)).ShouldBe(HttpStatusCode.NotFound);

        var published = await draft.DoAsync(team.Reviewer, "publish",
            new { reviewDueAt = DateTimeOffset.UtcNow.AddYears(1) });
        await published.ShouldBe(HttpStatusCode.OK);
        var version = await published.ReadAsync<VersionDto>();
        Assert.Equal(VersionStatus.Published, version.Status);
        Assert.Equal([ReviewDecision.Claimed, ReviewDecision.Approved, ReviewDecision.Published],
            version.Reviews.Select(r => r.Decision));

        var lesson = await team.Student.Client.GetOkAsync<KnowledgeDetail>(publicUrl);
        Assert.Equal("reviewer", lesson.Version.ApprovedBy);
        Assert.Equal("p. 1", lesson.References.Single().Locator);
        Assert.Contains("Synthetic theory text.", lesson.Content.MainTheory!.Value.GetRawText());
        await team.Student.Client.GetOkAsync<KnowledgeDetail>($"/api/v1/knowledge/{lesson.Slug}");
        Assert.True(await api.QueryAsync(db => db.AuditLogs.AnyAsync(a =>
            a.Action == "knowledge.published" && a.EntityId == draft.ItemId && a.ActorId == team.Reviewer.Id)));
    }

    [Fact]
    public async Task Unreviewed_lessons_are_readable_only_while_an_administrator_allows_it()
    {
        var team = await TeamAsync();
        var draft = await CreateAsync(team);
        await WriteAsync(team, draft);
        const string access = "/api/v1/unreviewed/access";
        var lessons = "/api/v1/unreviewed/lessons?pageSize=100";
        var one = $"/api/v1/unreviewed/lessons/{draft.ItemId}";
        async Task<bool> ListedAsync() => (await team.Student.Client.GetOkAsync<PagedResult<UnreviewedLessonRow>>(lessons))
            .Items.Any(x => x.Id == draft.ItemId);
        async Task SwitchAsync(bool enabled) => await (await team.Admin.Client.PutAsJsonAsync(access, new { enabled }))
            .ShouldBe(HttpStatusCode.OK);

        // Off until chosen, and only an administrator may choose.
        Assert.False((await team.Student.Client.GetOkAsync<UnreviewedAccess>(access)).Enabled);
        await (await draft.DoAsync(team.Author, "submit")).ShouldBe(HttpStatusCode.OK);
        await (await team.Student.Client.GetAsync(lessons)).ShouldBe(HttpStatusCode.NotFound);
        await (await team.Student.Client.GetAsync(one)).ShouldBe(HttpStatusCode.NotFound);
        await (await team.Reviewer.Client.PutAsJsonAsync(access, new { enabled = true })).ShouldBe(HttpStatusCode.Forbidden);

        await SwitchAsync(true);
        Assert.True(await ListedAsync());
        var response = await team.Student.Client.GetAsync(one);
        await response.ShouldBe(HttpStatusCode.OK);
        var lesson = await response.ReadAsync<UnreviewedLesson>();
        Assert.Equal("p. 1", lesson.References.Single().Locator);
        // Reading here publishes nothing.
        await (await team.Student.Client.GetAsync($"/api/v1/knowledge/{draft.ItemId}")).ShouldBe(HttpStatusCode.NotFound);

        // Work returned to its author disappears again.
        await (await draft.DoAsync(team.Reviewer, "claim")).ShouldBe(HttpStatusCode.OK);
        Assert.True(await ListedAsync());
        await (await draft.DoAsync(team.Reviewer, "request-changes", new { comment = "Synthetic comment." }))
            .ShouldBe(HttpStatusCode.OK);
        Assert.False(await ListedAsync());
        await (await team.Student.Client.GetAsync(one)).ShouldBe(HttpStatusCode.NotFound);

        // Published lessons belong to the library, and so do their pending revisions.
        await PublishAsync(team, draft);
        Assert.False(await ListedAsync());

        await SwitchAsync(false);
        await (await team.Student.Client.GetAsync(lessons)).ShouldBe(HttpStatusCode.NotFound);
        Assert.Equal(2, await api.QueryAsync(db => db.AuditLogs.CountAsync(a =>
            a.ActorId == team.Admin.Id && a.Action.StartsWith("unreviewed_access."))));
    }

    [Fact]
    public async Task Students_cannot_reach_any_management_endpoint()
    {
        var team = await TeamAsync();
        var draft = await CreateAsync(team);
        var urls = new[]
        {
            "/api/v1/knowledge/manage", $"/api/v1/knowledge/{draft.ItemId}/manage",
            $"/api/v1/knowledge/{draft.ItemId}/versions", draft.Url, "/api/v1/reviews/queue",
        };

        foreach (var url in urls) await (await team.Student.Client.GetAsync(url)).ShouldBe(HttpStatusCode.Forbidden);
        await (await draft.DoAsync(team.Student, "submit")).ShouldBe(HttpStatusCode.Forbidden);
        await (await team.Student.Client.PostAsJsonAsync("/api/v1/knowledge", new { typeId = team.TypeId, name = Name() }))
            .ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Review_requires_permission_and_independence()
    {
        var team = await TeamAsync();
        var draft = await CreateAsync(team);
        await WriteAsync(team, draft);
        await (await draft.DoAsync(team.Author, "submit")).ShouldBe(HttpStatusCode.OK);

        // A teacher without the permission, and an admin without it, cannot review.
        await (await draft.DoAsync(team.Author, "claim")).ShouldBe(HttpStatusCode.Forbidden);
        await (await draft.DoAsync(team.Admin, "claim")).ShouldBe(HttpStatusCode.Forbidden);

        // A reviewer who edited the draft cannot review it.
        var other = await api.TeacherAsync(reviewer: true);
        var own = await CreateAsync(team with { Author = other });
        await WriteAsync(team with { Author = other }, own);
        await (await own.DoAsync(other, "submit")).ShouldBe(HttpStatusCode.OK);
        var self = await own.DoAsync(other, "claim");
        await self.ShouldBe(HttpStatusCode.UnprocessableEntity);
        Assert.Equal("self_approval_forbidden", await self.ErrorCodeAsync());

        var queue = await other.Client.GetOkAsync<PagedResult<ReviewQueueItem>>("/api/v1/reviews/queue?pageSize=100");
        Assert.Contains(queue.Items, i => i.VersionId == draft.VersionId);
        Assert.DoesNotContain(queue.Items, i => i.VersionId == own.VersionId);

        // The database refuses self-approval even if application checks were bypassed.
        var error = await Assert.ThrowsAsync<PostgresException>(() => api.ExecuteSqlAsync(
            $"UPDATE knowledge_versions SET approved_by = '{team.Author.Id}' WHERE id = '{draft.VersionId}'"));
        Assert.Equal("ck_knowledge_versions_independent_approval", error.ConstraintName);
    }

    [Fact]
    public async Task Invalid_transitions_and_missing_requirements_are_refused()
    {
        var team = await TeamAsync();
        var draft = await CreateAsync(team);

        var empty = await draft.DoAsync(team.Author, "submit");
        await empty.ShouldBe(HttpStatusCode.UnprocessableEntity);
        Assert.Equal("content_incomplete", await empty.ErrorCodeAsync());

        await (await draft.PutAsync(team.Author, "",
            new { title = "t", summary = "s", content = Content("x") })).ShouldBe(HttpStatusCode.OK);
        await (await draft.DoAsync(team.Author, "submit")).ShouldBe(HttpStatusCode.OK);

        await (await draft.DoAsync(team.Reviewer, "approve")).ShouldBe(HttpStatusCode.Conflict);
        await (await draft.DoAsync(team.Reviewer, "publish")).ShouldBe(HttpStatusCode.Conflict);
        await (await draft.DoAsync(team.Reviewer, "claim")).ShouldBe(HttpStatusCode.OK);

        var uncited = await draft.DoAsync(team.Reviewer, "approve");
        await uncited.ShouldBe(HttpStatusCode.UnprocessableEntity);
        Assert.Equal("reference_required", await uncited.ErrorCodeAsync());

        var locked = await draft.PutAsync(team.Author, "", new { title = "t2", summary = "s", content = Content("y") });
        await locked.ShouldBe(HttpStatusCode.Conflict);

        await (await draft.DoAsync(team.Reviewer, "request-changes", new { comment = "" })).ShouldBe(HttpStatusCode.BadRequest);
        var returned = await draft.DoAsync(team.Reviewer, "request-changes", new { comment = "Add a source." });
        await returned.ShouldBe(HttpStatusCode.OK);
        Assert.Equal(VersionStatus.Draft, (await returned.ReadAsync<VersionDto>()).Status);
    }

    [Fact]
    public async Task Writes_need_the_current_etag_and_drafts_belong_to_their_author()
    {
        var team = await TeamAsync();
        var draft = await CreateAsync(team);
        var stale = draft.ETag;
        var body = new { title = "t", summary = "s", content = Content("x") };

        await (await team.Author.Client.SendWithETagAsync(HttpMethod.Put, draft.Url, null, body))
            .ShouldBe(HttpStatusCode.PreconditionRequired);
        await (await draft.PutAsync(team.Author, "", body)).ShouldBe(HttpStatusCode.OK);
        await (await team.Author.Client.SendWithETagAsync(HttpMethod.Put, draft.Url, stale, body))
            .ShouldBe(HttpStatusCode.PreconditionFailed);

        // Changing only the citations also changes the ETag.
        var before = draft.ETag;
        await CiteAsync(team, draft);
        Assert.NotEqual(before, draft.ETag);

        var colleague = await api.TeacherAsync();
        await (await draft.PutAsync(colleague, "", body)).ShouldBe(HttpStatusCode.Forbidden);
        await (await draft.PutAsync(team.Admin, "", body)).ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Editing_published_content_keeps_the_old_version_visible_until_replaced()
    {
        var team = await TeamAsync();
        var draft = await CreateAsync(team);
        await WriteAsync(team, draft, "First edition text.", "First title");
        await PublishAsync(team, draft);

        var created = await team.Author.Client.PostAsync($"/api/v1/knowledge/{draft.ItemId}/versions", null);
        await created.ShouldBe(HttpStatusCode.Created);
        var second = await created.ReadAsync<VersionDto>();
        Assert.Equal(2, second.Number);
        Assert.Single(second.References);
        await (await team.Author.Client.PostAsync($"/api/v1/knowledge/{draft.ItemId}/versions", null))
            .ShouldBe(HttpStatusCode.Conflict);

        var revision = await OpenDraftAsync(team.Author, draft.ItemId, second.Id);
        await (await revision.PutAsync(team.Author, "",
            new { title = "Second title", summary = "s", content = Content("Second edition text.") }))
            .ShouldBe(HttpStatusCode.OK);

        var url = $"/api/v1/knowledge/{draft.ItemId}";
        Assert.Equal("First title", (await team.Student.Client.GetOkAsync<KnowledgeDetail>(url)).Title);

        await PublishAsync(team, revision);

        var lesson = await team.Student.Client.GetOkAsync<KnowledgeDetail>(url);
        Assert.Equal(("Second title", 2), (lesson.Title, lesson.Version.Number));
        var history = await team.Author.Client.GetOkAsync<List<VersionSummary>>(url + "/versions");
        Assert.Equal([VersionStatus.Published, VersionStatus.Superseded], history.Select(v => v.Status));

        var again = await OpenDraftAsync(team.Reviewer, draft.ItemId, revision.VersionId);
        await (await again.DoAsync(team.Reviewer, "publish")).ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Simultaneous_publication_succeeds_exactly_once()
    {
        var team = await TeamAsync();
        var draft = await CreateAsync(team);
        await WriteAsync(team, draft);
        await (await draft.DoAsync(team.Author, "submit")).ShouldBe(HttpStatusCode.OK);
        await (await draft.DoAsync(team.Reviewer, "claim")).ShouldBe(HttpStatusCode.OK);
        await (await draft.DoAsync(team.Reviewer, "approve")).ShouldBe(HttpStatusCode.OK);

        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ =>
            team.Reviewer.Client.SendWithETagAsync(HttpMethod.Post, draft.Url + "/publish", draft.ETag)));

        Assert.Single(responses, r => r.IsSuccessStatusCode);
        Assert.All(responses.Where(r => !r.IsSuccessStatusCode), r =>
            Assert.Contains((int)r.StatusCode, new[] { 409, 412 }));
        Assert.Equal(1, await api.QueryAsync(db => db.KnowledgeVersions.CountAsync(v =>
            v.KnowledgeItemId == draft.ItemId && v.Status == VersionStatus.Published)));
    }

    [Fact]
    public async Task Library_search_and_filters_cover_published_content_only()
    {
        var team = await TeamAsync();
        var (specialty, _) = await team.Admin.Client.PostCreatedAsync<SpecialtyDto>("/api/v1/specialties",
            new { name = Name("Fixture specialty") });
        var token = "zq" + Guid.NewGuid().ToString("N")[..10];
        var published = await CreateAsync(team, extra: new
        {
            typeId = team.TypeId, name = $"Searchable {token}", aliases = new[] { $"alias{token}" },
            specialtyIds = new[] { specialty.Id }, primarySpecialtyId = specialty.Id,
        });
        await WriteAsync(team, published, $"Body mentions thân{token} here.", $"Searchable {token}");
        await PublishAsync(team, published);
        var hidden = await CreateAsync(team, $"Hidden {token}");
        await WriteAsync(team, hidden, $"Body mentions thân{token} too.");

        foreach (var query in new[] { token, $"alias{token}", $"than{token}", token[..6] })
        {
            var page = await team.Student.Client.GetOkAsync<PagedResult<KnowledgeSummary>>($"/api/v1/knowledge?q={query}");
            Assert.Equal(published.ItemId, Assert.Single(page.Items).Id);
        }

        var filtered = await team.Student.Client.GetOkAsync<PagedResult<KnowledgeSummary>>(
            $"/api/v1/knowledge?specialtyId={specialty.Id}&typeId={team.TypeId}");
        Assert.True(Assert.Single(filtered.Items).Specialties.Single().IsPrimary);
        var none = await team.Student.Client.GetOkAsync<PagedResult<KnowledgeSummary>>($"/api/v1/knowledge?topicId={Guid.NewGuid()}");
        Assert.Empty(none.Items);
    }

    [Fact]
    public async Task Duplicate_concepts_are_blocked_and_similar_names_are_suggested()
    {
        var team = await TeamAsync();
        var name = Name("Duplicate probe");
        var draft = await CreateAsync(team, name);

        var duplicate = await team.Author.Client.PostAsJsonAsync("/api/v1/knowledge",
            new { typeId = team.TypeId, name = "  " + name.ToUpperInvariant() });
        await duplicate.ShouldBe(HttpStatusCode.Conflict);
        Assert.Equal("duplicate_concept", await duplicate.ErrorCodeAsync());

        var similar = await team.Author.Client.GetOkAsync<List<DuplicateCandidate>>(
            $"/api/v1/knowledge/duplicates?name={Uri.EscapeDataString(name)}");
        Assert.Contains(similar, c => c.Id == draft.ItemId);
    }

    [Fact]
    public async Task Identity_of_published_concepts_is_changed_only_by_reviewers_or_admins()
    {
        var team = await TeamAsync();
        var draft = await CreateAsync(team);
        var url = $"/api/v1/knowledge/{draft.ItemId}";

        async Task<HttpResponseMessage> RenameAsync(TestUser user, string? slug = null)
        {
            var current = await user.Client.GetAsync(url + "/manage");
            return await user.Client.SendWithETagAsync(HttpMethod.Put, url, current.Headers.ETag!.Tag,
                new { typeId = team.TypeId, name = Name("Renamed"), slug, aliases = new[] { "one", "two" } });
        }

        await (await RenameAsync(team.Author)).ShouldBe(HttpStatusCode.OK);
        await (await RenameAsync(team.Author)).ShouldBe(HttpStatusCode.OK);

        var refreshed = await OpenDraftAsync(team.Author, draft.ItemId, draft.VersionId);
        await WriteAsync(team, refreshed);
        await (await refreshed.DoAsync(team.Author, "submit")).ShouldBe(HttpStatusCode.OK);
        await (await RenameAsync(team.Author)).ShouldBe(HttpStatusCode.Forbidden);

        await (await refreshed.DoAsync(team.Reviewer, "claim")).ShouldBe(HttpStatusCode.OK);
        await (await refreshed.DoAsync(team.Reviewer, "approve")).ShouldBe(HttpStatusCode.OK);
        await (await refreshed.DoAsync(team.Admin, "publish")).ShouldBe(HttpStatusCode.OK);

        await (await RenameAsync(team.Author)).ShouldBe(HttpStatusCode.Forbidden);
        await (await RenameAsync(team.Reviewer)).ShouldBe(HttpStatusCode.OK);
        var moved = await RenameAsync(team.Admin, "a-new-address");
        await moved.ShouldBe(HttpStatusCode.UnprocessableEntity);
        Assert.Equal("slug_locked", await moved.ErrorCodeAsync());
    }

    [Fact]
    public async Task Cited_sources_are_protected()
    {
        var team = await TeamAsync();
        var draft = await CreateAsync(team);
        var sourceId = await WriteAsync(team, draft);
        var url = $"/api/v1/references/{sourceId}";
        var body = new { type = "Website", title = "Changed", url = "https://example.test/changed" };

        async Task<HttpResponseMessage> EditAsync(TestUser user)
        {
            var current = await user.Client.GetAsync(url);
            return await user.Client.SendWithETagAsync(HttpMethod.Put, url, current.Headers.ETag!.Tag, body);
        }

        await (await team.Admin.Client.DeleteAsync(url)).ShouldBe(HttpStatusCode.Conflict);
        await (await EditAsync(team.Author)).ShouldBe(HttpStatusCode.OK);

        var current = await OpenDraftAsync(team.Author, draft.ItemId, draft.VersionId);
        await PublishAsync(team, current);
        await (await EditAsync(team.Author)).ShouldBe(HttpStatusCode.Forbidden);
        await (await EditAsync(team.Reviewer)).ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Topics_show_students_published_lessons_in_order_and_archiving_hides_them()
    {
        var team = await TeamAsync();
        var (specialty, _) = await team.Admin.Client.PostCreatedAsync<SpecialtyDto>("/api/v1/specialties", new { name = Name("S") });
        var (subject, _) = await team.Admin.Client.PostCreatedAsync<SubjectDto>("/api/v1/subjects",
            new { specialtyId = specialty.Id, name = "S" });
        var (chapter, _) = await team.Author.Client.PostCreatedAsync<ChapterDto>("/api/v1/chapters",
            new { subjectId = subject.Id, name = "C" });
        var (topic, etag) = await team.Author.Client.PostCreatedAsync<TopicDto>("/api/v1/topics",
            new { chapterId = chapter.Id, name = "T" });
        var published = await CreateAsync(team);
        await WriteAsync(team, published);
        await PublishAsync(team, published);
        var unpublished = await CreateAsync(team);

        var url = $"/api/v1/topics/{topic.Id}";
        await (await team.Author.Client.SendWithETagAsync(HttpMethod.Put, url + "/knowledge", etag,
            new { knowledgeItemIds = new[] { unpublished.ItemId, published.ItemId } })).ShouldBe(HttpStatusCode.OK);

        var forStudent = await team.Student.Client.GetOkAsync<TopicDetail>(url);
        Assert.Equal(published.ItemId, Assert.Single(forStudent.Lessons).Id);
        Assert.Null(forStudent.Entries);
        var forAuthor = await team.Author.Client.GetOkAsync<TopicDetail>(url);
        Assert.Equal([unpublished.ItemId, published.ItemId], forAuthor.Entries!.Select(e => e.Id));

        await (await team.Admin.Client.DeleteAsync($"/api/v1/knowledge/{published.ItemId}")).ShouldBe(HttpStatusCode.NoContent);
        Assert.Empty((await team.Student.Client.GetOkAsync<TopicDetail>(url)).Lessons);
        await (await team.Student.Client.GetAsync($"/api/v1/knowledge/{published.ItemId}")).ShouldBe(HttpStatusCode.NotFound);
        await (await team.Author.Client.PostAsync($"/api/v1/knowledge/{published.ItemId}/versions", null))
            .ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Unsafe_content_is_rejected()
    {
        var team = await TeamAsync();
        var draft = await CreateAsync(team);
        var script = JsonSerializer.Deserialize<JsonElement>(
            """{"type":"doc","content":[{"type":"paragraph","content":[{"type":"text","text":"x","marks":[{"type":"link","attrs":{"href":"javascript:alert(1)"}}]}]}]}""");

        var response = await draft.PutAsync(team.Author, "",
            new { title = "t", summary = "s", content = new { mainTheory = script } });

        await response.ShouldBe(HttpStatusCode.BadRequest);
        Assert.Contains("content.mainTheory", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Knowledge_types_are_configurable_by_admins()
    {
        var team = await TeamAsync();
        var code = "T" + Guid.NewGuid().ToString("N")[..8];
        var body = new { code, name = "Fixture type", colorToken = "blue", icon = "circle" };

        await (await team.Author.Client.PostAsJsonAsync("/api/v1/knowledge-types", body)).ShouldBe(HttpStatusCode.Forbidden);
        var (type, etag) = await team.Admin.Client.PostCreatedAsync<KnowledgeTypeDto>("/api/v1/knowledge-types", body);
        await (await team.Admin.Client.SendWithETagAsync(HttpMethod.Put, $"/api/v1/knowledge-types/{type.Id}", etag,
            new { code, name = "Retired", colorToken = "blue", icon = "circle", isActive = false })).ShouldBe(HttpStatusCode.OK);

        await (await team.Author.Client.PostAsJsonAsync("/api/v1/knowledge", new { typeId = type.Id, name = Name() }))
            .ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Swagger_describes_the_implemented_modules_and_health_checks_pass()
    {
        var client = api.NewClient();

        var swagger = await client.GetOkAsync<JsonElement>("/swagger/v1/swagger.json");
        var paths = swagger.GetProperty("paths").EnumerateObject().Select(p => p.Name).ToList();
        foreach (var path in new[]
        {
            "/api/v1/auth/login", "/api/v1/admin/users", "/api/v1/specialties", "/api/v1/topics/{id}/knowledge",
            "/api/v1/references", "/api/v1/knowledge", "/api/v1/knowledge/{id}/versions/{versionId}/publish",
            "/api/v1/reviews/queue",
        }) Assert.Contains(path, paths);
        Assert.True(swagger.GetProperty("components").GetProperty("securitySchemes").TryGetProperty("Bearer", out _));

        await (await client.GetAsync("/health/live")).ShouldBe(HttpStatusCode.OK);
        await (await client.GetAsync("/health/ready")).ShouldBe(HttpStatusCode.OK);
    }
}
