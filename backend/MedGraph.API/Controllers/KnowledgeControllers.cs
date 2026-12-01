using MedGraph.API.Common;
using MedGraph.Modules.Knowledge.Application;
using MedGraph.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace MedGraph.API.Controllers;

[Route("api/v1/knowledge")]
public class KnowledgeController(CatalogService catalog) : ApiController
{
    /// <summary>Published concepts only.</summary>
    [HttpGet]
    public Task<PagedResult<KnowledgeSummary>> List([FromQuery] KnowledgeListQuery query, CancellationToken ct) =>
        catalog.ListPublishedAsync(query, ct);

    /// <summary>The published lesson for a concept id or slug.</summary>
    [HttpGet("{idOrSlug}")]
    public Task<KnowledgeDetail> Get(string idOrSlug, CancellationToken ct) => catalog.GetPublishedAsync(idOrSlug, ct);

    [HttpGet("manage"), Authorize(Policies.ContentAuthor)]
    public Task<PagedResult<ManageKnowledgeRow>> Manage([FromQuery] ManageKnowledgeQuery query, CancellationToken ct) =>
        catalog.ListForManagementAsync(query, ct);

    [HttpGet("duplicates"), Authorize(Policies.ContentAuthor)]
    public Task<IReadOnlyList<DuplicateCandidate>> Duplicates([FromQuery] string? name, [FromQuery] Guid? typeId,
        CancellationToken ct) => catalog.FindDuplicatesAsync(name, typeId, ct);

    [HttpGet("{id:guid}/manage"), Authorize(Policies.ContentAuthor)]
    public async Task<ManageKnowledgeDto> GetForManagement(Guid id, CancellationToken ct) =>
        WithETag(await catalog.GetForManagementAsync(id, ct));

