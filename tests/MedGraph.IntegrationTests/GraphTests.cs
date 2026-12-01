using System.Net;
using System.Net.Http.Json;
using MedGraph.Modules.Knowledge.Application;
using MedGraph.Modules.KnowledgeGraph.Application;
using MedGraph.Modules.KnowledgeGraph.Domain;
using MedGraph.Modules.References.Application;
using MedGraph.Modules.Specialties.Application;
using MedGraph.Shared;

namespace MedGraph.IntegrationTests;

public class GraphTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    // Synthetic nodes: names carry no medical meaning.
    private sealed class World
    {
        public required TestUser Author { get; init; }
        public required TestUser Reviewer { get; init; }
        public required TestUser Student { get; init; }
        public required TestUser Admin { get; init; }
        public required Dictionary<string, Guid> Types { get; init; }
        public required Dictionary<string, Guid> RelationTypes { get; init; }
        public required Guid SourceId { get; init; }
        public required Guid SpecialtyId { get; init; }
    }

    private async Task<World> WorldAsync()
    {
        var author = await api.TeacherAsync();
        var admin = await api.AdminAsync();
        var types = await author.Client.GetOkAsync<List<KnowledgeTypeDto>>("/api/v1/knowledge-types");
        var relations = await author.Client.GetOkAsync<List<RelationTypeDto>>("/api/v1/graph/relation-types");
        var (source, _) = await author.Client.PostCreatedAsync<ReferenceDto>("/api/v1/references",
            new { type = "Website", title = $"Fixture {Guid.NewGuid():N}", url = "https://example.test/g" });
        var (specialty, _) = await admin.Client.PostCreatedAsync<SpecialtyDto>("/api/v1/specialties",
            new { name = $"Graph fixture {Guid.NewGuid():N}" });
        return new World
        {
            Author = author, Admin = admin,
            Reviewer = await api.TeacherAsync(reviewer: true), Student = await api.RegisterAsync(),
            Types = types.ToDictionary(t => t.Code, t => t.Id),
            RelationTypes = relations.ToDictionary(t => t.Code, t => t.Id),
            SourceId = source.Id, SpecialtyId = specialty.Id,
        };
    }

    private static async Task<HttpResponseMessage> StepAsync(TestUser user, string url, string etag, string action)
    {
        var response = await user.Client.SendWithETagAsync(HttpMethod.Post, $"{url}/{action}", etag);
        await response.ShouldBe(HttpStatusCode.OK);
        return response;
    }

    private async Task<Guid> NodeAsync(World w, string type = "Concept", bool publish = true)
    {
        var (item, _) = await w.Author.Client.PostCreatedAsync<ManageKnowledgeDto>("/api/v1/knowledge", new
        {
            typeId = w.Types[type], name = $"Node {Guid.NewGuid():N}", specialtyIds = new[] { w.SpecialtyId },
        });
        if (!publish) return item.Id;

        var url = $"/api/v1/knowledge/{item.Id}/versions/{item.LatestVersion.Id}";
        var etag = (await w.Author.Client.GetAsync(url)).Headers.ETag!.Tag;
        var saved = await w.Author.Client.SendWithETagAsync(HttpMethod.Put, url, etag, new
        {
            title = "Synthetic node", summary = "Synthetic summary.",
            content = new { mainTheory = new { type = "doc", content = new[] { new { type = "paragraph", content = new[] { new { type = "text", text = "Synthetic." } } } } } },
        });
        var cited = await w.Author.Client.SendWithETagAsync(HttpMethod.Put, url + "/references", saved.Headers.ETag!.Tag,
            new { references = new[] { new { referenceId = w.SourceId } } });
        var response = await StepAsync(w.Author, url, cited.Headers.ETag!.Tag, "submit");
        foreach (var action in new[] { "claim", "approve", "publish" })
        {
            response = await StepAsync(w.Reviewer, url, response.Headers.ETag!.Tag, action);
        }
        return item.Id;
    }

    private static object Body(World w, Guid source, Guid target, string type = "CAUSES", bool cite = true,
        string? context = null, Guid? replaces = null) => new
    {
        sourceItemId = source, targetItemId = target, relationTypeId = w.RelationTypes[type], certainty = "Established",
        context, replacesRelationId = replaces,
        references = cite ? new[] { new { referenceId = w.SourceId, locator = "p. 2" } } : [],
    };

    private static async Task<RelationDto> LinkAsync(World w, Guid source, Guid target, string type = "CAUSES",
        bool publish = true, Guid? replaces = null)
    {
        var (relation, etag) = await w.Author.Client.PostCreatedAsync<RelationDto>("/api/v1/graph/relations",
            Body(w, source, target, type, replaces: replaces));
        if (!publish) return relation;
        var url = $"/api/v1/graph/relations/{relation.Relation.Id}";
        var response = await StepAsync(w.Author, url, etag, "submit");
        foreach (var action in new[] { "claim", "approve", "publish" })
        {
            response = await StepAsync(w.Reviewer, url, response.Headers.ETag!.Tag, action);
        }
        return await response.ReadAsync<RelationDto>();
    }

    [Fact]
    public async Task Depth_filters_and_degrees_describe_only_published_content()
    {
        var w = await WorldAsync();
        var a = await NodeAsync(w);
        var b = await NodeAsync(w, "Organ");
        var c = await NodeAsync(w);
        var d = await NodeAsync(w);
        var draftNode = await NodeAsync(w, publish: false);
        await LinkAsync(w, a, b);
        await LinkAsync(w, b, c, "REGULATES");
        await LinkAsync(w, c, d);
        await LinkAsync(w, a, c, publish: false);
        await LinkAsync(w, a, draftNode, publish: false);

        var one = await w.Student.Client.GetOkAsync<GraphResponse>($"/api/v1/graph?rootId={a}");
        Assert.Equal(new[] { a, b }.Order(), one.Nodes.Select(n => n.Id).Order());
        Assert.Single(one.Edges);
        Assert.Equal(2, one.Nodes.Single(n => n.Id == b).Degree);
        Assert.False(one.Truncated);

        var two = await w.Student.Client.GetOkAsync<GraphResponse>($"/api/v1/graph?rootId={a}&depth=2");
        Assert.Equal(3, two.Nodes.Count);
        var three = await w.Student.Client.GetOkAsync<GraphResponse>($"/api/v1/graph?rootId={a}&depth=3");
        Assert.Equal(4, three.Nodes.Count);
        Assert.Equal(3, three.Edges.Count);

        var onlyCauses = await w.Student.Client.GetOkAsync<GraphResponse>($"/api/v1/graph?rootId={a}&depth=3&relationTypes=CAUSES");
        Assert.Equal(2, onlyCauses.Nodes.Count);
        var noOrgans = await w.Student.Client.GetOkAsync<GraphResponse>($"/api/v1/graph?rootId={a}&depth=3&nodeTypes=Concept");
        Assert.Equal(a, Assert.Single(noOrgans.Nodes).Id);

        // A student asking for drafts still gets only published data; an author gets the preview.
        var sneaky = await w.Student.Client.GetOkAsync<GraphResponse>($"/api/v1/graph?rootId={a}&includeUnpublished=true");
        Assert.Equal(2, sneaky.Nodes.Count);
        var preview = await w.Author.Client.GetOkAsync<GraphResponse>($"/api/v1/graph?rootId={a}&includeUnpublished=true");
        Assert.Contains(preview.Nodes, n => n.Id == draftNode && !n.IsPublished);
        Assert.Contains(preview.Edges, e => e.Status == RelationStatus.Draft);

        await (await w.Student.Client.GetAsync($"/api/v1/graph?rootId={draftNode}")).ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task The_unreviewed_graph_shows_only_waiting_work_and_leaves_the_real_graph_alone()
    {
        var w = await WorldAsync();
        async Task<Guid> WaitingAsync()
        {
            var id = await NodeAsync(w, publish: false);
            var item = await w.Author.Client.GetOkAsync<ManageKnowledgeDto>($"/api/v1/knowledge/{id}/manage");
            var url = $"/api/v1/knowledge/{id}/versions/{item.LatestVersion.Id}";
            var etag = (await w.Author.Client.GetAsync(url)).Headers.ETag!.Tag;
            var saved = await w.Author.Client.SendWithETagAsync(HttpMethod.Put, url, etag, new
            {
                title = "Waiting node", summary = "Synthetic summary.",
                content = new { mainTheory = new { type = "doc", content = new[] { new { type = "paragraph", content = new[] { new { type = "text", text = "Synthetic." } } } } } },
            });
            await StepAsync(w.Author, url, saved.Headers.ETag!.Tag, "submit");
            return id;
        }
        async Task<Guid> ProposeAsync(Guid source, Guid target, bool submit)
        {
            var (relation, etag) = await w.Author.Client.PostCreatedAsync<RelationDto>("/api/v1/graph/relations",
                Body(w, source, target));
            if (submit) await StepAsync(w.Author, $"/api/v1/graph/relations/{relation.Relation.Id}", etag, "submit");
            return relation.Relation.Id;
        }

        var a = await WaitingAsync();
        var b = await WaitingAsync();
        var c = await WaitingAsync();
        var draft = await NodeAsync(w, publish: false);
        var published = await NodeAsync(w);
        var waitingEdge = await ProposeAsync(a, b, submit: true);
        await ProposeAsync(b, c, submit: false);
        await ProposeAsync(a, draft, submit: true);
        await ProposeAsync(a, published, submit: true);
        const string url = "/api/v1/unreviewed/graph";

        await (await w.Student.Client.GetAsync(url)).ShouldBe(HttpStatusCode.NotFound);
        await (await w.Admin.Client.PutAsJsonAsync("/api/v1/unreviewed/access", new { enabled = true }))
            .ShouldBe(HttpStatusCode.OK);
        try
        {
            var graph = await w.Student.Client.GetOkAsync<GraphResponse>(url);

            var ids = graph.Nodes.Select(n => n.Id).ToList();
            Assert.Superset(new HashSet<Guid> { a, b, c }, ids.ToHashSet());
            Assert.DoesNotContain(draft, ids);
            Assert.DoesNotContain(published, ids);
            Assert.Equal(waitingEdge, Assert.Single(graph.Edges, e => e.SourceId == a || e.TargetId == a).Id);
            Assert.DoesNotContain(graph.Edges, e => e.SourceId == c || e.TargetId == c);
            Assert.Equal(1, graph.Nodes.Single(n => n.Id == a).Degree);

            await (await w.Student.Client.GetAsync($"/api/v1/graph?rootId={a}")).ShouldBe(HttpStatusCode.NotFound);
        }
        finally
        {
            await w.Admin.Client.PutAsJsonAsync("/api/v1/unreviewed/access", new { enabled = false });
        }
    }

    [Fact]
    public async Task Large_neighbourhoods_are_capped_and_expand_in_pages_without_repeats()
    {
        var w = await WorldAsync();
        var hub = await NodeAsync(w);
        var leaves = new List<Guid>();
        for (var i = 0; i < 5; i++)
        {
            var leaf = await NodeAsync(w);
            leaves.Add(leaf);
            await LinkAsync(w, hub, leaf);
        }

        var capped = await w.Student.Client.GetOkAsync<GraphResponse>($"/api/v1/graph?rootId={hub}&limit=3");
        Assert.True(capped.Truncated);
        Assert.Equal(3, capped.Nodes.Count);
        Assert.Equal(5, capped.Nodes.Single(n => n.Id == hub).Degree);

        var specialty = await w.Student.Client.GetOkAsync<GraphResponse>($"/api/v1/graph?specialtyId={w.SpecialtyId}&limit=2");
        Assert.Equal((2, 6, true), (specialty.Nodes.Count, specialty.TotalAvailable, specialty.Truncated));
        Assert.Contains(specialty.Nodes, n => n.Id == hub);

        var shown = capped.Nodes.Select(n => n.Id).Where(id => id != hub).ToList();
        var exclude = string.Concat(shown.Select(id => $"&exclude={id}"));
        var more = await w.Student.Client.GetOkAsync<GraphResponse>($"/api/v1/graph/nodes/{hub}/neighbors?limit=2{exclude}");
        var added = more.Nodes.Select(n => n.Id).Where(id => id != hub).ToList();
        Assert.Equal(2, added.Count);
        Assert.Empty(added.Intersect(shown));
        Assert.True(more.Truncated);
        Assert.Equal(3, more.TotalAvailable);

        // Without naming what is shown, paging by offset still reaches every neighbour exactly once.
        var paged = new List<Guid>();
        for (var offset = 0; offset < 5; offset += 2)
        {
            var page = await w.Student.Client.GetOkAsync<GraphResponse>(
                $"/api/v1/graph/nodes/{hub}/neighbors?limit=2&offset={offset}");
            paged.AddRange(page.Nodes.Select(n => n.Id).Where(id => id != hub));
            Assert.Equal(offset + 2 < 5, page.Truncated);
        }
        Assert.Equal(leaves.Order(), paged.Order());
        await (await w.Student.Client.GetAsync($"/api/v1/graph/nodes/{hub}/neighbors?offset=-1"))
            .ShouldBe(HttpStatusCode.BadRequest);

        var inbound = await w.Student.Client.GetOkAsync<GraphResponse>($"/api/v1/graph/nodes/{hub}/neighbors?direction=In");
        Assert.Single(inbound.Nodes);

        foreach (var bad in new[] { $"/api/v1/graph?rootId={hub}&depth=4", $"/api/v1/graph?rootId={hub}&limit=301", "/api/v1/graph" })
        {
            await (await w.Student.Client.GetAsync(bad)).ShouldBe(HttpStatusCode.BadRequest);
        }
    }

    [Fact]
    public async Task Paths_respect_length_and_direction()
    {
        var w = await WorldAsync();
        var a = await NodeAsync(w);
        var b = await NodeAsync(w);
        var c = await NodeAsync(w);
        await LinkAsync(w, a, b);
        await LinkAsync(w, c, b);

        var any = await w.Student.Client.GetOkAsync<GraphPath>($"/api/v1/graph/path?from={a}&to={c}");
        Assert.True(any.Found);
        Assert.Equal(2, any.Length);
        Assert.Equal([a, b, c], any.Nodes.Select(n => n.Id));

        Assert.False((await w.Student.Client.GetOkAsync<GraphPath>($"/api/v1/graph/path?from={a}&to={c}&directed=true")).Found);
        Assert.False((await w.Student.Client.GetOkAsync<GraphPath>($"/api/v1/graph/path?from={a}&to={c}&maxLength=1")).Found);
        await (await w.Student.Client.GetAsync($"/api/v1/graph/path?from={a}&to={a}")).ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Search_and_node_detail_expose_evidence()
    {
        var w = await WorldAsync();
        var a = await NodeAsync(w);
        var b = await NodeAsync(w);
        await LinkAsync(w, a, b, "TREATS");
        var label = (await w.Student.Client.GetOkAsync<GraphResponse>($"/api/v1/graph?rootId={b}")).Nodes.Single(n => n.Id == b).Label;

        var found = await w.Student.Client.GetOkAsync<List<GraphNode>>($"/api/v1/graph/search?q={Uri.EscapeDataString(label)}");
        Assert.Equal(b, found[0].Id);

        var detail = await w.Student.Client.GetOkAsync<GraphNodeDetail>($"/api/v1/graph/nodes/{b}");
        var related = Assert.Single(detail.Related);
        Assert.Equal(("treated by", "in", a), (related.Label, related.Direction, related.Node.Id));
        Assert.Equal("p. 2", Assert.Single(related.References).Locator);
        Assert.Single(detail.References);
        await (await w.Student.Client.GetAsync("/api/v1/graph/search?q=a")).ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Relationships_are_normalised_reviewed_and_replaceable()
    {
        var w = await WorldAsync();
        var whole = await NodeAsync(w);
        var part = await NodeAsync(w);

        // "whole contains part" is stored as "part part-of whole", so the reverse statement is a duplicate.
        var contains = await LinkAsync(w, whole, part, "CONTAINS", publish: false);
        Assert.Equal(("PART_OF", part, whole),
            (contains.Relation.TypeCode, contains.Relation.Source.Id, contains.Relation.Target.Id));
        await (await w.Author.Client.PostAsJsonAsync("/api/v1/graph/relations", Body(w, part, whole, "PART_OF")))
            .ShouldBe(HttpStatusCode.Conflict);
        await LinkAsync(w, whole, part, "ASSOCIATED_WITH", publish: false);
        await (await w.Author.Client.PostAsJsonAsync("/api/v1/graph/relations", Body(w, part, whole, "ASSOCIATED_WITH")))
            .ShouldBe(HttpStatusCode.Conflict);

        await (await w.Author.Client.PostAsJsonAsync("/api/v1/graph/relations", Body(w, whole, whole)))
            .ShouldBe(HttpStatusCode.BadRequest);
        await (await w.Student.Client.PostAsJsonAsync("/api/v1/graph/relations", Body(w, whole, part)))
            .ShouldBe(HttpStatusCode.Forbidden);

        var (uncited, etag) = await w.Author.Client.PostCreatedAsync<RelationDto>("/api/v1/graph/relations",
            Body(w, whole, part, cite: false));
        var url = $"/api/v1/graph/relations/{uncited.Relation.Id}";
        var submitted = await StepAsync(w.Author, url, etag, "submit");
        var claimed = await StepAsync(w.Reviewer, url, submitted.Headers.ETag!.Tag, "claim");
        var refused = await w.Reviewer.Client.SendWithETagAsync(HttpMethod.Post, url + "/approve", claimed.Headers.ETag!.Tag);
        await refused.ShouldBe(HttpStatusCode.UnprocessableEntity);
        Assert.Equal("reference_required", await refused.ErrorCodeAsync());

        var first = await LinkAsync(w, whole, part, "REGULATES");
        var unrelated = await w.Author.Client.PostAsJsonAsync("/api/v1/graph/relations",
            Body(w, await NodeAsync(w), await NodeAsync(w), "REGULATES", replaces: first.Relation.Id));
        await unrelated.ShouldBe(HttpStatusCode.BadRequest);
        var second = await LinkAsync(w, whole, part, "REGULATES", replaces: first.Relation.Id);
        Assert.Equal(first.Relation.Id, second.Replaces!.Id);
        Assert.Equal(RelationStatus.Published, second.Relation.Status);
        var old = await w.Author.Client.GetOkAsync<RelationDto>($"/api/v1/graph/relations/{first.Relation.Id}");
        Assert.Equal(RelationStatus.Retired, old.Relation.Status);

        // Evidence in use cannot be removed.
        await (await w.Admin.Client.DeleteAsync($"/api/v1/references/{w.SourceId}")).ShouldBe(HttpStatusCode.Conflict);
        await (await w.Admin.Client.DeleteAsync($"/api/v1/graph/relations/{second.Relation.Id}")).ShouldBe(HttpStatusCode.NoContent);
        var after = await w.Student.Client.GetOkAsync<GraphResponse>($"/api/v1/graph?rootId={whole}");
        Assert.Empty(after.Edges);
    }

    [Fact]
    public async Task Relationships_to_unpublished_concepts_cannot_be_published()
    {
        var w = await WorldAsync();
        var published = await NodeAsync(w);
        var draft = await NodeAsync(w, publish: false);
        var relation = await LinkAsync(w, published, draft, publish: false);
        var url = $"/api/v1/graph/relations/{relation.Relation.Id}";
        var etag = (await w.Author.Client.GetAsync(url)).Headers.ETag!.Tag;

        var response = await StepAsync(w.Author, url, etag, "submit");
        response = await StepAsync(w.Reviewer, url, response.Headers.ETag!.Tag, "claim");
        response = await StepAsync(w.Reviewer, url, response.Headers.ETag!.Tag, "approve");
        var publish = await w.Reviewer.Client.SendWithETagAsync(HttpMethod.Post, url + "/publish", response.Headers.ETag!.Tag);

        await publish.ShouldBe(HttpStatusCode.UnprocessableEntity);
        Assert.Equal("endpoint_not_published", await publish.ErrorCodeAsync());
    }
}
