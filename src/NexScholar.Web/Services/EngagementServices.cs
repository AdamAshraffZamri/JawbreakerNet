using NexScholar.Web.Data;
using NexScholar.Web.Infrastructure;
using NexScholar.Web.Models;
using QRCoder;

namespace NexScholar.Web.Services;

/// <summary>M6: materials, QR attendance, feedback and certificates.</summary>
public class EngagementService(MockDataStore store, NotificationService notify)
{
    public static readonly string[] AllowedExtensions = { ".pdf", ".pptx", ".docx", ".zip" };
    public const long MaxFileBytes = 10 * 1024 * 1024;

    // ---- Materials (UC009) ----
    public string? AddMaterial(int trainerId, MaterialInput input)
    {
        lock (store.Gate)
        {
            var ev = store.Event(input.EventId);
            if (ev == null || ev.TrainerId != trainerId) return "You are not the assigned trainer for this workshop.";
            var file = input.File!;
            var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
            if (!AllowedExtensions.Contains(ext)) return "Only PDF, PPTX, DOCX and ZIP files are accepted.";
            if (file.Length == 0) return "The file is empty.";
            if (file.Length > MaxFileBytes) return "The file is larger than 10 MB.";

            // Prototype: only the details are kept, the file itself is not stored.
            store.Materials.Add(new Material
            {
                MaterialId = store.NextId("Materials"),
                EventId = ev.EventId,
                UploadedBy = trainerId,
                Title = input.Title.Trim(),
                Description = input.Description,
                FilePath = $"materials/{ev.EventId}/{Path.GetFileName(file.FileName)}",
                UploadedAt = Clock.Now,
            });
            foreach (var b in store.BookingsFor(ev.EventId).Where(b => b.Status == BookingStatus.Confirmed))
                notify.Send(b.ParticipantId, NotificationType.Booking, $"New learning material for \"{ev.Title}\": {input.Title.Trim()}.", b.BookingId);
            return null;
        }
    }

    public List<Material> Materials(int eventId)
    {
        lock (store.Gate) return store.Materials.Where(m => m.EventId == eventId).OrderByDescending(m => m.UploadedAt).ToList();
    }

    /// <summary>M6-F2: only a confirmed booking opens materials.</summary>
    public bool CanAccessMaterials(int eventId, int participantId)
    {
        lock (store.Gate)
            return store.Bookings.Any(b => b.EventId == eventId && b.ParticipantId == participantId && b.Status == BookingStatus.Confirmed);
    }

    // ---- QR ticket and check-in (UC010) ----
    public static string QrDataUri(string text)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
        var png = new PngByteQRCode(data).GetGraphic(10);
        return "data:image/png;base64," + Convert.ToBase64String(png);
    }

    public CheckInResult CheckIn(string token, int organiserId, int? expectedEventId, bool isAdmin = false)
    {
        lock (store.Gate)
        {
            token = (token ?? "").Trim().ToUpperInvariant();
            var booking = store.Bookings.FirstOrDefault(b => b.QrToken == token);
            if (booking == null) return new(CheckInOutcome.InvalidTicket, "Invalid ticket. This code does not match any booking.");
            var ev = store.Event(booking.EventId)!;
            if (!isAdmin && ev.OrganiserId != organiserId)
                return new(CheckInOutcome.NotYourEvent, "Access denied. Only the organiser of this workshop can check in its tickets.", ev);
            if (expectedEventId != null && expectedEventId != ev.EventId)
                return new(CheckInOutcome.InvalidTicket, $"Invalid ticket for this workshop. It belongs to \"{ev.Title}\".", ev);

            var name = store.NameOf(booking.ParticipantId);
            if (booking.Status != BookingStatus.Confirmed)
                return new(CheckInOutcome.InvalidTicket, $"Invalid ticket. The booking is {booking.Status}, not confirmed.", ev, booking, name);
            if (ev.Status == EventStatus.Cancelled)
                return new(CheckInOutcome.InvalidTicket, "This workshop was cancelled.", ev, booking, name);

            var existing = store.AttendanceFor(booking.BookingId);
            if (existing != null)
                return new(CheckInOutcome.AlreadyCheckedIn, $"Already checked in at {Format.Time(existing.CheckedInAt)}. No new record was added.",
                    ev, booking, name, existing.CheckedInAt);

            var att = new Attendance
            {
                AttendanceId = store.NextId("Attendances"),
                BookingId = booking.BookingId,
                ScannedBy = organiserId,
                CheckedInAt = Clock.Now,
            };
            store.Attendances.Add(att);
            return new(CheckInOutcome.CheckedIn, $"Checked in at {Format.Time(att.CheckedInAt)}.", ev, booking, name, att.CheckedInAt);
        }
    }

    // ---- Feedback (UC011) ----
    public string? SubmitFeedback(int participantId, FeedbackInput input)
    {
        lock (store.Gate)
        {
            var booking = store.Booking(input.BookingId);
            if (booking == null || booking.ParticipantId != participantId) return "Booking not found.";
            if (store.AttendanceFor(booking.BookingId) == null) return "Attendance check-in is required before you can give feedback.";
            if (store.FeedbackFor(booking.BookingId) != null) return "You have already submitted feedback for this workshop.";
            store.Feedbacks.Add(new Feedback
            {
                FeedbackId = store.NextId("Feedbacks"),
                BookingId = booking.BookingId,
                Rating = input.Rating,
                Comments = string.IsNullOrWhiteSpace(input.Comments) ? null : input.Comments.Trim(),
                SubmittedAt = Clock.Now,
            });
            return null;
        }
    }

    /// <summary>M6-F6: no participant names or payment details.</summary>
    public FeedbackSummary Summary(int eventId)
    {
        lock (store.Gate)
        {
            var ids = store.BookingsFor(eventId).Select(b => b.BookingId).ToHashSet();
            var list = store.Feedbacks.Where(f => ids.Contains(f.BookingId)).OrderByDescending(f => f.SubmittedAt).ToList();
            var dist = new int[5];
            foreach (var f in list) dist[f.Rating - 1]++;
            return new FeedbackSummary(list.Count, list.Count == 0 ? null : list.Average(f => f.Rating), dist,
                list.Where(f => f.Comments != null).Select(f => (f.Rating, f.Comments!, f.SubmittedAt)).ToList());
        }
    }

    // ---- Certificates (UC012) ----
    public List<string> MissingForCertificate(Booking booking)
    {
        lock (store.Gate)
        {
            var missing = new List<string>();
            if (booking.Status != BookingStatus.Confirmed) missing.Add("A confirmed booking");
            if (store.AttendanceFor(booking.BookingId) == null) missing.Add("QR check-in at the workshop");
            if (store.FeedbackFor(booking.BookingId) == null) missing.Add("Post-workshop feedback");
            return missing;
        }
    }

    public Certificate? IssueCertificate(Booking booking)
    {
        lock (store.Gate)
        {
            if (MissingForCertificate(booking).Count > 0) return null;
            var cert = store.CertificateFor(booking.BookingId);
            if (cert != null) return cert;
            cert = new Certificate
            {
                CertificateId = store.NextId("Certificates"),
                CertificateCode = "NXC-" + Codes.Random(2, 4),
                BookingId = booking.BookingId,
                IssuedAt = Clock.Now,
            };
            store.Certificates.Add(cert);
            return cert;
        }
    }

    public (Certificate Cert, Booking Booking, Event Event, string Holder)? Verify(string code)
    {
        lock (store.Gate)
        {
            var cert = store.Certificates.FirstOrDefault(c => c.CertificateCode.Equals((code ?? "").Trim(), StringComparison.OrdinalIgnoreCase));
            if (cert == null) return null;
            var booking = store.Booking(cert.BookingId)!;
            return (cert, booking, store.Event(booking.EventId)!, store.NameOf(booking.ParticipantId));
        }
    }
}

