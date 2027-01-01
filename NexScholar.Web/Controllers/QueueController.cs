using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NexScholar.Web.Services;

namespace NexScholar.Web.Controllers;

// UC006 Manage Pre-Paid FIFO Queue. Only participants, and only their own bookings.
[Authorize(Roles = "Participant")]
public class QueueController : Controller
{
    private readonly QueueService _queue;
    private readonly RegistrationService _registration;
    private readonly EventService _events;

    public QueueController(QueueService queue, RegistrationService registration, EventService events)
    {
        _queue = queue;
        _registration = registration;
        _events = events;
    }

    private int CurrentUserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    // GET /Queue/JoinQueue?eventId=3 : explains the queue rules before paying
    public async Task<IActionResult> JoinQueue(int eventId)
    {
        // Reuses Mikael's workshop details (M2), so seats are counted the same way
        var details = await _events.GetDetailsAsync(eventId, CurrentUserId, isParticipant: true, isAuthenticated: true);
        if (details == null) return NotFound();
        return View(details);
    }

    // POST /Queue/JoinQueue : makes the queue booking, then goes to the checkout
    [HttpPost, ValidateAntiForgeryToken]
    [ActionName(nameof(JoinQueue))]
    public async Task<IActionResult> JoinQueuePost(int eventId)
    {
        var result = await _queue.JoinQueueAsync(eventId, CurrentUserId);
        if (result.Success && result.CheckoutUrl != null)
            return Redirect(result.CheckoutUrl);

        TempData["ErrorMessage"] = result.Message;
        if (result.BookingId != null)
            return RedirectToAction("Details", "Registration", new { id = result.BookingId });
        return RedirectToAction("Details", "Event", new { id = eventId });
    }

    // POST /Queue/LeaveQueue/5 : leaves the queue with a full refund if paid
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> LeaveQueue(int id)
    {
        var result = await _queue.LeaveQueueAsync(id, CurrentUserId);
        TempData[result.Success ? "SuccessMessage" : "ErrorMessage"] = result.Message;
        return RedirectToAction("Details", "Registration", new { id });
    }

    // GET /Queue/Position/5 : JSON for the page that refreshes every 5 seconds
    public async Task<IActionResult> Position(int id)
    {
        var booking = await _registration.GetBookingAsync(id, CurrentUserId);
        if (booking == null) return NotFound();

        var position = await _queue.GetQueuePositionAsync(id, CurrentUserId);
        return Json(new { status = booking.Status, position });
    }
}
