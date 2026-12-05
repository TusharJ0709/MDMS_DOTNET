using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Policy = "AuthenticatedUser")]
public sealed class CustomersController(
    ICustomerReadService customerReadService,
    ICustomerCommandService customerCommandService,
    ICsvWorkflowService csvWorkflowService,
    ICurrentUserContext currentUser,
    IZoneScopeResolver zoneScope) : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = "ZoneOrEnterprise")]
    [ProducesResponseType(typeof(IReadOnlyList<CustomerDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<CustomerDto>>> GetAll(
        [FromQuery] string? zoneId,
        [FromQuery] string? role,
        [FromQuery] string? status,
        [FromQuery] string? q,
        CancellationToken cancellationToken)
    {
        var scopedZone = currentUser.IsZoneAdmin
            ? await zoneScope.ResolveZoneAdminZoneIdAsync(cancellationToken)
            : zoneId;
        var scopedRole = currentUser.IsZoneAdmin ? "end-user" : role;
        var customers = await customerReadService.GetCustomersAsync(scopedZone, scopedRole, status, q, cancellationToken);
        return Ok(customers);
    }

    [HttpGet("paged")]
    [Authorize(Policy = "ZoneOrEnterprise")]
    [ProducesResponseType(typeof(PagedResultDto<CustomerDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResultDto<CustomerDto>>> GetPaged(
        [FromQuery] string? zoneId,
        [FromQuery] string? role,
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
        var scopedRole = currentUser.IsZoneAdmin ? "end-user" : role;
        var result = await customerReadService.GetCustomersPagedAsync(
            scopedZone, scopedRole, status, q, sortBy, sortDir, page, pageSize, cancellationToken);
        return Ok(result);
    }

    [HttpGet("{id}")]
    [ProducesResponseType(typeof(CustomerDetailsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CustomerDetailsDto>> GetById(string id, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(id))
            return BadRequest("Customer ID is required.");

        var trimmedId = id.Trim();
        if (currentUser.IsEndUser && !string.Equals(trimmedId, currentUser.DomainUserId, StringComparison.OrdinalIgnoreCase))
            return Forbid();

        var customer = await customerReadService.GetCustomerByIdAsync(trimmedId, cancellationToken);
        if (customer is null) return NotFound();

        if (currentUser.IsZoneAdmin)
        {
            var adminZoneId = await zoneScope.ResolveZoneAdminZoneIdAsync(cancellationToken);
            if (!string.Equals(customer.ZoneId, adminZoneId, StringComparison.OrdinalIgnoreCase))
                return Forbid();
        }

        return Ok(customer);
    }

    [HttpPost]
    [Authorize(Policy = "ZoneOrEnterprise")]
    public async Task<IActionResult> Create([FromBody] CreateCustomerRequestDto request, CancellationToken ct)
    {
        var result = await customerCommandService.CreateCustomerAsync(request, ct);
        if (!result.Succeeded) return BadRequest(new { error = result.Error });
        return Ok(result);
    }

    [HttpPut("{id}")]
    [Authorize(Policy = "ZoneOrEnterprise")]
    public async Task<IActionResult> Update(string id, [FromBody] UpdateCustomerRequestDto request, CancellationToken ct)
    {
        var result = await customerCommandService.UpdateCustomerAsync(id, request, ct);
        if (!result.Succeeded) return BadRequest(new { error = result.Error });
        return Ok(result);
    }

    [HttpPatch("{id}/toggle-status")]
    [Authorize(Policy = "ZoneOrEnterprise")]
    public async Task<IActionResult> ToggleStatus(string id, CancellationToken ct)
    {
        var result = await customerCommandService.ToggleCustomerStatusAsync(id, ct);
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
            return BadRequest(new { error = "At least one user ID is required." });

        var result = await csvWorkflowService.BulkDeactivateCustomersAsync(request.Ids, ct);
        return Ok(result);
    }
}
