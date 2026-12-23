using Microsoft.AspNetCore.Mvc;
using NexScholar.Web.Data;
using NexScholar.Web.Infrastructure;
using NexScholar.Web.Models;

namespace NexScholar.Web.Controllers;

public class HomeController(MockDataStore store) : AppController
{
    /// <summary>Sends each role to its own dashboard; visitors see the landing page.</summary>
    public IActionResult Index()
    {
        if (User.IsInRole(RoleNames.Administrator)) return RedirectToAction("Index", "Dashboard", new { area = "Admin" });
        if (User.IsInRole(RoleNames.Organiser)) return RedirectToAction("Index", "Dashboard", new { area = "Organiser" });
        if (User.IsInRole(RoleNames.Trainer)) return RedirectToAction("Index", "Dashboard", new { area = "Trainer" });
        if (User.IsInRole(RoleNames.Participant)) return RedirectToAction("Index", "Bookings");

        lock (store.Gate)
        {
            ViewBag.Upcoming = store.Events.Where(e => e.Status == EventStatus.Published)
                .OrderBy(e => e.StartsAt).Take(3).ToList();
        }
        return View();
    }

    public IActionResult Status(int id)
    {
        ViewBag.Code = id;
        return View();
    }

    public IActionResult Error() => View();
}
