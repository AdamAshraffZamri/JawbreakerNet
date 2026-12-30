using System.Diagnostics;
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using NexScholar.Web.Models;
using NexScholar.Web.Services;

namespace NexScholar.Web.Controllers;

public class HomeController : Controller
{
    private readonly EventService _eventService;

    public HomeController(EventService eventService)
    {
        _eventService = eventService;
    }

    public async Task<IActionResult> Index()
    {
        if (User.IsInRole("Administrator"))
        {
            var adminModel = await _eventService.GetAdminCrossEventDashboardAsync();
            return View("AdminDashboard", adminModel);
        }

        if (User.IsInRole("Organiser"))
        {
            var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var name = User.Identity?.Name ?? "Organiser";
            var orgModel = await _eventService.GetOrganiserOverviewAsync(userId, name);
            return View("OrganiserOverview", orgModel);
        }

        if (User.IsInRole("Trainer"))
        {
            return RedirectToAction("Manage", "Event");
        }

        var publicModel = await _eventService.GetPublicHomeAsync();
        return View(publicModel);
    }

    public IActionResult Privacy()
    {
        return View();
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
