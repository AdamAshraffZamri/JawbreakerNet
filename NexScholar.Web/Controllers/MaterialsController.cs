using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NexScholar.Web.Data;
using NexScholar.Web.Models;

namespace NexScholar.Web.Controllers;

[Authorize]
public class MaterialsController : Controller
{
    private readonly AppDbContext _db;
    private readonly IWebHostEnvironment _env;
    private static readonly string[] AllowedExtensions = { ".pdf", ".pptx", ".ppt", ".docx", ".doc", ".zip" };

    public MaterialsController(AppDbContext db, IWebHostEnvironment env)
    {
        _db = db;
        _env = env;
    }

    private int CurrentUserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    public async Task<IActionResult> Index(int? eventId)
    {
        var events = await _db.Events
            .Include(e => e.Trainer)
            .OrderByDescending(e => e.EventDate)
            .ToListAsync();

        var selectedEvent = eventId.HasValue
            ? events.FirstOrDefault(e => e.EventId == eventId.Value)
            : events.FirstOrDefault();

        var materials = selectedEvent == null
            ? new List<Material>()
            : await _db.Materials
                .Where(m => m.EventId == selectedEvent.EventId)
                .Include(m => m.Uploader)
                .OrderByDescending(m => m.UploadedAt)
                .ToListAsync();

        ViewBag.Events = events;
        ViewBag.SelectedEvent = selectedEvent;
        ViewBag.CanUpload = selectedEvent != null &&
                            (User.IsInRole("Administrator") ||
                             (User.IsInRole("Trainer") && selectedEvent.TrainerId == CurrentUserId));

        return View(materials);
    }

    [HttpPost]
    [Authorize(Roles = "Trainer,Administrator")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Upload(int eventId, string title, IFormFile? file)
    {
        var ev = await _db.Events.FindAsync(eventId);
        if (ev == null)
        {
            TempData["ErrorMessage"] = "Workshop not found.";
            return RedirectToAction(nameof(Index));
        }

        //trainer lain tak boleh upload ke workshop ni
        if (User.IsInRole("Trainer") && ev.TrainerId != CurrentUserId)
            return Forbid();

        if (string.IsNullOrWhiteSpace(title) || file == null || file.Length == 0)
        {
            TempData["ErrorMessage"] = "Please provide a title and select a file.";
            return RedirectToAction(nameof(Index), new { eventId });
        }

        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (!AllowedExtensions.Contains(ext))
        {
            TempData["ErrorMessage"] = "Only PDF, PPT/PPTX, DOC/DOCX, and ZIP files are allowed.";
            return RedirectToAction(nameof(Index), new { eventId });
        }

        //simpan dalam App_Data supaya tak boleh access terus dari URL
        var folder = Path.Combine(_env.ContentRootPath, "App_Data", "Materials");
        Directory.CreateDirectory(folder);

        var storedName = $"{Guid.NewGuid()}{ext}";
        var fullPath = Path.Combine(folder, storedName);

        using (var stream = new FileStream(fullPath, FileMode.Create))
        {
            await file.CopyToAsync(stream);
        }

        _db.Materials.Add(new Material
        {
            EventId = eventId,
            UploadedBy = CurrentUserId,
            Title = title.Trim(),
            FilePath = storedName,
            UploadedAt = DateTime.UtcNow
        });

        //notify peserta yang dah confirm booking
        var participantIds = await _db.Bookings
            .Where(b => b.EventId == eventId && b.Status == "Confirmed")
            .Select(b => b.ParticipantId)
            .Distinct()
            .ToListAsync();

        foreach (var pid in participantIds)
        {
            _db.Notifications.Add(new Notification
            {
                UserId = pid,
                Type = "Booking",
                Message = $"New learning material for \"{ev.Title}\": {title.Trim()}.",
                IsRead = false,
                CreatedAt = DateTime.UtcNow
            });
        }

        await _db.SaveChangesAsync();
        TempData["SuccessMessage"] = $"Uploaded \"{title.Trim()}\" successfully.";
        return RedirectToAction(nameof(Index), new { eventId });
    }

    [HttpGet]
    public async Task<IActionResult> Download(int id)
    {
        var material = await _db.Materials
            .Include(m => m.Event)
            .FirstOrDefaultAsync(m => m.MaterialId == id);

        if (material == null) return NotFound();

        //hanya admin, trainer, organiser, atau peserta confirmed boleh download
        bool isAllowed = User.IsInRole("Administrator") ||
                         material.Event?.TrainerId == CurrentUserId ||
                         material.Event?.OrganiserId == CurrentUserId ||
                         await _db.Bookings.AnyAsync(b =>
                             b.EventId == material.EventId &&
                             b.ParticipantId == CurrentUserId &&
                             b.Status == "Confirmed");

        if (!isAllowed)
        {
            TempData["ErrorMessage"] = "You need a confirmed booking to download this material.";
            return RedirectToAction(nameof(Index), new { eventId = material.EventId });
        }

        var fullPath = Path.Combine(_env.ContentRootPath, "App_Data", "Materials", material.FilePath);
        if (!System.IO.File.Exists(fullPath)) return NotFound("File missing on server.");

        var ext = Path.GetExtension(material.FilePath);
        var downloadName = $"{material.Title}{ext}";
        var bytes = await System.IO.File.ReadAllBytesAsync(fullPath);
        return File(bytes, "application/octet-stream", downloadName);
    }
}
