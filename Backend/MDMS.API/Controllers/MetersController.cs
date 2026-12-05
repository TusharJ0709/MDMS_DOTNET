using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Policy = "AuthenticatedUser")]
public sealed class MetersController(
    IMeterReadService meterReadService,
    IMeterCommandService meterCommandService,
    ICsvWorkflowService csvWorkflowService,
    ICurrentUserContext currentUser,
    IZoneScopeResolver zoneScope) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<MeterDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<MeterDto>>> GetAll(
        [FromQuery] string? zoneId,
        [FromQuery] string? ownerId,
        [FromQuery] string? status,
        [FromQuery] string? q,
        CancellationToken cancellationToken)
    {
        var scopedZone = currentUser.IsZoneAdmin
            ? await zoneScope.ResolveZoneAdminZoneIdAsync(cancellationToken)
            : zoneId;
        var scopedOwner = currentUser.IsEndUser ? currentUser.DomainUserId : ownerId;
        var meters = await meterReadService.GetMetersAsync(scopedZone, scopedOwner, status, q, cancellationToken);
        return Ok(meters);
    }

    [HttpGet("paged")]
    [ProducesResponseType(typeof(PagedResultDto<MeterDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResultDto<MeterDto>>> GetPaged(
        [FromQuery] string? zoneId,
        [FromQuery] string? ownerId,
        [FromQuery] string? status,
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
        var scopedOwner = currentUser.IsEndUser ? currentUser.DomainUserId : ownerId;
        var result = await meterReadService.GetMetersPagedAsync(
            scopedZone, scopedOwner, status, q, sortBy, sortDir, page, pageSize, cancellationToken);
        return Ok(result);
    }

    [HttpGet("{id}")]
    [ProducesResponseType(typeof(MeterDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MeterDto>> GetById(string id, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(id))
            return BadRequest("Meter ID is required.");

        var meter = await meterReadService.GetMeterByIdAsync(id.Trim(), cancellationToken);
        if (meter is null) return NotFound();

        if (currentUser.IsZoneAdmin)
        {
            var adminZoneId = await zoneScope.ResolveZoneAdminZoneIdAsync(cancellationToken);
            if (!string.Equals(meter.ZoneId, adminZoneId, StringComparison.OrdinalIgnoreCase))
                return Forbid();
        }
        if (currentUser.IsEndUser && !string.Equals(meter.OwnerId, currentUser.DomainUserId, StringComparison.OrdinalIgnoreCase))
            return Forbid();

        return Ok(meter);
    }

    [HttpGet("{id}/readings")]
    [ProducesResponseType(typeof(MeterReadingsResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MeterReadingsResponseDto>> GetReadings(
        string id,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(id))
            return BadRequest("Meter ID is required.");

        var trimmedId = id.Trim();
        var meter = await meterReadService.GetMeterByIdAsync(trimmedId, cancellationToken);
        if (meter is null) return NotFound();

        if (currentUser.IsZoneAdmin)
        {
            var adminZoneId = await zoneScope.ResolveZoneAdminZoneIdAsync(cancellationToken);
            if (!string.Equals(meter.ZoneId, adminZoneId, StringComparison.OrdinalIgnoreCase))
                return Forbid();
        }
        if (currentUser.IsEndUser && !string.Equals(meter.OwnerId, currentUser.DomainUserId, StringComparison.OrdinalIgnoreCase))
            return Forbid();

        var readings = await meterReadService.GetMeterReadingsAsync(trimmedId, from, to, cancellationToken);
        if (readings is null) return NotFound();
        return Ok(readings);
    }

    [HttpGet("{id}/readings/paged")]
    [ProducesResponseType(typeof(PagedResultDto<DailyReadingDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedResultDto<DailyReadingDto>>> GetDailyReadingsPaged(
        string id,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        [FromQuery] string? sortBy,
        [FromQuery] string? sortDir,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(id))
            return BadRequest("Meter ID is required.");

        var trimmedId = id.Trim();
        var meter = await meterReadService.GetMeterByIdAsync(trimmedId, cancellationToken);
        if (meter is null) return NotFound();

        if (currentUser.IsZoneAdmin)
        {
            var adminZoneId = await zoneScope.ResolveZoneAdminZoneIdAsync(cancellationToken);
            if (!string.Equals(meter.ZoneId, adminZoneId, StringComparison.OrdinalIgnoreCase))
                return Forbid();
        }
        if (currentUser.IsEndUser && !string.Equals(meter.OwnerId, currentUser.DomainUserId, StringComparison.OrdinalIgnoreCase))
            return Forbid();

        var paged = await meterReadService.GetMeterDailyReadingsPagedAsync(
            trimmedId, from, to, sortBy, sortDir, page, pageSize, cancellationToken);
        return paged is null ? NotFound() : Ok(paged);
    }

    [HttpPost]
    [Authorize(Policy = "ZoneOrEnterprise")]
    public async Task<IActionResult> Create([FromBody] CreateMeterRequestDto request, CancellationToken ct)
    {
        var result = await meterCommandService.CreateMeterAsync(request, ct);
        if (!result.Succeeded) return BadRequest(new { error = result.Error });
        return Ok(result);
    }

    [HttpPut("{id}")]
    [Authorize(Policy = "ZoneOrEnterprise")]
    public async Task<IActionResult> Update(string id, [FromBody] UpdateMeterRequestDto request, CancellationToken ct)
    {
        var result = await meterCommandService.UpdateMeterAsync(id, request, ct);
        if (!result.Succeeded) return BadRequest(new { error = result.Error });
        return Ok(result);
    }

    [HttpPatch("{id}/toggle-status")]
    [Authorize(Policy = "ZoneOrEnterprise")]
    public async Task<IActionResult> ToggleStatus(string id, CancellationToken ct)
    {
        var result = await meterCommandService.ToggleMeterStatusAsync(id, ct);
        if (!result.Succeeded) return BadRequest(new { error = result.Error });
        return Ok(result);
    }

    [HttpPost("bulk-deactivate")]
    [Authorize(Policy = "ZoneOrEnterprise")]
    public async Task<ActionResult<BulkActionResultDto>> BulkDeactivate(
        [FromBody] BulkDeactivateRequestDto request,
        CancellationToken ct)
    {
        if (request.Ids is null || request.Ids.Count == 0)
            return BadRequest(new { error = "At least one meter ID is required." });

        var result = await csvWorkflowService.BulkDeactivateMetersAsync(request.Ids, ct);
        return Ok(result);
    }
}
