using MedGraph.API.Common;
using MedGraph.Modules.Specialties.Application;
using MedGraph.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MedGraph.API.Controllers;

public abstract class TaxonomyController : ApiController
{
    protected T WithETag<T>(Versioned<T> result)
    {
        this.SetETag(result.Version);
        return result.Value;
    }

    protected ActionResult<T> CreatedWithETag<T>(string route, Guid id, Versioned<T> result)
    {
        this.SetETag(result.Version);
        return Created($"/api/v1/{route}/{id}", result.Value);
    }
}

[Route("api/v1/specialties")]
public class SpecialtiesController(TaxonomyService taxonomy) : TaxonomyController
{
    [HttpGet]
    public Task<PagedResult<SpecialtyDto>> List([FromQuery] TaxonomyListQuery query, CancellationToken ct) =>
        taxonomy.ListSpecialtiesAsync(query, ct);

    [HttpGet("{idOrSlug}")]
    public async Task<SpecialtyDetail> Get(string idOrSlug, CancellationToken ct) =>
        WithETag(await taxonomy.GetSpecialtyAsync(idOrSlug, ct));

    [HttpPost, Authorize(Policies.AdminOnly)]
    [ProducesResponseType<SpecialtyDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<SpecialtyDto>> Create(SpecialtyRequest request, CancellationToken ct)
    {
        var result = await taxonomy.CreateSpecialtyAsync(request, ct);
        return CreatedWithETag("specialties", result.Value.Id, result);
    }

    [HttpPut("{id:guid}"), Authorize(Policies.AdminOnly)]
    public async Task<SpecialtyDto> Update(Guid id, SpecialtyRequest request, CancellationToken ct) =>
        WithETag(await taxonomy.UpdateSpecialtyAsync(id, request, this.RequireIfMatch(), ct));

    [HttpDelete("{id:guid}"), Authorize(Policies.AdminOnly)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Archive(Guid id, CancellationToken ct)
    {
        await taxonomy.ArchiveSpecialtyAsync(id, ct);
        return NoContent();
    }

    [HttpPut("order"), Authorize(Policies.AdminOnly)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Reorder(ReorderRequest request, CancellationToken ct)
    {
        await taxonomy.ReorderSpecialtiesAsync(request, ct);
        return NoContent();
    }
}

[Route("api/v1/subjects")]
public class SubjectsController(TaxonomyService taxonomy) : TaxonomyController
{
    /// <summary>Lists subjects; <c>parentId</c> filters by specialty.</summary>
    [HttpGet]
    public Task<PagedResult<SubjectDto>> List([FromQuery] TaxonomyListQuery query, CancellationToken ct) =>
        taxonomy.ListSubjectsAsync(query, ct);

    [HttpGet("{id:guid}")]
    public async Task<SubjectDetail> Get(Guid id, CancellationToken ct) =>
        WithETag(await taxonomy.GetSubjectAsync(id, ct));

    [HttpPost, Authorize(Policies.AdminOnly)]
    [ProducesResponseType<SubjectDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<SubjectDto>> Create(SubjectRequest request, CancellationToken ct)
    {
        var result = await taxonomy.CreateSubjectAsync(request, ct);
        return CreatedWithETag("subjects", result.Value.Id, result);
    }

    [HttpPut("{id:guid}"), Authorize(Policies.AdminOnly)]
    public async Task<SubjectDto> Update(Guid id, SubjectRequest request, CancellationToken ct) =>
        WithETag(await taxonomy.UpdateSubjectAsync(id, request, this.RequireIfMatch(), ct));

    [HttpDelete("{id:guid}"), Authorize(Policies.AdminOnly)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Archive(Guid id, CancellationToken ct)
    {
        await taxonomy.ArchiveSubjectAsync(id, ct);
        return NoContent();
    }

    [HttpPut("order"), Authorize(Policies.AdminOnly)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Reorder(ReorderRequest request, CancellationToken ct)
    {
        await taxonomy.ReorderSubjectsAsync(request, ct);
        return NoContent();
    }
}

[Route("api/v1/chapters")]
public class ChaptersController(TaxonomyService taxonomy) : TaxonomyController
{
    /// <summary>Lists chapters; <c>parentId</c> filters by subject.</summary>
    [HttpGet]
    public Task<PagedResult<ChapterDto>> List([FromQuery] TaxonomyListQuery query, CancellationToken ct) =>
        taxonomy.ListChaptersAsync(query, ct);

    [HttpGet("{id:guid}")]
    public async Task<ChapterDetail> Get(Guid id, CancellationToken ct) =>
        WithETag(await taxonomy.GetChapterAsync(id, ct));

    [HttpPost, Authorize(Policies.ContentAuthor)]
    [ProducesResponseType<ChapterDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<ChapterDto>> Create(ChapterRequest request, CancellationToken ct)
    {
        var result = await taxonomy.CreateChapterAsync(request, ct);
        return CreatedWithETag("chapters", result.Value.Id, result);
    }

    [HttpPut("{id:guid}"), Authorize(Policies.ContentAuthor)]
    public async Task<ChapterDto> Update(Guid id, ChapterRequest request, CancellationToken ct) =>
        WithETag(await taxonomy.UpdateChapterAsync(id, request, this.RequireIfMatch(), ct));

    [HttpDelete("{id:guid}"), Authorize(Policies.ContentAuthor)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Archive(Guid id, CancellationToken ct)
    {
        await taxonomy.ArchiveChapterAsync(id, ct);
        return NoContent();
    }

    [HttpPut("order"), Authorize(Policies.ContentAuthor)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Reorder(ReorderRequest request, CancellationToken ct)
    {
        await taxonomy.ReorderChaptersAsync(request, ct);
        return NoContent();
    }
}

[Route("api/v1/topics")]
public class TopicsController(TaxonomyService taxonomy, TopicLessonService lessons) : TaxonomyController
{
    [HttpGet("{id:guid}")]
    public async Task<TopicDetail> Get(Guid id, CancellationToken ct) => WithETag(await lessons.GetAsync(id, ct));

    /// <summary>Replaces the topic's ordered list of concepts.</summary>
    [HttpPut("{id:guid}/knowledge"), Authorize(Policies.ContentAuthor)]
    public async Task<TopicDetail> SetKnowledge(Guid id, SetTopicKnowledgeRequest request, CancellationToken ct) =>
        WithETag(await lessons.SetAsync(id, request, this.RequireIfMatch(), ct));

    /// <summary>Lists topics; <c>parentId</c> filters by chapter.</summary>
    [HttpGet]
    public Task<PagedResult<TopicDto>> List([FromQuery] TaxonomyListQuery query, CancellationToken ct) =>
        taxonomy.ListTopicsAsync(query, ct);

    [HttpPost, Authorize(Policies.ContentAuthor)]
    [ProducesResponseType<TopicDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<TopicDto>> Create(TopicRequest request, CancellationToken ct)
    {
        var result = await taxonomy.CreateTopicAsync(request, ct);
        return CreatedWithETag("topics", result.Value.Id, result);
    }

    [HttpPut("{id:guid}"), Authorize(Policies.ContentAuthor)]
    public async Task<TopicDto> Update(Guid id, TopicRequest request, CancellationToken ct) =>
        WithETag(await taxonomy.UpdateTopicAsync(id, request, this.RequireIfMatch(), ct));

    [HttpDelete("{id:guid}"), Authorize(Policies.ContentAuthor)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Archive(Guid id, CancellationToken ct)
    {
        await taxonomy.ArchiveTopicAsync(id, ct);
        return NoContent();
    }

    [HttpPut("order"), Authorize(Policies.ContentAuthor)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Reorder(ReorderRequest request, CancellationToken ct)
    {
        await taxonomy.ReorderTopicsAsync(request, ct);
        return NoContent();
    }
}
