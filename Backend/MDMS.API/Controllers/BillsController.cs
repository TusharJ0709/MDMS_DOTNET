using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Policy = "AuthenticatedUser")]
public sealed class BillsController(
    IBillReadService billReadService,
    IMeterReadService meterReadService,
    IPaymentWorkflowService paymentWorkflow,
    IReportService reportService,
    ICurrentUserContext currentUser,
    IZoneScopeResolver zoneScope) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<BillDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<BillDto>>> GetAll(
        [FromQuery] string? userId,
        [FromQuery] string? meterId,
        [FromQuery] string? status,
        CancellationToken cancellationToken)
    {
        if (currentUser.IsEndUser && string.IsNullOrWhiteSpace(currentUser.DomainUserId)) return Forbid();
        var scopedUser = currentUser.IsEndUser ? currentUser.DomainUserId : userId;
        var bills = await billReadService.GetBillsAsync(scopedUser, meterId, status, cancellationToken);

        if (currentUser.IsZoneAdmin)
        {
            var adminZoneId = await zoneScope.ResolveZoneAdminZoneIdAsync(cancellationToken);
            var zoneMeters = await meterReadService.GetMetersAsync(zoneId: adminZoneId, cancellationToken: cancellationToken);
            var allowedMeterIds = zoneMeters.Select(m => m.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            bills = bills.Where(b => allowedMeterIds.Contains(b.MeterId)).ToList();
        }

        return Ok(bills);
    }

    [HttpGet("paged")]
    [ProducesResponseType(typeof(PagedResultDto<BillDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResultDto<BillDto>>> GetPaged(
        [FromQuery] string? userId,
        [FromQuery] string? meterId,
        [FromQuery] string? status,
        [FromQuery] string? month,
        [FromQuery] string? q,
        [FromQuery] string? sortBy,
        [FromQuery] string? sortDir,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        if (currentUser.IsEndUser && string.IsNullOrWhiteSpace(currentUser.DomainUserId)) return Forbid();
        var scopedUser = currentUser.IsEndUser ? currentUser.DomainUserId : userId;
        var scopedZone = currentUser.IsZoneAdmin
            ? await zoneScope.ResolveZoneAdminZoneIdAsync(cancellationToken)
            : null;
        var result = await billReadService.GetBillsPagedAsync(
            scopedUser, scopedZone, meterId, status, month, q, sortBy, sortDir, page, pageSize, cancellationToken);
        return Ok(result);
    }

    [HttpGet("{id}/pdf")]
    public async Task<IActionResult> DownloadPdf(string id, CancellationToken ct)
    {
        var (bytes, fileName, notFound, forbidden) = await reportService.GenerateBillPdfAsync(id, ct);
        if (notFound) return NotFound();
        if (forbidden) return Forbid();
        return File(bytes!, "application/pdf", fileName);
    }

    [HttpGet("{id}")]
    [ProducesResponseType(typeof(BillDetailsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<BillDetailsDto>> GetById(string id, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(id))
            return BadRequest("Bill ID is required.");
        if (currentUser.IsEndUser && string.IsNullOrWhiteSpace(currentUser.DomainUserId)) return Forbid();

        var bill = await billReadService.GetBillByIdAsync(id.Trim(), cancellationToken);
        if (bill is null)
            return NotFound(new ProblemDetails
            {
                Title = "Bill not found",
                Detail = $"No bill exists with ID '{id}'."
            });

        if (currentUser.IsEndUser && !string.Equals(bill.UserId, currentUser.DomainUserId, StringComparison.OrdinalIgnoreCase))
            return Forbid();

        if (currentUser.IsZoneAdmin)
        {
            var adminZoneId = await zoneScope.ResolveZoneAdminZoneIdAsync(cancellationToken);
            var meter = await meterReadService.GetMeterByIdAsync(bill.MeterId, cancellationToken);
            if (meter is null || !string.Equals(meter.ZoneId, adminZoneId, StringComparison.OrdinalIgnoreCase))
                return Forbid();
        }

        return Ok(bill);
    }

    [HttpPost("{id}/payments/mock")]
    [Authorize(Roles = "EndUser")]
    [ProducesResponseType(typeof(MockPaymentResultDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> PayMock(string id, [FromBody] MockPaymentRequestDto request, CancellationToken ct)
    {
        var result = await paymentWorkflow.PayAsync(id, currentUser.DomainUserId ?? string.Empty, request.Method, ct);
        if (result.Transaction is null && result.Error?.Contains("not found", StringComparison.OrdinalIgnoreCase) == true)
            return NotFound(new { error = result.Error });
        if (result.Transaction is null) return Conflict(result);
        return Ok(result);
    }

    [HttpGet("{id}/payments")]
    [Authorize(Roles = "EndUser")]
    [ProducesResponseType(typeof(IReadOnlyList<PaymentTransactionDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<PaymentTransactionDto>>> GetPayments(string id, CancellationToken ct)
    {
        var bill = await billReadService.GetBillByIdAsync(id, ct);
        if (bill is null) return NotFound();
        if (!string.Equals(bill.UserId, currentUser.DomainUserId, StringComparison.OrdinalIgnoreCase)) return Forbid();
        return Ok(await paymentWorkflow.GetTransactionsAsync(id, ct));
    }

}
