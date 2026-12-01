using MedGraph.API.Common;
using MedGraph.Modules.References.Application;
using MedGraph.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MedGraph.API.Controllers;

[Route("api/v1/references"), Authorize(Policies.ContentAuthor)]
public class ReferencesController(ReferenceService references) : ApiController
{
    [HttpGet]
    public Task<PagedResult<ReferenceDto>> List([FromQuery] ReferenceListQuery query, CancellationToken ct) =>
        references.ListAsync(query, ct);

    [HttpGet("{id:guid}")]
    public async Task<ReferenceDto> Get(Guid id, CancellationToken ct) => WithETag(await references.GetAsync(id, ct));

    [HttpPost]
    [ProducesResponseType<ReferenceDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<ReferenceDto>> Create(ReferenceRequest request, CancellationToken ct)
    {
        var dto = WithETag(await references.CreateAsync(request, ct));
        return Created($"/api/v1/references/{dto.Id}", dto);
    }

    [HttpPut("{id:guid}")]
    public async Task<ReferenceDto> Update(Guid id, ReferenceRequest request, CancellationToken ct) =>
        WithETag(await references.UpdateAsync(id, request, this.RequireIfMatch(), ct));

    [HttpPost("{id:guid}/verify"), Authorize(Policies.MedicalReviewer)]
    public async Task<ReferenceDto> Verify(Guid id, CancellationToken ct) =>
        WithETag(await references.VerifyAsync(id, this.RequireIfMatch(), ct));

    [HttpDelete("{id:guid}"), Authorize(Policies.AdminOnly)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Archive(Guid id, CancellationToken ct)
    {
        await references.ArchiveAsync(id, ct);
        return NoContent();
    }

    private ReferenceDto WithETag((ReferenceDto Value, uint Version) result)
    {
        this.SetETag(result.Version);
        return result.Value;
    }
}
