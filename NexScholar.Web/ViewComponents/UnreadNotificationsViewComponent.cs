using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using NexScholar.Web.Services;

namespace NexScholar.Web.ViewComponents;

public class UnreadNotificationsViewComponent : ViewComponent
{
    private readonly NotificationService _notificationService;

    // constructor untuk unread notif
    public UnreadNotificationsViewComponent(NotificationService notificationService)
    {
        _notificationService = notificationService;
    }

    // method untuk invoke view component dan dapatkan unread notif count
    public async Task<IViewComponentResult> InvokeAsync()
    {
        var idValue = UserClaimsPrincipal.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!int.TryParse(idValue, out var userId))
            return Content(string.Empty);

        var count = await _notificationService.GetUnreadCountAsync(userId);
        return View(count);
    }
}