using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Policy = "ZoneOrEnterprise")]
public sealed class ImportsController(
    ICsvWorkflowService csvWorkflowService,
    ICurrentUserContext currentUser) : ControllerBase
{
    [HttpPost("customers")]
    [ProducesResponseType(typeof(CsvImportPreviewDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(CsvImportCommitResultDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> ImportCustomers(
        IFormFile file,
        [FromQuery] bool preview = true,
        [FromQuery] bool importValidOnly = false,
        [FromQuery] string? zoneId = null,
        CancellationToken ct = default)
    {
        // Zone Admins import customers into their assigned zone; Enterprise Admin has no Add Customer action.
        if (currentUser.IsEnterpriseAdmin)
            return Forbid();

        if (file is null || file.Length == 0)
            return BadRequest(new { error = "A non-empty CSV file is required." });

        await using var stream = file.OpenReadStream();
        if (preview)
        {
            var previewResult = await csvWorkflowService.PreviewCustomersCsvAsync(stream, zoneId, ct);
            return Ok(previewResult);
        }

        var commitResult = await csvWorkflowService.CommitCustomersCsvAsync(stream, zoneId, importValidOnly, ct);
        return commitResult.Succeeded ? Ok(commitResult) : BadRequest(commitResult);
    }

    [HttpPost("meters")]
    [ProducesResponseType(typeof(CsvImportPreviewDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(CsvImportCommitResultDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> ImportMeters(
        IFormFile file,
        [FromQuery] bool preview = true,
        [FromQuery] bool importValidOnly = false,
        [FromQuery] string? zoneId = null,
        CancellationToken ct = default)
    {
        if (file is null || file.Length == 0)
            return BadRequest(new { error = "A non-empty CSV file is required." });

        await using var stream = file.OpenReadStream();
        if (preview)
        {
            var previewResult = await csvWorkflowService.PreviewMetersCsvAsync(stream, zoneId, ct);
            return Ok(previewResult);
        }

        var commitResult = await csvWorkflowService.CommitMetersCsvAsync(stream, zoneId, importValidOnly, ct);
        return commitResult.Succeeded ? Ok(commitResult) : BadRequest(commitResult);
    }
}
