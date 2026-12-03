using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class MetersController(IMeterReadService meterReadService) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<MeterDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<MeterDto>>> GetAll(
        [FromQuery] string? zoneId,
        [FromQuery] string? ownerId,
        [FromQuery] string? status,
        [FromQuery] string? q,
        CancellationToken cancellationToken)
    {
        var meters = await meterReadService.GetMetersAsync(zoneId, ownerId, status, q, cancellationToken);
        return Ok(meters);
    }

    [HttpGet("{id}")]
    [ProducesResponseType(typeof(MeterDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MeterDto>> GetById(string id, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(id))
            return BadRequest("Meter ID is required.");

        var meter = await meterReadService.GetMeterByIdAsync(id.Trim(), cancellationToken);
        if (meter is null)
            return NotFound(new ProblemDetails
            {
                Title = "Meter not found",
                Detail = $"No meter exists with ID '{id}'."
            });

        return Ok(meter);
    }

    [HttpGet("{id}/readings")]
    [ProducesResponseType(typeof(MeterReadingsResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MeterReadingsResponseDto>> GetReadings(
        string id,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(id))
            return BadRequest("Meter ID is required.");

        var readings = await meterReadService.GetMeterReadingsAsync(id.Trim(), from, to, cancellationToken);
        if (readings is null)
            return NotFound(new ProblemDetails
            {
                Title = "Meter not found",
                Detail = $"No meter exists with ID '{id}'."
            });

        return Ok(readings);
    }
}