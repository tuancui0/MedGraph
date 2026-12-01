using System.Net;
using System.Net.Http.Json;
using MedGraph.Modules.References.Application;
using MedGraph.Shared;

namespace MedGraph.IntegrationTests;

public class ReferenceTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    // Obviously synthetic sources: reserved example domain and a made-up publisher.
    private static object Source(string? title = null, string? doi = null) => new
    {
        type = "Website",
        title = title ?? $"Synthetic fixture source {Guid.NewGuid():N}",
        authors = new[] { "Fixture Author" },
        publisher = "Fixture Publisher",
        url = "https://example.test/source",
        doi,
    };

    [Fact]
    public async Task Authors_manage_sources_and_students_cannot()
    {
        var teacher = await api.TeacherAsync();
        var student = await api.RegisterAsync();

        var (created, _) = await teacher.Client.PostCreatedAsync<ReferenceDto>("/api/v1/references", Source("Fixture Findable"));

        Assert.False(created.IsVerified);
        Assert.Equal("Unknown", created.AiUse.ToString());
        var found = await teacher.Client.GetOkAsync<PagedResult<ReferenceDto>>("/api/v1/references?q=findable");
        Assert.Equal(created.Id, found.Items.Single().Id);
        Assert.Equal(["Fixture Author"], found.Items.Single().Authors);

        await (await student.Client.GetAsync("/api/v1/references")).ShouldBe(HttpStatusCode.Forbidden);
        await (await student.Client.PostAsJsonAsync("/api/v1/references", Source())).ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Untraceable_or_malformed_sources_are_rejected()
    {
        var teacher = await api.TeacherAsync();

        var untraceable = await teacher.Client.PostAsJsonAsync("/api/v1/references", new { type = "Book", title = "x" });
        await untraceable.ShouldBe(HttpStatusCode.BadRequest);

        var malformed = await teacher.Client.PostAsJsonAsync("/api/v1/references", new
        {
            type = "Book", title = "x", doi = "https://doi.org/abc", isbn = "123", url = "javascript:alert(1)",
            publicationYear = 3000,
        });
        await malformed.ShouldBe(HttpStatusCode.BadRequest);
        var body = await malformed.Content.ReadAsStringAsync();
        foreach (var field in new[] { "doi", "isbn", "url", "publicationYear" }) Assert.Contains($"\"{field}\"", body);

        var badType = await teacher.Client.PostAsJsonAsync("/api/v1/references",
            new { type = "Rumour", title = "x", publisher = "p" });
        await badType.ShouldBe(HttpStatusCode.BadRequest);
        Assert.Equal("validation_failed", await badType.ErrorCodeAsync());
    }

    [Fact]
    public async Task A_doi_can_be_registered_only_once()
    {
        var teacher = await api.TeacherAsync();
        var doi = $"10.5555/fixture-{Guid.NewGuid():N}";
        await teacher.Client.PostCreatedAsync<ReferenceDto>("/api/v1/references", Source(doi: doi));

        var duplicate = await teacher.Client.PostAsJsonAsync("/api/v1/references", Source(doi: doi.ToUpperInvariant()));

        await duplicate.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Only_reviewers_verify_and_editing_clears_verification()
    {
        var teacher = await api.TeacherAsync();
        var reviewer = await api.TeacherAsync(reviewer: true);
        var (created, etag) = await teacher.Client.PostCreatedAsync<ReferenceDto>("/api/v1/references", Source());
        var url = $"/api/v1/references/{created.Id}";

        await (await teacher.Client.SendWithETagAsync(HttpMethod.Post, url + "/verify", etag))
            .ShouldBe(HttpStatusCode.Forbidden);

        var verified = await reviewer.Client.SendWithETagAsync(HttpMethod.Post, url + "/verify", etag);
        await verified.ShouldBe(HttpStatusCode.OK);
        Assert.True((await verified.ReadAsync<ReferenceDto>()).IsVerified);

        await (await teacher.Client.SendWithETagAsync(HttpMethod.Put, url, etag, Source()))
            .ShouldBe(HttpStatusCode.PreconditionFailed);

        var edited = await teacher.Client.SendWithETagAsync(HttpMethod.Put, url, verified.Headers.ETag!.Tag, Source());
        await edited.ShouldBe(HttpStatusCode.OK);
        Assert.False((await edited.ReadAsync<ReferenceDto>()).IsVerified);
    }

    [Fact]
    public async Task Admin_archives_an_unused_source()
    {
        var teacher = await api.TeacherAsync();
        var admin = await api.AdminAsync();
        var (created, _) = await teacher.Client.PostCreatedAsync<ReferenceDto>("/api/v1/references", Source());
        var url = $"/api/v1/references/{created.Id}";

        await (await teacher.Client.DeleteAsync(url)).ShouldBe(HttpStatusCode.Forbidden);
        await (await admin.Client.DeleteAsync(url)).ShouldBe(HttpStatusCode.NoContent);
        await (await teacher.Client.GetAsync(url)).ShouldBe(HttpStatusCode.NotFound);
    }
}
