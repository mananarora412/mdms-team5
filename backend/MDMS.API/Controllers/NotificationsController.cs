using MDMS.Application.Configuration;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[Route("api/[controller]")]
[ApiController]
[Authorize(Policy = MdmsPolicies.AuthenticatedUser)]
public class NotificationsController(
    INotificationReadService notificationService,
    INotificationOperationsService notificationOperationsService,
    INotificationDeliveryReadService notificationDeliveryReadService) : ControllerBase
{
    [Authorize(Policy = MdmsPolicies.EnterpriseAdminOnly)]
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<NotificationDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetNotifications(CancellationToken cancellationToken)
        => Ok(await notificationService.GetAllAsync(cancellationToken));

    [HttpGet("paged")]
    [ProducesResponseType(typeof(PagedResult<NotificationListItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetNotificationsPaged(
        [FromQuery] NotificationPagedQuery query,
        CancellationToken cancellationToken)
    {
        var result = await notificationService.GetPagedAsync(query, cancellationToken);
        return result.Value is null
            ? NotFound(new { message = result.NotFoundMessage })
            : Ok(result.Value);
    }

    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(NotificationDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetNotification(int id, CancellationToken cancellationToken)
    {
        var notification = await notificationService.GetByIdAsync(id, cancellationToken);
        return notification is null ? NotFound(new { message = "Notification not found" }) : Ok(notification);
    }

    [HttpGet("user/{userId:int}")]
    [ProducesResponseType(typeof(IReadOnlyList<NotificationDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetNotificationsByUser(int userId, CancellationToken cancellationToken)
        => Ok(await notificationService.GetByUserAsync(userId, cancellationToken));

    [HttpGet("latest")]
    [ProducesResponseType(typeof(IReadOnlyList<NotificationDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetLatestNotifications(
        [FromQuery] int limit = 10,
        CancellationToken cancellationToken = default)
        => Ok(await notificationOperationsService.GetLatestForCurrentUserAsync(limit, cancellationToken));

    [HttpGet("unread-count")]
    [ProducesResponseType(typeof(UnreadCountDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetUnreadCount(CancellationToken cancellationToken)
        => Ok(await notificationOperationsService.GetUnreadCountForCurrentUserAsync(cancellationToken));

    [HttpPatch("{id:int}/read")]
    [ProducesResponseType(typeof(NotificationActionResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> MarkAsRead(int id, CancellationToken cancellationToken)
        => this.ToActionResult(await notificationOperationsService.MarkAsReadAsync(id, cancellationToken));

    [HttpPatch("read-all")]
    [ProducesResponseType(typeof(MarkAllNotificationsReadResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> MarkAllAsRead(CancellationToken cancellationToken)
        => this.ToActionResult(await notificationOperationsService.MarkAllAsReadAsync(cancellationToken));

    [HttpGet("preferences")]
    [ProducesResponseType(typeof(UserNotificationPreferenceDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetCurrentUserPreferences(CancellationToken cancellationToken)
        => this.ToActionResult(await notificationOperationsService.GetCurrentUserPreferencesAsync(cancellationToken));

    [HttpPut("preferences")]
    [ProducesResponseType(typeof(UserNotificationPreferenceDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> UpdateCurrentUserPreferences(
        [FromBody] UpdateNotificationPreferenceRequest request,
        CancellationToken cancellationToken)
    {
        var current = await notificationOperationsService.GetCurrentUserPreferencesAsync(cancellationToken);
        if (!current.Succeeded || current.Value is null)
        {
            return this.ToActionResult(current);
        }

        return this.ToActionResult(await notificationOperationsService.UpdatePreferencesAsync(
            current.Value.UserId,
            request,
            cancellationToken));
    }

    [HttpGet("deliveries/paged")]
    [ProducesResponseType(typeof(PagedResult<NotificationDeliveryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetNotificationDeliveriesPaged(
        [FromQuery] NotificationDeliveryPagedQuery query,
        CancellationToken cancellationToken)
    {
        var result = await notificationDeliveryReadService.GetPagedAsync(query, cancellationToken);
        return result.Value is null
            ? NotFound(new { message = result.NotFoundMessage })
            : Ok(result.Value);
    }
}
