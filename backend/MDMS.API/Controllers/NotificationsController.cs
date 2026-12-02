using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[Route("api/[controller]")]
[ApiController]
public class NotificationsController(INotificationReadService notificationService) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetNotifications(CancellationToken cancellationToken)
        => Ok(await notificationService.GetAllAsync(cancellationToken));

    [HttpGet("{id}")]
    public async Task<IActionResult> GetNotification(int id, CancellationToken cancellationToken)
    {
        var notification = await notificationService.GetByIdAsync(id, cancellationToken);
        return notification is null ? NotFound(new { message = "Notification not found" }) : Ok(notification);
    }

    [HttpGet("user/{userId}")]
    public async Task<IActionResult> GetNotificationsByUser(int userId, CancellationToken cancellationToken)
        => Ok(await notificationService.GetByUserAsync(userId, cancellationToken));
}
