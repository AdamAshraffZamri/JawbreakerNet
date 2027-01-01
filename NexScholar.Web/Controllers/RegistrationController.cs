using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NexScholar.Web.Services;

namespace NexScholar.Web.Controllers;

// UC005 Register and Hold Seat. Only participants, and only their own bookings (SRS 2.6.3).
[Authorize(Roles = "Participant")]
public class RegistrationController : Controller
{
    private readonly RegistrationService _registration;
    private readonly QueueService _queue;
    private readonly IConfiguration _config;

    public RegistrationController(RegistrationService registration, QueueService queue, IConfiguration config)
    {
        _registration = registration;
        _queue = queue;
        _config = config;
    }

    private int CurrentUserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    // GET /Registration : My Bookings
    public async Task<IActionResult> Index()
    {
        return View(await _registration.GetMyBookingsAsync(CurrentUserId));
    }

    // POST /Registration/Register : from the Register or Book Seat button on the workshop page
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(int eventId)
    {
        var result = await _registration.RegisterAsync(eventId, CurrentUserId);
        TempData[result.Success ? "SuccessMessage" : "ErrorMessage"] = result.Message;

        if (result.BookingId != null)
            return RedirectToAction(nameof(Details), new { id = result.BookingId });

        return RedirectToAction("Details", "Event", new { id = eventId });
    }

    // GET /Registration/Details/5 : status, hold countdown, queue number
    public async Task<IActionResult> Details(int id)
    {
        var booking = await _registration.GetBookingAsync(id, CurrentUserId);
        if (booking == null) return NotFound(); // someone else's booking looks the same as a missing one

        ViewBag.QueuePosition = await _queue.GetQueuePositionAsync(id, CurrentUserId);
        ViewBag.RefreshSeconds = _config.GetValue("M3:QueueRefreshSeconds", 5);
        return View(booking);
    }

    // POST /Registration/PayNow/5 : sends the participant to the gateway checkout
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> PayNow(int id)
    {
        var result = await _registration.PayNowAsync(id, CurrentUserId);
        if (result.Success && result.CheckoutUrl != null)
            return Redirect(result.CheckoutUrl);

        TempData["ErrorMessage"] = result.Message;
        return RedirectToAction(nameof(Details), new { id });
    }
}
