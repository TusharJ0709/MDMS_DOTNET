using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class SettingsController(IOperationsReadService operationsReadService) : ControllerBase
{
    [HttpGet("zone")]
    [ProducesResponseType(typeof(ZoneSettingsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ZoneSettingsDto>> GetZoneSettings(
        [FromQuery] string? zoneId,
        CancellationToken cancellationToken)
    {
        var settings = await operationsReadService.GetZoneSettingsAsync(zoneId, cancellationToken);
        return settings is null ? NotFound() : Ok(settings);
    }

    [HttpGet("enterprise")]
    [ProducesResponseType(typeof(EnterpriseSettingsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<EnterpriseSettingsDto>> GetEnterpriseSettings(CancellationToken cancellationToken)
    {
        var settings = await operationsReadService.GetEnterpriseSettingsAsync(cancellationToken);
        return settings is null ? NotFound() : Ok(settings);
    }

    [HttpGet("notifications")]
    [ProducesResponseType(typeof(UserNotificationPreferenceDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<UserNotificationPreferenceDto>> GetUserNotificationPreferences(
        [FromQuery] string? userId,
        CancellationToken cancellationToken)
    {
        var prefs = await operationsReadService.GetUserNotificationPreferencesAsync(userId, cancellationToken);
        return prefs is null ? NotFound() : Ok(prefs);
    }
}