using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Route("api/meter-commands")]
[Authorize(Policy = "ZoneOrEnterprise")]
public sealed class MeterCommandsController(
    IBulkMeterCommandService commands,
    IMeterReadService meters,
    ICurrentUserContext currentUser,
    IZoneScopeResolver zoneScope) : ControllerBase
{
    [HttpPost("bulk")]
    [ProducesResponseType(typeof(BulkCommandSubmissionResultDto), StatusCodes.Status202Accepted)]
    public async Task<IActionResult> SubmitBulk([FromBody] BulkMeterCommandRequestDto request, CancellationToken ct)
    {
        if (request.MeterIds is null || request.MeterIds.Count == 0)
            return BadRequest(new { error = "Select at least one meter." });

        string? zoneId = null;
        if (currentUser.IsZoneAdmin)
            zoneId = await zoneScope.ResolveZoneAdminZoneIdAsync(ct);
        else
        {
            var allMeters = await meters.GetMetersAsync(cancellationToken: ct);
            var meterLookup = allMeters.ToDictionary(m => m.Id, StringComparer.OrdinalIgnoreCase);
            var selectedMeters = request.MeterIds.Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(id => meterLookup.GetValueOrDefault(id)).ToArray();
            if (selectedMeters.Any(m => m is null)) return BadRequest(new { error = "One or more selected meters were not found." });
            var zones = selectedMeters.Select(m => m!.ZoneId).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            zoneId = zones.Length == 1 ? zones[0] : null;
        }

        var result = await commands.SubmitAsync(
            request.MeterIds,
            request.CommandType,
            currentUser.Email ?? currentUser.IdentityUserId ?? "unknown",
            zoneId,
            ct);

        if (!result.Succeeded && result.Request is null)
            return BadRequest(result);
        if (!result.Succeeded)
            return AcceptedAtAction(nameof(GetRequest), new { requestId = result.Request!.Id }, result);
        return AcceptedAtAction(nameof(GetRequest), new { requestId = result.Request!.Id }, result);
    }

    [HttpGet("{requestId}")]
    [ProducesResponseType(typeof(BulkCommandRequestResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<BulkCommandRequestResultDto>> GetRequest(string requestId, CancellationToken ct)
    {
        var result = await commands.GetRequestAsync(requestId, ct);
        if (result is null) return NotFound();
        if (currentUser.IsZoneAdmin)
        {
            var zoneId = await zoneScope.ResolveZoneAdminZoneIdAsync(ct);
            var scopedMeters = await meters.GetMetersAsync(zoneId: zoneId, cancellationToken: ct);
            var allowedIds = scopedMeters.Select(m => m.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (result.Commands.Any(command => !allowedIds.Contains(command.MeterId))) return Forbid();
        }
        return Ok(result);
    }

    [HttpGet("{requestId}/commands")]
    [ProducesResponseType(typeof(IReadOnlyList<MeterCommandResultDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<MeterCommandResultDto>>> GetCommands(string requestId, CancellationToken ct)
    {
        var request = await commands.GetRequestAsync(requestId, ct);
        if (request is null) return NotFound();
        if (currentUser.IsZoneAdmin)
        {
            var zoneId = await zoneScope.ResolveZoneAdminZoneIdAsync(ct);
            var scopedMeters = await meters.GetMetersAsync(zoneId: zoneId, cancellationToken: ct);
            var allowedIds = scopedMeters.Select(m => m.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (request.Commands.Any(command => !allowedIds.Contains(command.MeterId))) return Forbid();
        }

        return Ok(await commands.GetCommandsAsync(requestId, ct) ?? []);
    }

    [HttpPost("{requestId}/retry")]
    public async Task<IActionResult> RetryPending(string requestId, CancellationToken ct)
    {
        var zoneId = currentUser.IsZoneAdmin
            ? await zoneScope.ResolveZoneAdminZoneIdAsync(ct)
            : null;
        var result = await commands.RetryPendingAsync(requestId, zoneId, ct);
        return result.Succeeded ? AcceptedAtAction(nameof(GetRequest), new { requestId }) : BadRequest(new { error = result.Error });
    }
}
