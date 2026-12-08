using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Policy = "AuthenticatedUser")]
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
        var ownerId = currentUser.IsEndUser ? currentUser.DomainUserId : null;
        var scopedZone = currentUser.IsZoneAdmin
            ? await zoneScope.ResolveZoneAdminZoneIdAsync(cancellationToken)
            : (currentUser.IsEndUser ? null : zoneId);
        var alerts = await operationsReadService.GetAlertsAsync(scopedZone, severity, status, cancellationToken, ownerId);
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
        var ownerId = currentUser.IsEndUser ? currentUser.DomainUserId : null;
        var scopedZone = currentUser.IsZoneAdmin
            ? await zoneScope.ResolveZoneAdminZoneIdAsync(cancellationToken)
            : (currentUser.IsEndUser ? null : zoneId);
        var result = await operationsReadService.GetAlertsPagedAsync(
            scopedZone, severity, status, meterId, q, sortBy, sortDir, page, pageSize, cancellationToken, ownerId);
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
        if (!result.Succeeded)
        {
            if (result.Error?.StartsWith("Access denied", StringComparison.OrdinalIgnoreCase) == true)
                return Forbid();
            return BadRequest(new { error = result.Error });
        }
        return Ok(result);
    }

    [HttpPost("{id}/resolve")]
    [HttpPatch("{id}/resolve")]
    [Authorize(Policy = "ZoneOrEnterprise")]
    public async Task<IActionResult> Resolve(string id, CancellationToken ct)
    {
        var result = await operationsCommandService.UpdateAlertStatusAsync(id, "Resolved", ct);
        if (!result.Succeeded)
        {
            if (result.Error?.StartsWith("Access denied", StringComparison.OrdinalIgnoreCase) == true)
                return Forbid();
            return BadRequest(new { error = result.Error });
        }
        return Ok(result);
    }
}
