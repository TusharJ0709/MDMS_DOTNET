using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Policy = "ZoneOrEnterprise")]
public sealed class AlertsController(
    IOperationsReadService operationsReadService,
    IOperationsCommandService operationsCommandService,
    ICurrentUserContext currentUser,
    IZoneScopeResolver zoneScope) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<AlertDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<AlertDto>>> GetAll(
        [FromQuery] string? zoneId,
        [FromQuery] string? severity,
        [FromQuery] string? status,
        CancellationToken cancellationToken)
    {
        var scopedZone = currentUser.IsZoneAdmin
            ? await zoneScope.ResolveZoneAdminZoneIdAsync(cancellationToken)
            : zoneId;
        var alerts = await operationsReadService.GetAlertsAsync(scopedZone, severity, status, cancellationToken);
        return Ok(alerts);
    }

    [HttpGet("paged")]
    [ProducesResponseType(typeof(PagedResultDto<AlertDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResultDto<AlertDto>>> GetPaged(
        [FromQuery] string? zoneId,
        [FromQuery] string? severity,
        [FromQuery] string? status,
        [FromQuery] string? meterId,
        [FromQuery] string? q,
        [FromQuery] string? sortBy,
        [FromQuery] string? sortDir,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        var scopedZone = currentUser.IsZoneAdmin
            ? await zoneScope.ResolveZoneAdminZoneIdAsync(cancellationToken)
            : zoneId;
        var result = await operationsReadService.GetAlertsPagedAsync(
            scopedZone, severity, status, meterId, q, sortBy, sortDir, page, pageSize, cancellationToken);
        return Ok(result);
    }

    [HttpPatch("{id}/status")]
    [Authorize(Policy = "ZoneOrEnterprise")]
    public async Task<IActionResult> UpdateStatus(
        string id,
        [FromBody] UpdateAlertStatusRequestDto request,
        CancellationToken ct)
    {
        var result = await operationsCommandService.UpdateAlertStatusAsync(id, request.Status, ct);
        if (!result.Succeeded) return BadRequest(new { error = result.Error });
        return Ok(result);
    }
}
