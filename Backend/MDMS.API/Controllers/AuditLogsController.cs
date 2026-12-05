using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Route("api/audit-logs")]
[Authorize(Policy = "EnterpriseOnly")]
public sealed class AuditLogsController(IOperationsReadService operationsReadService) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<AuditLogDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<AuditLogDto>>> GetAll(
        [FromQuery] string? user,
        [FromQuery] string? status,
        [FromQuery] DateOnly? date,
        CancellationToken cancellationToken)
    {
        var logs = await operationsReadService.GetAuditLogsAsync(user, status, date, cancellationToken);
        return Ok(logs);
    }

    [HttpGet("paged")]
    [ProducesResponseType(typeof(PagedResultDto<AuditLogDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResultDto<AuditLogDto>>> GetPaged(
        [FromQuery] string? user,
        [FromQuery] string? action,
        [FromQuery] string? resource,
        [FromQuery] string? status,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        [FromQuery] string? sortBy,
        [FromQuery] string? sortDir,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 15,
        CancellationToken cancellationToken = default)
    {
        var result = await operationsReadService.GetAuditLogsPagedAsync(
            user, action, resource, status, from, to, sortBy, sortDir, page, pageSize, cancellationToken);
        return Ok(result);
    }
}
