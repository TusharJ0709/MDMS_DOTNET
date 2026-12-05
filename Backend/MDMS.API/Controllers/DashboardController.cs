using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Policy = "AuthenticatedUser")]
public sealed class DashboardController(
    IDashboardReadService dashboardReadService,
    ICustomerReadService customerReadService,
    ICurrentUserContext currentUser,
    IZoneScopeResolver zoneScope) : ControllerBase
{
    [HttpGet("end-user")]
    [ProducesResponseType(typeof(EndUserDashboardDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<EndUserDashboardDto>> GetEndUserDashboard(
        [FromQuery] string? userId,
        CancellationToken cancellationToken)
    {
        var effectiveUserId = currentUser.IsEndUser ? currentUser.DomainUserId : userId;

        if (currentUser.IsZoneAdmin && !string.IsNullOrWhiteSpace(effectiveUserId))
        {
            var adminZoneId = await zoneScope.ResolveZoneAdminZoneIdAsync(cancellationToken);
            var customer = await customerReadService.GetCustomerByIdAsync(effectiveUserId.Trim(), cancellationToken);
            if (customer is not null && !string.Equals(customer.ZoneId, adminZoneId, StringComparison.OrdinalIgnoreCase))
                return Forbid();
        }

        var data = await dashboardReadService.GetEndUserDashboardAsync(effectiveUserId, cancellationToken);
        return data is null ? NotFound() : Ok(data);
    }

    [HttpGet("zone")]
    [Authorize(Policy = "ZoneOrEnterprise")]
    [ProducesResponseType(typeof(ZoneDashboardDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ZoneDashboardDto>> GetZoneDashboard(
        [FromQuery] string? zoneId,
        CancellationToken cancellationToken)
    {
        var effectiveZoneId = currentUser.IsZoneAdmin
            ? await zoneScope.ResolveZoneAdminZoneIdAsync(cancellationToken)
            : zoneId;

        var data = await dashboardReadService.GetZoneDashboardAsync(effectiveZoneId, cancellationToken);
        return data is null ? NotFound() : Ok(data);
    }

    [HttpGet("enterprise")]
    [Authorize(Policy = "EnterpriseOnly")]
    [ProducesResponseType(typeof(EnterpriseDashboardDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<EnterpriseDashboardDto>> GetEnterpriseDashboard(CancellationToken cancellationToken)
    {
        var data = await dashboardReadService.GetEnterpriseDashboardAsync(cancellationToken);
        return Ok(data);
    }
}