/// <summary>M5-F9 financial summary and M2-F7 cross-event review.</summary>
public class ReportService(MockDataStore store)
{
    public List<FinanceRow> Finance(int? organiserId = null)
    {
        lock (store.Gate)
        {
            return store.Events.Where(e => e.Fee > 0 && (organiserId == null || e.OrganiserId == organiserId))
                .OrderBy(e => e.StartsAt)
                .Select(e =>
                {
                    var (received, refunded, failed) = Money(e.EventId);
                    return new FinanceRow(e, store.NameOf(e.OrganiserId), store.ConfirmedCount(e.EventId), received, refunded, failed);
                }).ToList();
        }
    }

    public (decimal Received, decimal Refunded, int FailedRefunds) Money(int eventId)
    {
        lock (store.Gate)
        {
            var bookingIds = store.BookingsFor(eventId).Select(b => b.BookingId).ToHashSet();
            var payments = store.Payments.Where(p => bookingIds.Contains(p.BookingId)).ToList();
            var received = payments.Where(p => p.Status is PaymentStatus.Succeeded or PaymentStatus.Refunded).Sum(p => p.Amount);
            var paymentIds = payments.Select(p => p.PaymentId).ToHashSet();
            var refunds = store.Refunds.Where(r => paymentIds.Contains(r.PaymentId)).ToList();
            return (received, refunds.Where(r => r.Status == RefundStatus.Completed).Sum(r => r.Amount),
                refunds.Count(r => r.Status == RefundStatus.Failed));
        }
    }

    public List<ReviewRow> Review()
    {
        lock (store.Gate)
        {
            return store.Events.Where(e => e.Status != EventStatus.Draft).OrderByDescending(e => e.StartsAt).Select(e =>
            {
                var bookings = store.BookingsFor(e.EventId).ToList();
                var ids = bookings.Select(b => b.BookingId).ToHashSet();
                var feedback = store.Feedbacks.Where(f => ids.Contains(f.BookingId)).ToList();
                var (received, refunded, _) = Money(e.EventId);
                return new ReviewRow(e, store.NameOf(e.OrganiserId), store.NameOf(e.TrainerId),
                    bookings.Count(b => b.Status == BookingStatus.Confirmed),
                    bookings.Count(b => b.Status == BookingStatus.Held),
                    store.Queue(e.EventId).Count,
                    store.Attendances.Count(a => ids.Contains(a.BookingId)),
                    received, refunded,
                    feedback.Count == 0 ? null : feedback.Average(f => f.Rating), feedback.Count);
            }).ToList();
        }
    }
}
