using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class ZonesController(IZoneReadService zoneReadService) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<ZoneDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ZoneDto>>> GetAll(CancellationToken cancellationToken)
    {
        var zones = await zoneReadService.GetAllAsync(cancellationToken);
        return Ok(zones);
    }

    [HttpGet("{id}")]
    [ProducesResponseType(typeof(ZoneDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ZoneDto>> GetById(string id, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(id))
            return BadRequest("Zone ID is required.");

        var zone = await zoneReadService.GetByIdAsync(id.Trim(), cancellationToken);
        if (zone is null)
            return NotFound(new ProblemDetails
            {
                Title = "Zone not found",
                Detail = $"No zone exists with ID '{id}'."
            });

        return Ok(zone);
    }
}