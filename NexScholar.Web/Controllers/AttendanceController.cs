using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NexScholar.Web.Data;
using NexScholar.Web.Models;
using QRCoder;

namespace NexScholar.Web.Controllers;

[Authorize]
public class AttendanceController : Controller
{
    private readonly AppDbContext _db;

    public AttendanceController(AppDbContext db)
    {
        _db = db;
    }

    private int CurrentUserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [Authorize(Roles = "Organiser,Administrator")]
    public async Task<IActionResult> Index(int? eventId)
    {
        var events = await _db.Events.OrderByDescending(e => e.EventDate).ToListAsync();
        var selectedEvent = eventId.HasValue
            ? events.FirstOrDefault(e => e.EventId == eventId.Value)
            : events.FirstOrDefault();

        var checkIns = selectedEvent == null
            ? new List<Attendance>()
            : await _db.Attendances
                .Include(a => a.Booking).ThenInclude(b => b!.Participant)
                .Include(a => a.Scanner)
                .Where(a => a.Booking!.EventId == selectedEvent.EventId)
                .OrderByDescending(a => a.CheckedInAt)
                .ToListAsync();

        ViewBag.Events = events;
        ViewBag.SelectedEvent = selectedEvent;
        return View(checkIns);
    }

    [HttpPost]
    [Authorize(Roles = "Organiser,Administrator")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CheckIn(int eventId, string qrToken)
    {
        if (string.IsNullOrWhiteSpace(qrToken))
        {
            TempData["ErrorMessage"] = "Please enter or scan a QR token.";
            return RedirectToAction(nameof(Index), new { eventId });
        }

        var token = qrToken.Trim();
        var booking = await _db.Bookings
            .Include(b => b.Participant)
            .Include(b => b.Attendance)
            .FirstOrDefaultAsync(b => b.EventId == eventId && b.QrToken == token);

        if (booking == null || booking.Status != "Confirmed")
        {
            TempData["ErrorMessage"] = "Invalid Ticket: No confirmed booking found for this workshop and QR code.";
            return RedirectToAction(nameof(Index), new { eventId });
        }

        //elak duplicate check-in kalau scan kali kedua
        if (booking.Attendance != null)
        {
            TempData["WarningMessage"] =
                $"Duplicate scan blocked: {booking.Participant?.FullName} already checked in at {booking.Attendance.CheckedInAt.ToLocalTime():dd MMM yyyy, hh:mm tt}.";
            return RedirectToAction(nameof(Index), new { eventId });
        }

        _db.Attendances.Add(new Attendance
        {
            BookingId = booking.BookingId,
            ScannedBy = CurrentUserId,
            CheckedInAt = DateTime.UtcNow
        });

        await _db.SaveChangesAsync();
        TempData["SuccessMessage"] = $"Check-in recorded for {booking.Participant?.FullName} ({booking.BookingRef}).";
        return RedirectToAction(nameof(Index), new { eventId });
    }

    [Authorize(Roles = "Participant,Administrator")]
    public async Task<IActionResult> Ticket(int? bookingId)
    {
        var query = _db.Bookings
            .Include(b => b.Event)
            .Include(b => b.Participant)
            .Include(b => b.Attendance)
            .Where(b => b.Status == "Confirmed");

        if (User.IsInRole("Participant"))
            query = query.Where(b => b.ParticipantId == CurrentUserId);

        var booking = bookingId.HasValue
            ? await query.FirstOrDefaultAsync(b => b.BookingId == bookingId.Value)
            : await query.OrderByDescending(b => b.CreatedAt).FirstOrDefaultAsync();

        if (booking == null)
        {
            TempData["ErrorMessage"] = "No confirmed booking found.";
            return View((Booking?)null);
        }

        //generate QR image as base64 untuk display terus kat view
        using var qrGen = new QRCodeGenerator();
        using var qrData = qrGen.CreateQrCode(booking.QrToken, QRCodeGenerator.ECCLevel.Q);
        var pngQr = new PngByteQRCode(qrData);
        var qrBytes = pngQr.GetGraphic(8);
        ViewBag.QrBase64 = Convert.ToBase64String(qrBytes);

        return View(booking);
    }
}
