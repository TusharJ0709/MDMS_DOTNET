using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Route("api/meter-commands")]
[Authorize(Policy = "ZoneOrEnterprise")]
public sealed class MeterCommandsController(IBulkCommandService bulkCommandService) : ControllerBase
{
    [HttpPost("bulk")]
    [ProducesResponseType(typeof(BulkCommandSubmitResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> SubmitBulk([FromBody] BulkCommandSubmitRequestDto request, CancellationToken ct)
    {
        var result = await bulkCommandService.SubmitBulkCommandAsync(request, ct);
        if (result.IsForbidden) return Forbid();
        if (!result.Succeeded) return BadRequest(new ProblemDetails { Title = "Bulk command failed", Detail = result.Error });
        return Ok(result);
    }

    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<BulkCommandRequestDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<BulkCommandRequestDto>>> GetRequests(CancellationToken ct)
    {
        return Ok(await bulkCommandService.GetBulkRequestsAsync(ct));
    }

    [HttpGet("{requestId}")]
    [ProducesResponseType(typeof(BulkCommandRequestDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetRequestById(string requestId, CancellationToken ct)
    {
        var (notFound, forbidden, req) = await bulkCommandService.GetBulkRequestByIdAsync(requestId, ct);
        if (notFound) return NotFound();
        if (forbidden) return Forbid();
        return Ok(req);
    }

    [HttpGet("{requestId}/commands")]
    [ProducesResponseType(typeof(IReadOnlyList<MeterCommandDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetRequestCommands(string requestId, CancellationToken ct)
    {
        var (notFound, forbidden, items) = await bulkCommandService.GetCommandsForRequestAsync(requestId, ct);
        if (notFound) return NotFound();
        if (forbidden) return Forbid();
        return Ok(items);
    }
}
