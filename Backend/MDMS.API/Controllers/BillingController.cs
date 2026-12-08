using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Policy = "ZoneOrEnterprise")]
public sealed class BillingController(IBillingCommandService billingCommandService) : ControllerBase
{
    [HttpPost("generate")]
    [ProducesResponseType(typeof(GenerateBillResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Generate([FromBody] GenerateBillRequestDto request, CancellationToken ct)
    {
        var result = await billingCommandService.GenerateBillAsync(request, ct);
        if (result.IsForbidden) return Forbid();
        if (result.IsNotFound) return NotFound(new ProblemDetails { Title = "Meter not found", Detail = result.Error });
        if (result.IsConflict) return Conflict(new ProblemDetails { Title = "Duplicate bill", Detail = result.Error });
        if (!result.Succeeded) return BadRequest(new ProblemDetails { Title = "Bill generation failed", Detail = result.Error });
        return Ok(result);
    }
}
