using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Policy = "AuthenticatedUser")]
public sealed class SettingsController(
    IOperationsReadService operationsReadService,
    IOperationsCommandService operationsCommandService,
    ICurrentUserContext currentUser,
    IZoneScopeResolver zoneScope) : ControllerBase
{
    [HttpGet("zone")]
    [Authorize(Policy = "ZoneOrEnterprise")]
    [ProducesResponseType(typeof(ZoneSettingsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ZoneSettingsDto>> GetZoneSettings(
        [FromQuery] string? zoneId,
        CancellationToken cancellationToken)
    {
        var scopedZone = currentUser.IsZoneAdmin
            ? await zoneScope.ResolveZoneAdminZoneIdAsync(cancellationToken)
            : zoneId;
        var settings = await operationsReadService.GetZoneSettingsAsync(scopedZone, cancellationToken);
        return settings is null ? NotFound() : Ok(settings);
    }

    [HttpPut("zone")]
    [Authorize(Policy = "ZoneOrEnterprise")]
    public async Task<IActionResult> SaveZoneSettings(
        [FromBody] UpdateZoneSettingsRequestDto request,
        CancellationToken ct)
    {
        var result = await operationsCommandService.UpdateZoneSettingsAsync(request, ct);
        if (!result.Succeeded) return BadRequest(new { error = result.Error });
        return Ok(result);
    }

    [HttpGet("enterprise")]
    [ProducesResponseType(typeof(EnterpriseSettingsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<EnterpriseSettingsDto>> GetEnterpriseSettings(CancellationToken cancellationToken)
    {
        var settings = await operationsReadService.GetEnterpriseSettingsAsync(cancellationToken);
        return settings is null ? NotFound() : Ok(settings);
    }

    [HttpPut("enterprise")]
    [Authorize(Policy = "EnterpriseOnly")]
    public async Task<IActionResult> SaveEnterpriseSettings(
        [FromBody] UpdateEnterpriseSettingsRequestDto request,
        CancellationToken ct)
    {
        var result = await operationsCommandService.UpdateEnterpriseSettingsAsync(request, ct);
        if (!result.Succeeded) return BadRequest(new { error = result.Error });
        return Ok(result);
    }

    [HttpGet("notifications")]
    [ProducesResponseType(typeof(UserNotificationPreferenceDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<UserNotificationPreferenceDto>> GetUserNotificationPreferences(
        [FromQuery] string? userId,
        CancellationToken cancellationToken)
    {
        var scopedUser = currentUser.IsEnterpriseAdmin && !string.IsNullOrWhiteSpace(userId)
            ? userId.Trim()
            : currentUser.DomainUserId;
        var prefs = await operationsReadService.GetUserNotificationPreferencesAsync(scopedUser, cancellationToken);
        return prefs is null ? NotFound() : Ok(prefs);
    }

    [HttpPut("notifications")]
    public async Task<IActionResult> SaveUserNotificationPreferences(
        [FromBody] UpdateUserNotificationPreferenceRequestDto request,
        CancellationToken ct)
    {
        var result = await operationsCommandService.UpdateUserNotificationPreferenceAsync(request, ct);
        if (!result.Succeeded) return BadRequest(new { error = result.Error });
        return Ok(result);
    }

    [HttpGet("profile")]
    public async Task<IActionResult> GetProfile(CancellationToken ct)
    {
        var profile = await operationsCommandService.GetMyProfileAsync(ct);
        return profile is null ? NotFound() : Ok(profile);
    }

    [HttpPut("profile")]
    public async Task<IActionResult> UpdateProfile([FromBody] UpdateProfileRequestDto request, CancellationToken ct)
    {
        var result = await operationsCommandService.UpdateMyProfileAsync(request.Name, request.Phone, ct);
        return result.Succeeded ? Ok(result) : BadRequest(new { error = result.Error });
    }
}
