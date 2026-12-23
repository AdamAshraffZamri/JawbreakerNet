using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NexScholar.Web.Data;
using NexScholar.Web.Infrastructure;
using NexScholar.Web.Models;
using NexScholar.Web.Services;

namespace NexScholar.Web.Areas.Trainer.Controllers;

[Area("Trainer"), Authorize(Roles = RoleNames.Trainer)]
public class DashboardController(EventService events) : AppController
{
    public IActionResult Index() => View(events.ForTrainer(CurrentUserId));
}

/// <summary>M6 / UC009, UC011: materials and anonymous feedback for assigned workshops only.</summary>
[Area("Trainer"), Authorize(Roles = RoleNames.Trainer)]
public class WorkshopsController(EngagementService engagement, MockDataStore store) : AppController
{
    public IActionResult Details(int id)
    {
        var ev = Assigned(id);
        if (ev == null) return Forbid();
        ViewBag.Materials = engagement.Materials(id);
        ViewBag.Summary = engagement.Summary(id);
        return View(new MaterialInput { EventId = id });
    }

    [HttpPost, ValidateAntiForgeryToken, RequestSizeLimit(20 * 1024 * 1024)]
    public IActionResult Upload(MaterialInput input)
    {
        var ev = Assigned(input.EventId);
        if (ev == null) return Forbid();
        if (!ModelState.IsValid)
        {
            ViewBag.Materials = engagement.Materials(ev.EventId);
            ViewBag.Summary = engagement.Summary(ev.EventId);
            return View("Details", input);
        }
        var error = engagement.AddMaterial(CurrentUserId, input);
        if (error != null) Error(error + " Please choose another file.");
        else Success("Material added. Confirmed participants were notified.");
        return RedirectToAction(nameof(Details), new { id = input.EventId });
    }

    private Event? Assigned(int id)
    {
        lock (store.Gate)
        {
            var ev = store.Event(id);
            return ev != null && ev.TrainerId == CurrentUserId && ev.Status != EventStatus.Draft ? ev : null;
        }
    }
}
