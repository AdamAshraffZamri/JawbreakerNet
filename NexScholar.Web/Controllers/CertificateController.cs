using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NexScholar.Web.Data;
using NexScholar.Web.Models;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace NexScholar.Web.Controllers;

public class CertificateController : Controller
{
    private readonly AppDbContext _db;

    public CertificateController(AppDbContext db)
    {
        _db = db;
        QuestPDF.Settings.License = LicenseType.Community;
    }

    private int CurrentUserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [Authorize(Roles = "Participant,Administrator")]
    public async Task<IActionResult> Index(int? bookingId)
    {
        var query = _db.Bookings
            .Include(b => b.Event)
            .Include(b => b.Participant)
            .Include(b => b.Attendance)
            .Include(b => b.Feedback)
            .Include(b => b.Certificate)
            .Where(b => b.Status == "Confirmed");

        if (User.IsInRole("Participant"))
            query = query.Where(b => b.ParticipantId == CurrentUserId);

        var booking = bookingId.HasValue
            ? await query.FirstOrDefaultAsync(b => b.BookingId == bookingId.Value)
            : await query.OrderByDescending(b => b.CreatedAt).FirstOrDefaultAsync();

        return View(booking);
    }

    [HttpGet]
    [Authorize(Roles = "Participant,Administrator")]
    public async Task<IActionResult> Download(int bookingId)
    {
        var booking = await _db.Bookings
            .Include(b => b.Event)
            .Include(b => b.Participant)
            .Include(b => b.Attendance)
            .Include(b => b.Feedback)
            .Include(b => b.Certificate)
            .FirstOrDefaultAsync(b => b.BookingId == bookingId);

        if (booking == null) return NotFound();
        if (User.IsInRole("Participant") && booking.ParticipantId != CurrentUserId) return Forbid();

        //wajib ada attendance & feedback sebelum boleh download cert
        if (booking.Attendance == null || booking.Feedback == null)
        {
            TempData["ErrorMessage"] = "Complete both attendance check-in and post-workshop feedback to unlock your certificate.";
            return RedirectToAction(nameof(Index), new { bookingId });
        }

        //generate unique code sekali je bila first time download
        if (booking.Certificate == null)
        {
            var code = $"NXS-{DateTime.UtcNow:yyyy}-{Guid.NewGuid().ToString("N")[..6].ToUpper()}";
            booking.Certificate = new Certificate
            {
                BookingId = booking.BookingId,
                CertificateCode = code,
                IssuedAt = DateTime.UtcNow
            };
            _db.Certificates.Add(booking.Certificate);
            await _db.SaveChangesAsync();
        }

        var cert = booking.Certificate;
        var participantName = booking.Participant?.FullName ?? "Participant";
        var eventTitle = booking.Event?.Title ?? "Workshop";
        var issuedDate = cert.IssuedAt.ToLocalTime().ToString("dd MMMM yyyy");

        var pdfBytes = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4.Landscape());
                page.Margin(40);
                page.DefaultTextStyle(x => x.FontSize(14));

                page.Content().Border(3).BorderColor(Colors.Blue.Darken2).Padding(40).Column(col =>
                {
                    col.Spacing(16);
                    col.Item().AlignCenter().Text("NEXSCHOLAR").FontSize(22).Bold().FontColor(Colors.Blue.Darken2);
                    col.Item().AlignCenter().Text("CERTIFICATE OF COMPLETION").FontSize(28).Bold();
                    col.Item().PaddingTop(10).AlignCenter().Text("This certifies that");
                    col.Item().AlignCenter().Text(participantName).FontSize(26).Bold().FontColor(Colors.Black);
                    col.Item().AlignCenter().Text("has successfully completed the workshop");
                    col.Item().AlignCenter().Text($"\"{eventTitle}\"").FontSize(20).SemiBold();
                    col.Item().PaddingTop(25).Row(row =>
                    {
                        row.RelativeItem().AlignLeft().Text($"Issued on: {issuedDate}").FontSize(12);
                        row.RelativeItem().AlignRight().Text($"Verification Code: {cert.CertificateCode}").FontSize(12).Bold();
                    });
                });
            });
        }).GeneratePdf();

        return File(pdfBytes, "application/pdf", $"NexScholar-{cert.CertificateCode}.pdf");
    }

    //public page, tak perlu login untuk verify cert
    [AllowAnonymous]
    [HttpGet]
    public async Task<IActionResult> Verify(string? code)
    {
        ViewBag.SearchedCode = code;
        if (string.IsNullOrWhiteSpace(code))
            return View((Certificate?)null);

        var cert = await _db.Certificates
            .Include(c => c.Booking).ThenInclude(b => b!.Participant)
            .Include(c => c.Booking).ThenInclude(b => b!.Event)
            .FirstOrDefaultAsync(c => c.CertificateCode == code.Trim().ToUpper());

        return View(cert);
    }
}
