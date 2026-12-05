using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Policy = "AuthenticatedUser")]
public sealed class ReportsController(
    IReportService reportService,
    ICsvWorkflowService csvWorkflowService) : ControllerBase
{
    [HttpGet("consumption")]
    public async Task<IActionResult> GetConsumption(
        [FromQuery] string scope = "zone",
        [FromQuery] string period = "month",
        [FromQuery] string? zoneId = null,
        [FromQuery] string? meterId = null,
        [FromQuery] DateOnly? from = null,
        [FromQuery] DateOnly? to = null,
        [FromQuery] string format = "json",
        CancellationToken ct = default)
    {
        var fmt = (format ?? "json").Trim().ToLowerInvariant();
        if (fmt == "csv")
        {
            var (bytes, fileName, forbidden) = await reportService.ExportConsumptionReportCsvAsync(
                scope, period, zoneId, meterId, from, to, ct);
            if (forbidden) return Forbid();
            if (bytes is null) return NotFound();
            return File(bytes, "text/csv", fileName);
        }

        if (fmt == "pdf")
        {
            var (bytes, fileName, forbidden) = await reportService.ExportConsumptionReportPdfAsync(
                scope, period, zoneId, meterId, from, to, ct);
            if (forbidden) return Forbid();
            if (bytes is null) return NotFound();
            return File(bytes, "application/pdf", fileName);
        }

        var (report, isForbidden) = await reportService.GetConsumptionReportAsync(
            scope, period, zoneId, meterId, from, to, ct);
        if (isForbidden) return Forbid();
        return report is null ? NotFound() : Ok(report);
    }

    [HttpGet("audit-logs")]
    [Authorize(Policy = "EnterpriseOnly")]
    public async Task<IActionResult> ExportAuditLogs(
        [FromQuery] string? user = null,
        [FromQuery] string? action = null,
        [FromQuery] string? resource = null,
        [FromQuery] string? status = null,
        [FromQuery] DateOnly? from = null,
        [FromQuery] DateOnly? to = null,
        [FromQuery] string format = "csv",
        CancellationToken ct = default)
    {
        var fmt = (format ?? "csv").Trim().ToLowerInvariant();
        if (fmt == "pdf")
        {
            var pdfBytes = await reportService.ExportAuditLogsPdfAsync(user, action, resource, status, from, to, ct);
            return File(pdfBytes, "application/pdf", $"mdms-audit-logs-{DateTime.UtcNow:yyyyMMdd}.pdf");
        }

        var csvBytes = await csvWorkflowService.ExportAuditLogsCsvAsync(user, action, resource, status, from, to, ct);
        return File(csvBytes, "text/csv", $"mdms-audit-logs-{DateTime.UtcNow:yyyyMMdd}.csv");
    }
}
