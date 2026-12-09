using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Route("api/high-consumption-alerts")]
[Authorize(Policy = "AuthenticatedUser")]
public sealed class HighConsumptionAlertsController(
    IHighConsumptionAlertService alerts,
    ICurrentUserContext currentUser,
    IZoneScopeResolver zoneScope) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<HighConsumptionAlertDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<HighConsumptionAlertDto>>> GetAll([FromQuery] string? zoneId, CancellationToken ct)
    {
        if (currentUser.IsEndUser && string.IsNullOrWhiteSpace(currentUser.DomainUserId)) return Forbid();
        var ownerId = currentUser.IsEndUser ? currentUser.DomainUserId : null;
        var scopedZone = currentUser.IsZoneAdmin
            ? await zoneScope.ResolveZoneAdminZoneIdAsync(ct)
            : zoneId;
        return Ok(await alerts.GetAlertsAsync(ownerId, scopedZone, ct));
    }
}
