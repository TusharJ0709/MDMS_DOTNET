using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Route("api/zones")]
[Authorize(Policy = "ZoneOrEnterprise")]
public sealed class ZonesController(
    IZoneReadService zoneReadService,
    IZoneCommandService zoneCommands,
    ICurrentUserContext currentUser,
    IZoneScopeResolver zoneScope) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetAll(CancellationToken ct)
    {
        var zones = await zoneReadService.GetZonesAsync(ct);
        if (currentUser.IsZoneAdmin)
        {
            var adminZoneId = await zoneScope.ResolveZoneAdminZoneIdAsync(ct);
            zones = zones.Where(z => string.Equals(z.Id, adminZoneId, StringComparison.OrdinalIgnoreCase)).ToList();
        }
        return Ok(zones);
    }

    [HttpGet("paged")]
    public async Task<ActionResult<PagedResultDto<ZoneDto>>> GetPaged(
        [FromQuery] string? q,
        [FromQuery] string? status,
        [FromQuery] string? sortBy,
        [FromQuery] string? sortDir,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken ct = default)
    {
        var scopedZone = currentUser.IsZoneAdmin ? await zoneScope.ResolveZoneAdminZoneIdAsync(ct) : null;
        return Ok(await zoneReadService.GetZonesPagedAsync(q, status, scopedZone, sortBy, sortDir, page, pageSize, ct));
    }

    [HttpGet("map-summary")]
    public async Task<ActionResult<IReadOnlyList<ZoneMapMarkerDto>>> GetMapSummary(CancellationToken ct)
    {
        var scopedZone = currentUser.IsZoneAdmin ? await zoneScope.ResolveZoneAdminZoneIdAsync(ct) : null;
        return Ok(await zoneReadService.GetZoneMapSummariesAsync(scopedZone, ct));
    }

    [HttpGet("{zoneId}")]
    public async Task<IActionResult> GetById(string zoneId, CancellationToken ct)
    {
        if (currentUser.IsZoneAdmin)
        {
            var adminZoneId = await zoneScope.ResolveZoneAdminZoneIdAsync(ct);
            if (!string.Equals(zoneId, adminZoneId, StringComparison.OrdinalIgnoreCase))
                return Forbid();
        }

        var zone = await zoneReadService.GetZoneByIdAsync(zoneId, ct);
        return zone is null ? NotFound() : Ok(zone);
    }

    [HttpPost]
    [Authorize(Policy = "EnterpriseOnly")]
    public async Task<IActionResult> Create([FromBody] CreateZoneRequestDto request, CancellationToken ct)
    {
        var result = await zoneCommands.CreateZoneAsync(request, ct);
        return result.Succeeded ? Ok(result) : BadRequest(new { error = result.Error });
    }

    [HttpPut("{zoneId}")]
    [Authorize(Policy = "EnterpriseOnly")]
    public async Task<IActionResult> Update(string zoneId, [FromBody] UpdateZoneRequestDto request, CancellationToken ct)
    {
        var result = await zoneCommands.UpdateZoneAsync(zoneId, request, ct);
        return result.Succeeded ? Ok(result) : BadRequest(new { error = result.Error });
    }

    [HttpPatch("{zoneId}/toggle-status")]
    [Authorize(Policy = "EnterpriseOnly")]
    public async Task<IActionResult> ToggleStatus(string zoneId, CancellationToken ct)
    {
        var result = await zoneCommands.ToggleZoneStatusAsync(zoneId, ct);
        return result.Succeeded ? Ok(result) : BadRequest(new { error = result.Error });
    }
}