    [HttpPost, Authorize(Policies.ContentAuthor)]
    [ProducesResponseType<ManageKnowledgeDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<ManageKnowledgeDto>> Create(CreateKnowledgeRequest request, CancellationToken ct)
    {
        var dto = WithETag(await catalog.CreateAsync(request, ct));
        return Created($"/api/v1/knowledge/{dto.Id}/manage", dto);
    }

    [HttpPut("{id:guid}"), Authorize(Policies.ContentAuthor)]
    public async Task<ManageKnowledgeDto> Update(Guid id, UpdateKnowledgeRequest request, CancellationToken ct) =>
        WithETag(await catalog.UpdateAsync(id, request, this.RequireIfMatch(), ct));

    [HttpDelete("{id:guid}"), Authorize(Policies.AdminOnly)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Archive(Guid id, CancellationToken ct)
    {
        await catalog.ArchiveAsync(id, ct);
        return NoContent();
    }

    private ManageKnowledgeDto WithETag(Versioned<ManageKnowledgeDto> result)
    {
        this.SetETag(result.Version);
        return result.Value;
    }
}

[Route("api/v1/knowledge/{id:guid}/versions"), Authorize(Policies.ContentAuthor)]
public class KnowledgeVersionsController(VersionService versions) : ApiController
{
    [HttpGet]
    public Task<IReadOnlyList<VersionSummary>> List(Guid id, CancellationToken ct) => versions.ListAsync(id, ct);

    [HttpPost]
    [ProducesResponseType<VersionDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<VersionDto>> Create(Guid id, CancellationToken ct)
    {
        var dto = WithETag(await versions.CreateDraftAsync(id, ct));
        return Created($"/api/v1/knowledge/{id}/versions/{dto.Id}", dto);
    }

    [HttpGet("{versionId:guid}")]
    public async Task<VersionDto> Get(Guid id, Guid versionId, CancellationToken ct) =>
        WithETag(await versions.GetAsync(id, versionId, ct));

    [HttpPut("{versionId:guid}"), RequestSizeLimit(2_000_000)]
    public async Task<VersionDto> Save(Guid id, Guid versionId, SaveVersionRequest request, CancellationToken ct) =>
        WithETag(await versions.SaveAsync(id, versionId, request, this.RequireIfMatch(), ct));

    [HttpPut("{versionId:guid}/references")]
    public async Task<VersionDto> SetReferences(Guid id, Guid versionId, SetReferencesRequest request, CancellationToken ct) =>
        WithETag(await versions.SetReferencesAsync(id, versionId, request, this.RequireIfMatch(), ct));

    [HttpPost("{versionId:guid}/submit")]
    public async Task<VersionDto> Submit(Guid id, Guid versionId, CancellationToken ct) =>
        WithETag(await versions.SubmitAsync(id, versionId, this.RequireIfMatch(), ct));

    [HttpPost("{versionId:guid}/withdraw")]
    public async Task<VersionDto> Withdraw(Guid id, Guid versionId, CancellationToken ct) =>
        WithETag(await versions.WithdrawAsync(id, versionId, this.RequireIfMatch(), ct));

    [HttpPost("{versionId:guid}/claim"), Authorize(Policies.MedicalReviewer)]
    public async Task<VersionDto> Claim(Guid id, Guid versionId, CancellationToken ct) =>
        WithETag(await versions.ClaimAsync(id, versionId, this.RequireIfMatch(), ct));

    [HttpPost("{versionId:guid}/approve"), Authorize(Policies.MedicalReviewer)]
    public async Task<VersionDto> Approve(Guid id, Guid versionId,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ReviewCommentRequest? request, CancellationToken ct) =>
        WithETag(await versions.ApproveAsync(id, versionId, request?.Comment, this.RequireIfMatch(), ct));

    [HttpPost("{versionId:guid}/request-changes"), Authorize(Policies.MedicalReviewer)]
    public async Task<VersionDto> RequestChanges(Guid id, Guid versionId, ReviewCommentRequest request, CancellationToken ct) =>
        WithETag(await versions.RequestChangesAsync(id, versionId, request.Comment, this.RequireIfMatch(), ct));

    [HttpPost("{versionId:guid}/reject"), Authorize(Policies.MedicalReviewer)]
    public async Task<VersionDto> Reject(Guid id, Guid versionId, ReviewCommentRequest request, CancellationToken ct) =>
        WithETag(await versions.RejectAsync(id, versionId, request.Comment, this.RequireIfMatch(), ct));

    [HttpPost("{versionId:guid}/reopen"), Authorize(Policies.MedicalReviewer)]
    public async Task<VersionDto> Reopen(Guid id, Guid versionId,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ReviewCommentRequest? request, CancellationToken ct) =>
        WithETag(await versions.ReopenAsync(id, versionId, request?.Comment, this.RequireIfMatch(), ct));

    [HttpPost("{versionId:guid}/publish"), Authorize(Policies.ReviewerOrAdmin)]
    public async Task<VersionDto> Publish(Guid id, Guid versionId,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] PublishRequest? request, CancellationToken ct) =>
        WithETag(await versions.PublishAsync(id, versionId, request?.ReviewDueAt, this.RequireIfMatch(), ct));

    private VersionDto WithETag(Versioned<VersionDto> result)
    {
        this.SetETag(result.Version);
        return result.Value;
    }
}

[Route("api/v1/reviews")]
public class ReviewsController(VersionService versions) : ApiController
{
    /// <summary>Content waiting for a decision, excluding the caller's own work.</summary>
    [HttpGet("queue"), Authorize(Policies.MedicalReviewer)]
    public Task<PagedResult<ReviewQueueItem>> Queue([FromQuery] PageQuery query, CancellationToken ct) =>
        versions.ReviewQueueAsync(query, ct);
}

/// <summary>Lessons still waiting for medical review, readable only while an administrator allows it.</summary>
[Route("api/v1/unreviewed")]
public class UnreviewedController(UnreviewedService unreviewed) : ApiController
{
    [HttpGet("access")]
    public Task<UnreviewedAccess> Access(CancellationToken ct) => unreviewed.GetAccessAsync(ct);

    [HttpPut("access"), Authorize(Policies.AdminOnly)]
    public Task<UnreviewedAccess> SetAccess(UnreviewedAccess request, CancellationToken ct) =>
        unreviewed.SetAccessAsync(request, ct);

    [HttpGet("lessons")]
    public Task<PagedResult<UnreviewedLessonRow>> List([FromQuery] PageQuery query, CancellationToken ct) =>
        unreviewed.ListAsync(query, ct);

    [HttpGet("lessons/{id:guid}")]
    public Task<UnreviewedLesson> Get(Guid id, CancellationToken ct) => unreviewed.GetAsync(id, ct);
}

[Route("api/v1/knowledge-types")]
public class KnowledgeTypesController(CatalogService catalog) : ApiController
{
    [HttpGet]
    public Task<IReadOnlyList<KnowledgeTypeDto>> List(CancellationToken ct) => catalog.ListTypesAsync(ct);

    [HttpPost, Authorize(Policies.AdminOnly)]
    [ProducesResponseType<KnowledgeTypeDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<KnowledgeTypeDto>> Create(KnowledgeTypeRequest request, CancellationToken ct)
    {
        var dto = await catalog.CreateTypeAsync(request, ct);
        this.SetETag(dto.Version);
        return Created($"/api/v1/knowledge-types/{dto.Id}", dto);
    }

    /// <summary>Send the item's <c>version</c> from the list as If-Match.</summary>
    [HttpPut("{id:guid}"), Authorize(Policies.AdminOnly)]
    public async Task<KnowledgeTypeDto> Update(Guid id, KnowledgeTypeRequest request, CancellationToken ct)
    {
        var dto = await catalog.UpdateTypeAsync(id, request, this.RequireIfMatch(), ct);
        this.SetETag(dto.Version);
        return dto;
    }
}
