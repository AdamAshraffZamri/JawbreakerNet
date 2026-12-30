using Microsoft.AspNetCore.Mvc;
using NexScholar.Web.Infrastructure;
using NexScholar.Web.Services;

namespace NexScholar.Web.ViewComponents;

public class UnreadBadgeViewComponent(NotificationService notifications) : ViewComponent
{
    public IViewComponentResult Invoke()
    {
        var count = notifications.UnreadCount(UserClaimsPrincipal.UserId());
        return View(count);
    }
}
