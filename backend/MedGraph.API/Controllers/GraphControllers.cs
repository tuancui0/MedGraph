using MedGraph.API.Common;
using MedGraph.Modules.KnowledgeGraph.Application;
using MedGraph.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace MedGraph.API.Controllers;

public record RelationComment(string? Comment);

[Route("api/v1/graph")]
public class GraphController(GraphQueryService graph) : ApiController
{
    /// <summary>A bounded neighbourhood of a concept, or the most connected concepts of a specialty.</summary>
    [HttpGet]
    public Task<GraphResponse> Get([FromQuery] GraphQuery query, CancellationToken ct) => graph.GetAsync(query, ct);

    [HttpGet("nodes/{id:guid}")]
    public Task<GraphNodeDetail> Node(Guid id, [FromQuery] bool includeUnpublished, CancellationToken ct) =>
        graph.NodeAsync(id, includeUnpublished, ct);

    [HttpGet("nodes/{id:guid}/neighbors")]
    public Task<GraphResponse> Neighbors(Guid id, [FromQuery] NeighborQuery query, CancellationToken ct) =>
        graph.NeighborsAsync(id, query, ct);

    [HttpGet("search")]
    public Task<IReadOnlyList<GraphNode>> Search([FromQuery] GraphSearchQuery query, CancellationToken ct) =>
        graph.SearchAsync(query, ct);

    [HttpGet("path")]
    public Task<GraphPath> Path([FromQuery] PathQuery query, CancellationToken ct) => graph.PathAsync(query, ct);
}

[Route("api/v1/unreviewed/graph")]
public class UnreviewedGraphController(GraphQueryService graph) : ApiController
{
    /// <summary>Concepts and relationships waiting for review; 404 while unreviewed material is switched off.</summary>
    [HttpGet]
    public Task<GraphResponse> Get(CancellationToken ct) => graph.UnreviewedAsync(ct);
}

[Route("api/v1/graph/relation-types")]
public class RelationTypesController(RelationService relations) : ApiController
{
    [HttpGet]
    public Task<IReadOnlyList<RelationTypeDto>> List(CancellationToken ct) => relations.ListTypesAsync(ct);

    [HttpPost, Authorize(Policies.AdminOnly)]
    [ProducesResponseType<RelationTypeDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<RelationTypeDto>> Create(RelationTypeRequest request, CancellationToken ct)
    {
        var dto = await relations.CreateTypeAsync(request, ct);
        this.SetETag(dto.Version);
        return Created($"/api/v1/graph/relation-types/{dto.Id}", dto);
    }

    [HttpPut("{id:guid}"), Authorize(Policies.AdminOnly)]
    public async Task<RelationTypeDto> Update(Guid id, RelationTypeRequest request, CancellationToken ct)
    {
        var dto = await relations.UpdateTypeAsync(id, request, this.RequireIfMatch(), ct);
        this.SetETag(dto.Version);
        return dto;
    }
}

[Route("api/v1/graph/relations"), Authorize(Policies.ContentAuthor)]
public class RelationsController(RelationService relations) : ApiController
{
    [HttpGet]
    public Task<PagedResult<RelationRow>> List([FromQuery] RelationListQuery query, CancellationToken ct) =>
        relations.ListAsync(query, ct);

    [HttpGet("{id:guid}")]
    public async Task<RelationDto> Get(Guid id, CancellationToken ct) => WithETag(await relations.GetAsync(id, ct));

    [HttpPost]
    [ProducesResponseType<RelationDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<RelationDto>> Create(RelationRequest request, CancellationToken ct)
    {
        var dto = WithETag(await relations.CreateAsync(request, ct));
        return Created($"/api/v1/graph/relations/{dto.Relation.Id}", dto);
    }

    [HttpPut("{id:guid}")]
    public async Task<RelationDto> Update(Guid id, RelationRequest request, CancellationToken ct) =>
        WithETag(await relations.UpdateAsync(id, request, this.RequireIfMatch(), ct));

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await relations.DeleteAsync(id, ct);
        return NoContent();
    }

    [HttpPost("{id:guid}/submit")]
    public Task<RelationDto> Submit(Guid id, CancellationToken ct) => Act(id, RelationAction.Submit, null, ct);

    [HttpPost("{id:guid}/withdraw")]
    public Task<RelationDto> Withdraw(Guid id, CancellationToken ct) => Act(id, RelationAction.Withdraw, null, ct);

    [HttpPost("{id:guid}/claim"), Authorize(Policies.MedicalReviewer)]
    public Task<RelationDto> Claim(Guid id, CancellationToken ct) => Act(id, RelationAction.Claim, null, ct);

    [HttpPost("{id:guid}/approve"), Authorize(Policies.MedicalReviewer)]
    public Task<RelationDto> Approve(Guid id,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] RelationComment? body, CancellationToken ct) =>
        Act(id, RelationAction.Approve, body?.Comment, ct);

    [HttpPost("{id:guid}/request-changes"), Authorize(Policies.MedicalReviewer)]
    public Task<RelationDto> RequestChanges(Guid id, RelationComment body, CancellationToken ct) =>
        Act(id, RelationAction.RequestChanges, body.Comment, ct);

    [HttpPost("{id:guid}/reject"), Authorize(Policies.MedicalReviewer)]
    public Task<RelationDto> Reject(Guid id, RelationComment body, CancellationToken ct) =>
        Act(id, RelationAction.Reject, body.Comment, ct);

    [HttpPost("{id:guid}/reopen"), Authorize(Policies.MedicalReviewer)]
    public Task<RelationDto> Reopen(Guid id, CancellationToken ct) => Act(id, RelationAction.Reopen, null, ct);

    [HttpPost("{id:guid}/publish"), Authorize(Policies.ReviewerOrAdmin)]
    public Task<RelationDto> Publish(Guid id, CancellationToken ct) => Act(id, RelationAction.Publish, null, ct);

    private async Task<RelationDto> Act(Guid id, RelationAction action, string? comment, CancellationToken ct) =>
        WithETag(await relations.ActAsync(id, action, comment, this.RequireIfMatch(), ct));

    private RelationDto WithETag(Versioned<RelationDto> result)
    {
        this.SetETag(result.Version);
        return result.Value;
    }
}
