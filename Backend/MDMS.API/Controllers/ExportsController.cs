using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Policy = "ZoneOrEnterprise")]
public sealed class ExportsController(ICsvWorkflowService csvWorkflowService) : ControllerBase
{
    [HttpGet("meters")]
    public async Task<IActionResult> ExportMeters(
        [FromQuery] string? zoneId,
        [FromQuery] string? ownerId,
        [FromQuery] string? status,
        [FromQuery] string? q,
        CancellationToken ct)
    {
        var bytes = await csvWorkflowService.ExportMetersCsvAsync(zoneId, ownerId, status, q, ct);
        return File(bytes, "text/csv", $"mdms-meters-{DateTime.UtcNow:yyyyMMdd}.csv");
    }

    [HttpGet("customers")]
    public async Task<IActionResult> ExportCustomers(
        [FromQuery] string? zoneId,
        [FromQuery] string? role,
        [FromQuery] string? status,
        [FromQuery] string? q,
        CancellationToken ct)
    {
        var bytes = await csvWorkflowService.ExportCustomersCsvAsync(zoneId, role, status, q, ct);
        return File(bytes, "text/csv", $"mdms-customers-{DateTime.UtcNow:yyyyMMdd}.csv");
    }
}
