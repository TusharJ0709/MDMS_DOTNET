using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Route("api/billing")]
[Authorize(Policy = "AuthenticatedUser")]
public sealed class BillingController(
    IBillingWorkflowService billing,
    IMeterReadService meters,
    ICurrentUserContext currentUser,
    IZoneScopeResolver zoneScope) : ControllerBase
{
    [HttpPost("generate")]
    [ProducesResponseType(typeof(BillingWorkflowResultDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> Generate([FromBody] GenerateBillRequestDto request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.MeterId) || string.IsNullOrWhiteSpace(request.Month))
            return BadRequest(new { error = "Meter and billing month are required." });

        var meter = await meters.GetMeterByIdAsync(request.MeterId.Trim(), ct);
        if (meter is null) return NotFound(new { error = "Meter was not found." });

        if (currentUser.IsEndUser && !string.Equals(meter.OwnerId, currentUser.DomainUserId, StringComparison.OrdinalIgnoreCase))
            return Forbid();

        if (currentUser.IsZoneAdmin)
        {
            var assignedZone = await zoneScope.ResolveZoneAdminZoneIdAsync(ct);
            if (!string.Equals(meter.ZoneId, assignedZone, StringComparison.OrdinalIgnoreCase)) return Forbid();
        }

        var result = await billing.GenerateBillAsync(meter.Id, request.Month.Trim(), ct);
        if (!result.Succeeded)
        {
            if (result.Error?.Contains("already exists", StringComparison.OrdinalIgnoreCase) == true)
                return Conflict(new { error = result.Error });
            return BadRequest(new { error = result.Error });
        }

        return Ok(result);
    }
}
