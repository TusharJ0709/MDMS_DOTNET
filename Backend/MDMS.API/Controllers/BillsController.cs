using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class BillsController(IBillReadService billReadService) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<BillDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<BillDto>>> GetAll(
        [FromQuery] string? userId,
        [FromQuery] string? meterId,
        [FromQuery] string? status,
        CancellationToken cancellationToken)
    {
        var bills = await billReadService.GetBillsAsync(userId, meterId, status, cancellationToken);
        return Ok(bills);
    }

    [HttpGet("{id}")]
    [ProducesResponseType(typeof(BillDetailsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<BillDetailsDto>> GetById(string id, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(id))
            return BadRequest("Bill ID is required.");

        var bill = await billReadService.GetBillByIdAsync(id.Trim(), cancellationToken);
        if (bill is null)
            return NotFound(new ProblemDetails
            {
                Title = "Bill not found",
                Detail = $"No bill exists with ID '{id}'."
            });

        return Ok(bill);
    }
}