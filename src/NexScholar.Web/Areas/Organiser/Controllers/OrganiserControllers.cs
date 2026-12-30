using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NexScholar.Web.Data;
using NexScholar.Web.Infrastructure;
using NexScholar.Web.Models;
using NexScholar.Web.Services;

namespace NexScholar.Web.Areas.Organiser.Controllers;

[Area("Organiser"), Authorize(Roles = RoleNames.Organiser)]
public class DashboardController(EventService events) : AppController
{
    public IActionResult Index() => View(events.ForOrganiser(CurrentUserId));
}

/// <summary>M2 / UC003: an organiser manages only the workshops they own.</summary>
[Area("Organiser"), Authorize(Roles = RoleNames.Organiser)]
public class EventsController(EventService events, AccountService accounts, MockDataStore store) : AppController
{
    public IActionResult Index() => View(events.ForOrganiser(CurrentUserId));

    [HttpGet]
    public IActionResult Create()
    {
        ViewBag.Trainers = accounts.ActiveTrainers();
        var date = Clock.Today.AddDays(14);
        return View("Edit", new EventInput { EventDate = date, RegistrationDeadline = date.AddDays(-2).ToDateTime(new TimeOnly(23, 59)) });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Create(EventInput input)
    {
        foreach (var (key, msg) in events.Validate(input, null)) ModelState.AddModelError(key, msg);
        if (!ModelState.IsValid)
        {
            ViewBag.Trainers = accounts.ActiveTrainers();
            return View("Edit", input);
        }
        var ev = events.Create(CurrentUserId, input);
        Success(input.Publish ? "Workshop published. Participants can now see it, and the trainer was notified." : "Workshop saved as a draft. It is hidden until you publish it.");
        return RedirectToAction(nameof(Details), new { id = ev.EventId });
    }

    [HttpGet]
    public IActionResult Edit(int id)
    {
        var ev = Owned(id);
        if (ev == null) return Forbid();
        ViewBag.Trainers = accounts.ActiveTrainers();
        ViewBag.Event = ev;
        return View(new EventInput
        {
            EventId = ev.EventId, Title = ev.Title, Description = ev.Description, TrainerId = ev.TrainerId,
            EventDate = ev.EventDate, StartTime = ev.StartTime, EndTime = ev.EndTime, DeliveryMode = ev.DeliveryMode,
            Venue = ev.Venue, MeetingUrl = ev.MeetingUrl, Fee = ev.Fee, Capacity = ev.Capacity,
            RegistrationDeadline = ev.RegistrationDeadline,
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Edit(int id, EventInput input)
    {
        var ev = Owned(id);
        if (ev == null) return Forbid();
        if (ev.Status is EventStatus.Cancelled or EventStatus.Completed)
        {
            Error("A cancelled or completed workshop cannot be edited.");
            return RedirectToAction(nameof(Details), new { id });
        }
        input.EventId = id;
        foreach (var (key, msg) in events.Validate(input, ev)) ModelState.AddModelError(key, msg);
        if (!ModelState.IsValid)
        {
            ViewBag.Trainers = accounts.ActiveTrainers();
            ViewBag.Event = ev;
            return View(input);
        }
        events.Update(ev, input);
        Success("Workshop saved.");
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>M2-F6: event dashboard with bookings, holds, queue and payment status.</summary>
    public IActionResult Details(int id)
    {
        var ev = Owned(id);
        return ev == null ? Forbid() : View(ev);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Publish(int id)
    {
        var ev = Owned(id);
        if (ev == null) return Forbid();
        if (ev.TrainerId == null) { Error("Assign a trainer before publishing."); return RedirectToAction(nameof(Edit), new { id }); }
        events.Publish(ev);
        Success("Workshop published.");
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Close(int id)
    {
        var ev = Owned(id);
        if (ev == null) return Forbid();
        var n = events.CloseRegistration(ev, automatic: false);
        Success(ev.IsFree ? "Registration closed." : $"Registration closed. {n} people still in the queue were refunded in full.");
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Cancel(int id, string? reason)
    {
        var ev = Owned(id);
        if (ev == null) return Forbid();
        if (string.IsNullOrWhiteSpace(reason)) { Error("Enter a reason for cancelling."); return RedirectToAction(nameof(Details), new { id }); }
        events.Cancel(ev, reason.Trim());
        Success("Workshop cancelled. Everyone affected was notified and paid bookings were refunded in full.");
        return RedirectToAction(nameof(Details), new { id });
    }

    private Event? Owned(int id)
    {
        lock (store.Gate)
        {
            var ev = store.Event(id);
            return ev != null && ev.OrganiserId == CurrentUserId ? ev : null;
        }
    }
}

/// <summary>M6 / UC010: QR check-in. The participant's QR opens /checkin/scan/{code}.</summary>
[Area("Organiser"), Authorize(Roles = RoleNames.Organiser)]
public class CheckInController(EventService events, EngagementService engagement) : AppController
{
    public IActionResult Index(int? id)
    {
        var mine = events.ForOrganiser(CurrentUserId).Where(e => e.Status is EventStatus.Published or EventStatus.Closed or EventStatus.Completed).ToList();
        ViewBag.Events = mine;
        var ev = id == null
            ? mine.OrderBy(e => Math.Abs((e.EventDate.ToDateTime(TimeOnly.MinValue) - Clock.Today.ToDateTime(TimeOnly.MinValue)).TotalDays)).FirstOrDefault()
            : mine.FirstOrDefault(e => e.EventId == id);
        if (id != null && ev == null) return Forbid();
        return View(ev);
    }

    /// <summary>Opened by the organiser's phone camera when scanning a participant's QR ticket.</summary>
    [HttpGet("/checkin/scan/{code}")]
    public IActionResult Scan(string code)
    {
        var result = engagement.CheckIn(code, CurrentUserId, null);
        if (result.Outcome == CheckInOutcome.NotYourEvent) Response.StatusCode = 403;
        return View("Result", result);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Manual(int eventId, string code)
    {
        var result = engagement.CheckIn(code, CurrentUserId, eventId);
        TempData[result.Outcome == CheckInOutcome.CheckedIn ? "Success" : result.Outcome == CheckInOutcome.AlreadyCheckedIn ? "Info" : "Error"] =
            (result.ParticipantName != null ? result.ParticipantName + ": " : "") + result.Message;
        return RedirectToAction(nameof(Index), new { id = eventId });
    }
}

/// <summary>M5-F9: payments for the organiser's own workshops only.</summary>
[Area("Organiser"), Authorize(Roles = RoleNames.Organiser)]
public class ReportsController(ReportService reports) : AppController
{
    public IActionResult Index() => View("~/Views/Shared/_FinanceReport.cshtml", reports.Finance(CurrentUserId));
}
