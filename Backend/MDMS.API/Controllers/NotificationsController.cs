using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Policy = "AuthenticatedUser")]
public sealed class NotificationsController(
    IOperationsReadService operationsReadService,
    IOperationsCommandService operationsCommandService,
    ICurrentUserContext currentUser) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<NotificationDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<NotificationDto>>> GetAll(
        [FromQuery] string? userId,
        [FromQuery] bool unreadOnly = false,
        CancellationToken cancellationToken = default)
    {
        var scopedUser = currentUser.IsEnterpriseAdmin && !string.IsNullOrWhiteSpace(userId)
            ? userId.Trim()
            : currentUser.DomainUserId;
        var notifications = await operationsReadService.GetNotificationsAsync(scopedUser, unreadOnly, cancellationToken);
        return Ok(notifications);
    }

    [HttpGet("paged")]
    [ProducesResponseType(typeof(PagedResultDto<NotificationDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResultDto<NotificationDto>>> GetPaged(
        [FromQuery] string? userId,
        [FromQuery] bool unreadOnly = false,
        [FromQuery] string? q = null,
        [FromQuery] string? sortBy = null,
        [FromQuery] string? sortDir = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        var scopedUser = currentUser.IsEnterpriseAdmin && !string.IsNullOrWhiteSpace(userId)
            ? userId.Trim()
            : currentUser.DomainUserId;
        var result = await operationsReadService.GetNotificationsPagedAsync(
            scopedUser, unreadOnly, q, sortBy, sortDir, page, pageSize, cancellationToken);
        return Ok(result);
    }

    [HttpPatch("{id}/read")]
    public async Task<IActionResult> MarkRead(string id, CancellationToken ct)
    {
        var result = await operationsCommandService.MarkNotificationReadAsync(id, ct);
        return result.Succeeded ? Ok(result) : BadRequest(new { error = result.Error });
    }

    [HttpPost("read-all")]
    public async Task<IActionResult> MarkAllRead(CancellationToken ct)
    {
        var result = await operationsCommandService.MarkAllNotificationsReadAsync(ct);
        return result.Succeeded ? Ok(result) : BadRequest(new { error = result.Error });
    }
}
