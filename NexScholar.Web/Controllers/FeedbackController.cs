using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NexScholar.Web.Data;
using NexScholar.Web.Models;

namespace NexScholar.Web.Controllers;

[Authorize]
public class FeedbackController : Controller
{
    private readonly AppDbContext _db;

    public FeedbackController(AppDbContext db)
    {
        _db = db;
    }

    private int CurrentUserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [HttpGet]
    [Authorize(Roles = "Participant,Administrator")]
    public async Task<IActionResult> Submit(int? bookingId)
    {
        var query = _db.Bookings
            .Include(b => b.Event)
            .Include(b => b.Attendance)
            .Include(b => b.Feedback)
            .Where(b => b.Status == "Confirmed");

        if (User.IsInRole("Participant"))
            query = query.Where(b => b.ParticipantId == CurrentUserId);

        var booking = bookingId.HasValue
            ? await query.FirstOrDefaultAsync(b => b.BookingId == bookingId.Value)
            : await query.OrderByDescending(b => b.CreatedAt).FirstOrDefaultAsync();

        return View(booking);
    }

    [HttpPost]
    [Authorize(Roles = "Participant")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Submit(int bookingId, int rating, string? comments)
    {
        var booking = await _db.Bookings
            .Include(b => b.Attendance)
            .Include(b => b.Feedback)
            .FirstOrDefaultAsync(b => b.BookingId == bookingId && b.ParticipantId == CurrentUserId);

        if (booking == null) return NotFound();

        //kena check-in dulu baru boleh bagi feedback
        if (booking.Attendance == null)
        {
            TempData["ErrorMessage"] = "You must check in at the workshop before submitting feedback.";
            return RedirectToAction(nameof(Submit), new { bookingId });
        }

        //satu booking satu feedback je
        if (booking.Feedback != null)
        {
            TempData["ErrorMessage"] = "You have already submitted feedback for this workshop.";
            return RedirectToAction(nameof(Submit), new { bookingId });
        }

        if (rating < 1 || rating > 5)
        {
            TempData["ErrorMessage"] = "Rating must be between 1 and 5.";
            return RedirectToAction(nameof(Submit), new { bookingId });
        }

        _db.Feedbacks.Add(new Feedback
        {
            BookingId = bookingId,
            Rating = rating,
            Comments = comments?.Trim(),
            SubmittedAt = DateTime.UtcNow
        });

        await _db.SaveChangesAsync();
        TempData["SuccessMessage"] = "Thank you! Your feedback has been submitted and your certificate is now unlocked.";
        return RedirectToAction("Index", "Certificate", new { bookingId });
    }

    [HttpGet]
    [Authorize(Roles = "Trainer,Administrator")]
    public async Task<IActionResult> Summary(int? eventId)
    {
        var eventsQuery = _db.Events.AsQueryable();
        if (User.IsInRole("Trainer"))
            eventsQuery = eventsQuery.Where(e => e.TrainerId == CurrentUserId);

        var events = await eventsQuery.OrderByDescending(e => e.EventDate).ToListAsync();
        var selectedEvent = eventId.HasValue
            ? events.FirstOrDefault(e => e.EventId == eventId.Value)
            : events.FirstOrDefault();

        //anonymous summary, tak include nama/email peserta
        var feedbacks = selectedEvent == null
            ? new List<Feedback>()
            : await _db.Feedbacks
                .Where(f => f.Booking!.EventId == selectedEvent.EventId)
                .OrderByDescending(f => f.SubmittedAt)
                .ToListAsync();

        ViewBag.Events = events;
        ViewBag.SelectedEvent = selectedEvent;
        ViewBag.AverageRating = feedbacks.Count > 0 ? feedbacks.Average(f => f.Rating) : 0;
        ViewBag.TotalResponses = feedbacks.Count;

        return View(feedbacks);
    }
}
