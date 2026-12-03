using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class DashboardController(IDashboardReadService dashboardReadService) : ControllerBase
{
    [HttpGet("end-user")]
    [ProducesResponseType(typeof(EndUserDashboardDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<EndUserDashboardDto>> GetEndUserDashboard(
        [FromQuery] string? userId,
        CancellationToken cancellationToken)
    {
        var data = await dashboardReadService.GetEndUserDashboardAsync(userId, cancellationToken);
        return data is null ? NotFound() : Ok(data);
    }

    [HttpGet("zone")]
    [ProducesResponseType(typeof(ZoneDashboardDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ZoneDashboardDto>> GetZoneDashboard(
        [FromQuery] string? zoneId,
        CancellationToken cancellationToken)
    {
        var data = await dashboardReadService.GetZoneDashboardAsync(zoneId, cancellationToken);
        return data is null ? NotFound() : Ok(data);
    }

    [HttpGet("enterprise")]
    [ProducesResponseType(typeof(EnterpriseDashboardDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<EnterpriseDashboardDto>> GetEnterpriseDashboard(CancellationToken cancellationToken)
    {
        var data = await dashboardReadService.GetEnterpriseDashboardAsync(cancellationToken);
        return Ok(data);
    }
}