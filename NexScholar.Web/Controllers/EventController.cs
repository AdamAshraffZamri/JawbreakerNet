using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NexScholar.Web.Services;
using NexScholar.Web.ViewModels;

namespace NexScholar.Web.Controllers;

public class EventController : Controller
{
    private readonly EventService _eventService;

    public EventController(EventService eventService)
    {
        _eventService = eventService;
    }

    private int CurrentUserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    private int? TryGetCurrentUserId()
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return int.TryParse(raw, out var id) ? id : null;
    }

    // Public and participant workshop catalogue (published/active/closed/cancelled/completed only, never drafts)
    [AllowAnonymous]
    [HttpGet]
    public async Task<IActionResult> Index(string? keyword, int? trainerId, string? price, bool openOnly = false)
    {
        var model = await _eventService.GetCatalogueAsync(keyword, trainerId, price, openOnly);
        return View(model);
    }

    // Workshop details page; returns 404 for missing or Draft events
    [AllowAnonymous]
    [HttpGet]
    public async Task<IActionResult> Details(int id)
    {
        var model = await _eventService.GetDetailsAsync(
            id,
            TryGetCurrentUserId(),
            User.IsInRole("Participant"),
            User.Identity?.IsAuthenticated == true);

        if (model == null)
            return NotFound();

        return View(model);
    }

    // Role-scoped workshop list: Organiser (own), Trainer (assigned), Admin (all)
    [Authorize(Roles = "Organiser,Trainer,Administrator")]
    [HttpGet]
    public async Task<IActionResult> Manage(string? keyword, string? status, string? deliveryMode)
    {
        var roleName = User.FindFirstValue(ClaimTypes.Role) ?? string.Empty;
        var model = await _eventService.GetManageListAsync(CurrentUserId, roleName, keyword, status, deliveryMode);
        return View(model);
    }

    [Authorize(Roles = "Organiser")]
    [HttpGet]
    public async Task<IActionResult> Create()
    {
        var model = new EventFormViewModel
        {
            Trainers = await _eventService.GetActiveTrainersAsync()
        };
        return View(model);
    }

    [Authorize(Roles = "Organiser")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(EventFormViewModel model, string? submitAction)
    {
        bool publishNow = string.Equals(submitAction, "publish", StringComparison.OrdinalIgnoreCase);

        var errors = await _eventService.ValidateFormAsync(model, null, publishNow);
        foreach (var (key, message) in errors)
            ModelState.AddModelError(key, message);

        if (!ModelState.IsValid)
        {
            model.Trainers = await _eventService.GetActiveTrainersAsync();
            return View(model);
        }

        var created = await _eventService.CreateAsync(CurrentUserId, model, publishNow);
        TempData["SuccessMessage"] = publishNow
            ? $"Workshop \"{created.Title}\" published and added to the catalogue."
            : $"Workshop \"{created.Title}\" saved as draft.";

        return RedirectToAction(nameof(Manage));
    }

    [Authorize(Roles = "Organiser")]
    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var ev = await _eventService.GetEventWithBookingsAsync(id);
        if (ev == null) return NotFound();
        if (ev.OrganiserId != CurrentUserId) return Forbid();

        if (ev.Status is "Cancelled" or "Completed")
        {
            TempData["ErrorMessage"] = $"Cannot edit a {ev.Status.ToLowerInvariant()} workshop.";
            return RedirectToAction(nameof(OrganiserDashboard), new { id });
        }

        var deadlineLocal = DateTime.SpecifyKind(ev.RegistrationDeadline, DateTimeKind.Utc).ToLocalTime();

        var model = new EventFormViewModel
        {
            EventId = ev.EventId,
            Title = ev.Title,
            Description = ev.Description,
            TrainerId = ev.TrainerId,
            EventDate = ev.EventDate.Date,
            StartTime = ev.StartTime,
            EndTime = ev.EndTime,
            DeliveryMode = ev.DeliveryMode,
            Venue = ev.Venue,
            MeetingUrl = ev.MeetingUrl,
            Fee = ev.Fee,
            Capacity = ev.Capacity,
            RegistrationDeadline = new DateTime(
                deadlineLocal.Year, deadlineLocal.Month, deadlineLocal.Day,
                deadlineLocal.Hour, deadlineLocal.Minute, 0),
            CurrentStatus = ev.Status,
            OccupiedSeats = ev.ConfirmedCount + ev.HeldCount,
            HasBookings = ev.Bookings.Any(),
            Trainers = await _eventService.GetActiveTrainersAsync()
        };

        return View(model);
    }

    [Authorize(Roles = "Organiser")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, EventFormViewModel model, string? submitAction)
    {
        var ev = await _eventService.GetEventWithBookingsAsync(id);
        if (ev == null) return NotFound();
        if (ev.OrganiserId != CurrentUserId) return Forbid();

        if (ev.Status is "Cancelled" or "Completed")
        {
            TempData["ErrorMessage"] = $"Cannot edit a {ev.Status.ToLowerInvariant()} workshop.";
            return RedirectToAction(nameof(OrganiserDashboard), new { id });
        }

        bool publishNow = ev.Status == "Draft" &&
                          string.Equals(submitAction, "publish", StringComparison.OrdinalIgnoreCase);

        var errors = await _eventService.ValidateFormAsync(model, ev, publishNow);
        foreach (var (key, message) in errors)
            ModelState.AddModelError(key, message);

        if (!ModelState.IsValid)
        {
            model.EventId = ev.EventId;
            model.CurrentStatus = ev.Status;
            model.OccupiedSeats = ev.ConfirmedCount + ev.HeldCount;
            model.HasBookings = ev.Bookings.Any();
            model.Trainers = await _eventService.GetActiveTrainersAsync();
            return View(model);
        }

        await _eventService.UpdateAsync(ev, model, publishNow);
        TempData["SuccessMessage"] = publishNow
            ? $"Workshop \"{ev.Title}\" updated and published."
            : $"Workshop \"{ev.Title}\" updated.";

        return RedirectToAction(nameof(OrganiserDashboard), new { id = ev.EventId });
    }

    [Authorize(Roles = "Organiser")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Publish(int id)
    {
        var (result, message) = await _eventService.PublishAsync(id, CurrentUserId);
        if (result == "NotFound") return NotFound();
        if (result == "Forbidden") return Forbid();

        TempData[result == "Ok" ? "SuccessMessage" : "ErrorMessage"] = message;
        return RedirectToAction(nameof(OrganiserDashboard), new { id });
    }

    [Authorize(Roles = "Organiser")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CloseRegistration(int id)
    {
        var (result, message) = await _eventService.CloseRegistrationAsync(id, CurrentUserId);
        if (result == "NotFound") return NotFound();
        if (result == "Forbidden") return Forbid();

        TempData[result == "Ok" ? "SuccessMessage" : "ErrorMessage"] = message;
        return RedirectToAction(nameof(OrganiserDashboard), new { id });
    }

    [Authorize(Roles = "Organiser")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CancelWorkshop(int id, string reason)
    {
        var (result, message) = await _eventService.CancelWorkshopAsync(id, CurrentUserId, reason);
        if (result == "NotFound") return NotFound();
        if (result == "Forbidden") return Forbid();

        TempData[result == "Ok" ? "SuccessMessage" : "ErrorMessage"] = message;
        return RedirectToAction(nameof(OrganiserDashboard), new { id });
    }

    [Authorize(Roles = "Organiser")]
    [HttpGet]
    public async Task<IActionResult> OrganiserDashboard(int id)
    {
        var (result, model) = await _eventService.GetOrganiserDashboardAsync(id, CurrentUserId);
        if (result == "NotFound") return NotFound();
        if (result == "Forbidden") return Forbid();

        return View(model);
    }
}
