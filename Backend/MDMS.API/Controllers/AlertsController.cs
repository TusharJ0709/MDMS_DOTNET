using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class AlertsController(IOperationsReadService operationsReadService) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<AlertDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<AlertDto>>> GetAll(
        [FromQuery] string? zoneId,
        [FromQuery] string? severity,
        [FromQuery] string? status,
        CancellationToken cancellationToken)
    {
        var alerts = await operationsReadService.GetAlertsAsync(zoneId, severity, status, cancellationToken);
        return Ok(alerts);
    }
}