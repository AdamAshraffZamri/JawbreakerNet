using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using NexScholar.Web.Data;
using NexScholar.Web.Infrastructure;
using NexScholar.Web.Models;
using NexScholar.Web.Services;

namespace NexScholar.Web.Controllers;

/// <summary>M2 / UC004: browse and view workshops.</summary>
public class WorkshopsController(EventService events, AccountService accounts, MockDataStore store) : AppController
{
    public IActionResult Index(string? q, int? trainer, string? price, bool open = false)
    {
        ViewBag.Q = q; ViewBag.Trainer = trainer; ViewBag.Price = price; ViewBag.Open = open;
        ViewBag.Trainers = accounts.ActiveTrainers();
        return View(events.ForParticipants(q, trainer, price, open));
    }

    public IActionResult Details(int id)
    {
        Event? ev;
        Booking? mine = null;
        lock (store.Gate)
        {
            ev = store.Event(id);
            if (ev == null || ev.Status == EventStatus.Draft) return NotFound();
            if (User.IsInRole(RoleNames.Participant)) mine = store.ActiveBooking(id, CurrentUserId);
            ViewBag.Available = store.AvailableSeats(ev);
            ViewBag.Confirmed = store.ConfirmedCount(id);
            ViewBag.Held = store.HeldCount(id);
            ViewBag.QueueLength = store.Queue(id).Count;
            ViewBag.Trainer = store.NameOf(ev.TrainerId);
            ViewBag.Organiser = store.NameOf(ev.OrganiserId);
        }
        ViewBag.MyBooking = mine;
        ViewBag.IsOpen = EventService.IsOpen(ev);
        return View(ev);
    }
}

