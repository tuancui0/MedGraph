using System.Net;
using System.Net.Http.Json;
using MedGraph.Modules.Specialties.Application;
using MedGraph.Shared;
using Microsoft.EntityFrameworkCore;

namespace MedGraph.IntegrationTests;

public class TaxonomyTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    // Synthetic names: tests never contain medical content.
    private static string Name(string prefix) => $"{prefix} {Guid.NewGuid():N}";

    private static Task<(SpecialtyDto Body, string ETag)> Specialty(TestUser admin, string? name = null) =>
        admin.Client.PostCreatedAsync<SpecialtyDto>("/api/v1/specialties", new { name = name ?? Name("Specialty") });

    [Fact]
    public async Task Admin_builds_a_hierarchy_that_students_can_browse()
    {
        var admin = await api.AdminAsync();
        var teacher = await api.TeacherAsync();
        var student = await api.RegisterAsync();

        var (specialty, _) = await Specialty(admin, "Fixture Alpha Đặc Biệt");
        var (subject, _) = await admin.Client.PostCreatedAsync<SubjectDto>("/api/v1/subjects",
            new { specialtyId = specialty.Id, name = Name("Subject") });
        var (chapter, _) = await teacher.Client.PostCreatedAsync<ChapterDto>("/api/v1/chapters",
            new { subjectId = subject.Id, name = Name("Chapter") });
        var (topic, _) = await teacher.Client.PostCreatedAsync<TopicDto>("/api/v1/topics",
            new { chapterId = chapter.Id, name = Name("Topic") });

        Assert.Equal("fixture-alpha-dac-biet", specialty.Slug);

        var bySlug = await student.Client.GetOkAsync<SpecialtyDetail>($"/api/v1/specialties/{specialty.Slug}");
        Assert.Equal(1, bySlug.Specialty.SubjectCount);
        Assert.Equal(subject.Id, bySlug.Subjects.Single().Id);
        var chapterDetail = await student.Client.GetOkAsync<ChapterDetail>($"/api/v1/chapters/{chapter.Id}");
        Assert.Equal(topic.Id, chapterDetail.Topics.Single().Id);

        var search = await student.Client.GetOkAsync<PagedResult<SpecialtyDto>>("/api/v1/specialties?q=dac%20biet");
        Assert.Equal(specialty.Id, search.Items.Single().Id);

        Assert.True(await api.QueryAsync(db => db.AuditLogs.AnyAsync(a =>
            a.Action == "specialty.created" && a.EntityId == specialty.Id && a.ActorId == admin.Id)));
    }

    [Fact]
    public async Task Only_the_right_roles_can_write()
    {
        var admin = await api.AdminAsync();
        var teacher = await api.TeacherAsync();
        var student = await api.RegisterAsync();
        var (specialty, _) = await Specialty(admin);

        await (await api.NewClient().GetAsync("/api/v1/specialties")).ShouldBe(HttpStatusCode.Unauthorized);
        await (await student.Client.PostAsJsonAsync("/api/v1/specialties", new { name = Name("x") }))
            .ShouldBe(HttpStatusCode.Forbidden);
        await (await teacher.Client.PostAsJsonAsync("/api/v1/specialties", new { name = Name("x") }))
            .ShouldBe(HttpStatusCode.Forbidden);
        await (await teacher.Client.PostAsJsonAsync("/api/v1/subjects", new { specialtyId = specialty.Id, name = "x" }))
            .ShouldBe(HttpStatusCode.Forbidden);
        await (await student.Client.PostAsJsonAsync("/api/v1/chapters", new { subjectId = Guid.NewGuid(), name = "x" }))
            .ShouldBe(HttpStatusCode.Forbidden);
        await (await student.Client.DeleteAsync($"/api/v1/specialties/{specialty.Id}")).ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Names_are_unique_within_a_parent_and_parents_must_exist()
    {
        var admin = await api.AdminAsync();
        var name = Name("Unique");
        var (first, _) = await Specialty(admin, name);
        var (second, _) = await Specialty(admin);

        var duplicate = await admin.Client.PostAsJsonAsync("/api/v1/specialties", new { name = "  " + name.ToUpperInvariant() });
        await duplicate.ShouldBe(HttpStatusCode.Conflict);
        Assert.Equal("duplicate_name", await duplicate.ErrorCodeAsync());

        await admin.Client.PostCreatedAsync<SubjectDto>("/api/v1/subjects", new { specialtyId = first.Id, name = "Shared" });
        await admin.Client.PostCreatedAsync<SubjectDto>("/api/v1/subjects", new { specialtyId = second.Id, name = "Shared" });

        await (await admin.Client.PostAsJsonAsync("/api/v1/subjects", new { specialtyId = Guid.NewGuid(), name = "x" }))
            .ShouldBe(HttpStatusCode.BadRequest);
        await (await admin.Client.PostAsJsonAsync("/api/v1/specialties", new { name = "", slug = "Bad Slug" }))
            .ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Updates_require_the_current_etag()
    {
        var admin = await api.AdminAsync();
        var (specialty, etag) = await Specialty(admin);
        var url = $"/api/v1/specialties/{specialty.Id}";
        var body = new { name = Name("Renamed") };

        await (await admin.Client.SendWithETagAsync(HttpMethod.Put, url, null, body))
            .ShouldBe(HttpStatusCode.PreconditionRequired);

        var updated = await admin.Client.SendWithETagAsync(HttpMethod.Put, url, etag, body);
        await updated.ShouldBe(HttpStatusCode.OK);
        Assert.Equal(specialty.Slug, (await updated.ReadAsync<SpecialtyDto>()).Slug);
        Assert.NotEqual(etag, updated.Headers.ETag!.Tag);

        await (await admin.Client.SendWithETagAsync(HttpMethod.Put, url, etag, body))
            .ShouldBe(HttpStatusCode.PreconditionFailed);
    }

    [Fact]
    public async Task Archiving_keeps_history_and_refuses_non_empty_nodes()
    {
        var admin = await api.AdminAsync();
        var name = Name("Archive");
        var (specialty, _) = await Specialty(admin, name);
        var (subject, _) = await admin.Client.PostCreatedAsync<SubjectDto>("/api/v1/subjects",
            new { specialtyId = specialty.Id, name = Name("Subject") });

        var blocked = await admin.Client.DeleteAsync($"/api/v1/specialties/{specialty.Id}");
        await blocked.ShouldBe(HttpStatusCode.Conflict);
        Assert.Equal("has_children", await blocked.ErrorCodeAsync());

        await (await admin.Client.DeleteAsync($"/api/v1/subjects/{subject.Id}")).ShouldBe(HttpStatusCode.NoContent);
        await (await admin.Client.DeleteAsync($"/api/v1/specialties/{specialty.Id}")).ShouldBe(HttpStatusCode.NoContent);
        await (await admin.Client.GetAsync($"/api/v1/specialties/{specialty.Id}")).ShouldBe(HttpStatusCode.NotFound);

        Assert.True(await api.QueryAsync(db => db.Specialties.IgnoreQueryFilters()
            .AnyAsync(s => s.Id == specialty.Id && s.DeletedAt != null)));
        // The name becomes available again.
        await Specialty(admin, name);
    }

    [Fact]
    public async Task Reordering_needs_the_complete_sibling_list()
    {
        var admin = await api.AdminAsync();
        var (specialty, _) = await Specialty(admin);
        var ids = new List<Guid>();
        for (var i = 0; i < 3; i++)
        {
            var (subject, _) = await admin.Client.PostCreatedAsync<SubjectDto>("/api/v1/subjects",
                new { specialtyId = specialty.Id, name = Name("S") });
            ids.Add(subject.Id);
        }

        await (await admin.Client.PutAsJsonAsync("/api/v1/subjects/order",
            new { parentId = specialty.Id, orderedIds = ids.Take(2) })).ShouldBe(HttpStatusCode.Conflict);

        ids.Reverse();
        await (await admin.Client.PutAsJsonAsync("/api/v1/subjects/order", new { parentId = specialty.Id, orderedIds = ids }))
            .ShouldBe(HttpStatusCode.NoContent);

        var page = await admin.Client.GetOkAsync<PagedResult<SubjectDto>>($"/api/v1/subjects?parentId={specialty.Id}");
        Assert.Equal(ids, page.Items.Select(s => s.Id));
    }
}