/// <summary>M3 + M6 participant side: bookings, hold, queue, ticket, materials, feedback, certificate.</summary>
[Authorize(Roles = RoleNames.Participant)]
public class BookingsController(
    BookingService bookings, EngagementService engagement, MockDataStore store, IOptions<NexScholarOptions> options) : AppController
{
    public IActionResult Index() => View(bookings.ForParticipant(CurrentUserId));

    public IActionResult Details(int id)
    {
        var booking = Own(id);
        if (booking == null) return Forbid();
        ViewBag.RefreshSeconds = booking.Status == BookingStatus.Held ? options.Value.HoldPageRefreshSeconds
            : booking.IsInQueue ? options.Value.QueueRefreshSeconds : (int?)null;
        return View(booking);
    }

    /// <summary>Back from the gateway: find the booking by reference.</summary>
    public IActionResult Return(string bookingRef)
    {
        Booking? b;
        lock (store.Gate) b = store.Bookings.FirstOrDefault(x => x.BookingRef == bookingRef && x.ParticipantId == CurrentUserId);
        return b == null ? RedirectToAction(nameof(Index)) : RedirectToAction(nameof(Details), new { id = b.BookingId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Register(int eventId)
    {
        var result = bookings.Register(eventId, CurrentUserId);
        if (result.Error != null)
        {
            Error(result.Error);
            return result.Booking != null
                ? RedirectToAction(nameof(Details), new { id = result.Booking.BookingId })
                : RedirectToAction("Details", "Workshops", new { id = eventId });
        }
        if (result.Booking!.Status == BookingStatus.Confirmed) Success("You are registered. Your QR ticket is ready.");
        else Info($"Your seat is held for {options.Value.HoldMinutes} minutes. Click Pay Now to confirm it.");
        return RedirectToAction(nameof(Details), new { id = result.Booking.BookingId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult PayNow(int id)
    {
        var result = bookings.PayNow(id, CurrentUserId);
        if (result.Error != null)
        {
            Error(result.Error);
            return RedirectToAction(nameof(Details), new { id });
        }
        return RedirectToAction("Checkout", "Gateway", new { id = result.CheckoutSessionId });
    }

    [HttpGet]
    public IActionResult JoinQueue(int eventId)
    {
        Event? ev;
        lock (store.Gate)
        {
            ev = store.Event(eventId);
            if (ev == null || ev.Status == EventStatus.Draft) return NotFound();
            ViewBag.QueueLength = store.Queue(eventId).Count;
        }
        return View(ev);
    }

    [HttpPost, ValidateAntiForgeryToken, ActionName("JoinQueue")]
    public IActionResult JoinQueuePost(int eventId)
    {
        var result = bookings.JoinQueue(eventId, CurrentUserId);
        if (result.Error != null)
        {
            Error(result.Error);
            return result.Booking != null
                ? RedirectToAction(nameof(Details), new { id = result.Booking.BookingId })
                : RedirectToAction("Details", "Workshops", new { id = eventId });
        }
        return RedirectToAction("Checkout", "Gateway", new { id = result.CheckoutSessionId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult LeaveQueue(int id)
    {
        Info(bookings.LeaveQueue(id, CurrentUserId));
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>M6-F3: QR ticket. The QR holds the organiser's check-in link.</summary>
    public IActionResult Ticket(int id)
    {
        var booking = Own(id);
        if (booking == null) return Forbid();
        if (booking.Status != BookingStatus.Confirmed || booking.QrToken == null)
        {
            Error("A QR ticket is only available for a confirmed booking.");
            return RedirectToAction(nameof(Details), new { id });
        }
        var link = Url.Action("Scan", "CheckIn", new { area = "Organiser", code = booking.QrToken }, Request.Scheme)!;
        ViewBag.CheckInLink = link;
        ViewBag.Qr = EngagementService.QrDataUri(link);
        return View(booking);
    }

    /// <summary>M6-F2: confirmed participants only. Prototype returns a placeholder file.</summary>
    public IActionResult Material(int id, int materialId)
    {
        var booking = Own(id);
        if (booking == null) return Forbid();
        Material? m;
        lock (store.Gate) m = store.Materials.FirstOrDefault(x => x.MaterialId == materialId && x.EventId == booking.EventId);
        if (m == null) return NotFound();
        if (!engagement.CanAccessMaterials(booking.EventId, CurrentUserId)) return Forbid();
        var text = $"NexScholar prototype placeholder\n\nMaterial: {m.Title}\nFile: {m.FilePath}\n\nIn the full system this downloads the file the trainer uploaded.";
        return File(Encoding.UTF8.GetBytes(text), "text/plain", Path.GetFileNameWithoutExtension(m.FilePath) + "-placeholder.txt");
    }

    [HttpGet]
    public IActionResult Feedback(int id)
    {
        var booking = Own(id);
        if (booking == null) return Forbid();
        lock (store.Gate)
        {
            if (store.FeedbackFor(id) != null) { Info("You have already submitted feedback for this workshop."); return RedirectToAction(nameof(Details), new { id }); }
            if (store.AttendanceFor(id) == null) { Error("Attendance check-in is required before you can give feedback."); return RedirectToAction(nameof(Details), new { id }); }
            ViewBag.Event = store.Event(booking.EventId);
        }
        return View(new FeedbackInput { BookingId = id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Feedback(FeedbackInput input)
    {
        var booking = Own(input.BookingId);
        if (booking == null) return Forbid();
        if (!ModelState.IsValid)
        {
            lock (store.Gate) ViewBag.Event = store.Event(booking.EventId);
            return View(input);
        }
        var error = engagement.SubmitFeedback(CurrentUserId, input);
        if (error != null) Error(error);
        else Success("Thank you for your feedback. Your certificate is now unlocked.");
        return RedirectToAction(nameof(Details), new { id = input.BookingId });
    }

    /// <summary>M6-F7, F8: certificate after check-in and feedback; print to PDF from the browser.</summary>
    public IActionResult Certificate(int id)
    {
        var booking = Own(id);
        if (booking == null) return Forbid();
        var missing = engagement.MissingForCertificate(booking);
        if (missing.Count > 0)
        {
            Error("Your certificate is locked. Still needed: " + string.Join(", ", missing) + ".");
            return RedirectToAction(nameof(Details), new { id });
        }
        var cert = engagement.IssueCertificate(booking)!;
        lock (store.Gate)
        {
            ViewBag.Event = store.Event(booking.EventId);
            ViewBag.Holder = store.NameOf(booking.ParticipantId);
            ViewBag.Trainer = store.NameOf(((Event)ViewBag.Event).TrainerId);
        }
        ViewBag.VerifyUrl = Url.Action("Verify", "Certificates", new { code = cert.CertificateCode }, Request.Scheme);
        return View(cert);
    }

    /// <summary>Record isolation: a participant only opens their own bookings.</summary>
    private Booking? Own(int id)
    {
        lock (store.Gate)
        {
            var b = store.Booking(id);
            return b != null && b.ParticipantId == CurrentUserId ? b : null;
        }
    }
}

/// <summary>M6-F9: public certificate verification, no login.</summary>
public class CertificatesController(EngagementService engagement) : AppController
{
    public IActionResult Verify(string? code)
    {
        ViewBag.Code = code;
        if (!string.IsNullOrWhiteSpace(code)) ViewBag.Result = engagement.Verify(code);
        return View();
    }
}
