using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using NexScholar.Web.Infrastructure;
using NexScholar.Web.Models;

namespace NexScholar.Web.Data;

/// <summary>
/// Seeds the demo data from the project brief (section 4). IDs are created in a fixed
/// order, so they are the same after every restart or Reset (logged-in cookies stay valid).
/// </summary>
public class DemoSeeder(MockDataStore store, IPasswordHasher<User> hasher, IOptions<NexScholarOptions> options)
{
    public const int MasterclassId = 1;
    public const int DataAnalysisId = 2;
    public const string DemoParticipantEmail = "participant@nexscholar.test";

    private readonly Dictionary<string, string> _hashCache = new();

    private static readonly string[] Names =
    {
        "Ahmad Faiz Kamal", "Nurul Izzah Hamid", "Lim Wei Jie", "Priya Ramasamy", "Muhammad Hafiz Roslan",
        "Tan Jia Hui", "Siti Aminah Yusof", "Arjun Nair", "Wong Kar Mun", "Nur Farhana Azmi",
        "Daniel Lee Chong", "Kavitha Subramaniam", "Amirul Hakim Zainal", "Chua Pei Shan", "Haziq Ikmal Rahim",
        "Deepa Krishnan", "Ong Zhi Hao", "Aina Sofea Jamil", "Raj Kumar Selvam", "Yap Hui Min",
        "Irfan Danial Shukri", "Lee Xin Yi", "Nadia Hanim Ismail", "Vikram Ganesan", "Goh Shu Ting",
        "Syafiq Aiman Hassan", "Teoh Mei Qi", "Balqis Humaira Noor", "Ng Jun Kai",
    };

    private static readonly string[] QueueNames =
        { "Hakimi Firdaus", "Chong Li Wen", "Anis Syuhada Malik", "Suresh Pillay", "Khoo Wei Lun" };

    public void Seed()
    {
        lock (store.Gate)
        {
            store.Clear();
            var now = Clock.Now;
            var today = Clock.Today;

            foreach (var r in RoleNames.All)
                store.Roles.Add(new Role { RoleId = store.NextId("Roles"), RoleName = r });

            // ---- Users (IDs 1..40) ----
            var admin = AddUser("Nur Aisyah Rahman", "admin@nexscholar.test", "Admin@123", RoleNames.Administrator);
            var org = AddUser("Farid Hakimi Osman", "organiser@nexscholar.test", "Organiser@123", RoleNames.Organiser);
            var org2 = AddUser("Tan Mei Ling", "organiser2@nexscholar.test", "Organiser@123", RoleNames.Organiser);
            var trainer = AddUser("Dr. Kumaravel Pillai", "trainer@nexscholar.test", "Trainer@123", RoleNames.Trainer);
            var trainer2 = AddUser("Dr. Siti Hajar Osman", "trainer2@nexscholar.test", "Trainer@123", RoleNames.Trainer);
            var me = AddUser("Aiman Danish Roslan", DemoParticipantEmail, "Participant@123", RoleNames.Participant);
            var queue = QueueNames.Select((n, i) => AddUser(n, $"queue{i + 1}@nexscholar.test", "Participant@123", RoleNames.Participant)).ToList();
            var p = Names.Select((n, i) => AddUser(n, $"p{i + 1:00}@nexscholar.test", "Participant@123", RoleNames.Participant)).ToList();
            me.Phone = "012-345 6789";

            // ---- E1: Research Writing Masterclass (brief demo: 30 seats at RM50) ----
            var e1 = AddEvent(org, trainer, "Research Writing Masterclass",
                "A full-day masterclass on structuring, drafting and revising journal articles, with live critique of participants' abstracts.",
                today.AddDays(14), 9, 17, DeliveryMode.Physical, "Seminar Room 2, Level 3, NexScholar Hub, Kuala Lumpur", null,
                50m, 30, today.AddDays(12).ToDateTime(new TimeOnly(23, 59)), EventStatus.Published);
            foreach (var u in p) PaidBooking(e1, u, BookingStatus.Confirmed, now.AddDays(-3));
            // the demo participant holds the last seat
            var held = AddBooking(e1, me, BookingStatus.Held, now);
            store.SeatHolds.Add(new SeatHold
            {
                HoldId = store.NextId("SeatHolds"), BookingId = held.BookingId, HeldAt = now,
                ExpiresAt = now.AddMinutes(options.Value.HoldMinutes), Status = HoldStatus.Active,
            });
            var heldSession = AddSession(held, e1, "payment");
            AddPayment(held, e1, PaymentStatus.Pending, null, heldSession.SessionId);
            for (int i = 0; i < queue.Count; i++)
            {
                var qb = PaidBooking(e1, queue[i], BookingStatus.Queued, now.AddMinutes(-60 + i * 10), purpose: "queue");
                qb.QueuedAt = now.AddMinutes(-55 + i * 10);
            }

            // ---- E2: paid, seats left (for declined / failed card tests) ----
            var e2 = AddEvent(org, trainer2, "Data Analysis with Python for Researchers",
                "Hands-on introduction to pandas and matplotlib for cleaning and visualising research data.",
                today.AddDays(21), 14, 17, DeliveryMode.Online, null, "https://meet.example.com/nx-python",
                80m, 20, today.AddDays(19).ToDateTime(new TimeOnly(23, 59)), EventStatus.Published);
            foreach (var u in p.Take(6)) PaidBooking(e2, u, BookingStatus.Confirmed, now.AddDays(-2));
            AddMaterial(e2, trainer2, "Pre-workshop setup guide", "Install Python and Jupyter before the session.", "setup-guide.pdf", now.AddDays(-1));

            // ---- E3: free with seats ----
            var e3 = AddEvent(org2, trainer, "Reference Management with Zotero",
                "Collect, organise and cite sources with Zotero, including Word plug-in and group libraries.",
                today.AddDays(10), 10, 12, DeliveryMode.Hybrid, "Lab 1, NexScholar Hub", "https://meet.example.com/nx-zotero",
                0m, 40, today.AddDays(9).ToDateTime(new TimeOnly(17, 0)), EventStatus.Published);
            foreach (var u in p.Skip(6).Take(12)) FreeBooking(e3, u, now.AddDays(-4));

            // ---- E4: free and full (no queue) ----
            var e4 = AddEvent(org, trainer2, "Thesis Formatting Clinic",
                "Small-group clinic fixing thesis templates, captions, tables of contents and references.",
                today.AddDays(7), 15, 17, DeliveryMode.Physical, "Meeting Room A, NexScholar Hub", null,
                0m, 5, today.AddDays(6).ToDateTime(new TimeOnly(17, 0)), EventStatus.Published);
            foreach (var u in p.Skip(18).Take(5)) FreeBooking(e4, u, now.AddDays(-5));

            // ---- E5: closed registration, queue refunded ----
            var e5 = AddEvent(org2, trainer, "Grant Proposal Writing",
                "Plan and write a competitive research grant proposal, from aims to budget justification.",
                today.AddDays(3), 9, 13, DeliveryMode.Physical, "Seminar Room 1, NexScholar Hub", null,
                120m, 8, today.AddDays(-1).ToDateTime(new TimeOnly(23, 59)), EventStatus.Closed);
            foreach (var u in p.Take(8)) PaidBooking(e5, u, BookingStatus.Confirmed, now.AddDays(-10));
            foreach (var u in p.Skip(8).Take(2))
            {
                var b = PaidBooking(e5, u, BookingStatus.Unplaced, now.AddDays(-6), purpose: "queue");
                b.QueuedAt = now.AddDays(-6);
                AddRefund(b, RefundReason.RegistrationClosed, now.AddDays(-1));
            }

            // ---- E6: cancelled paid workshop with refunds ----
            var e6 = AddEvent(org2, trainer2, "Statistics for Social Science Research",
                "Choosing and reporting statistical tests for survey and experimental data.",
                today.AddDays(5), 9, 16, DeliveryMode.Online, null, "https://meet.example.com/nx-stats",
                60m, 25, today.AddDays(4).ToDateTime(new TimeOnly(23, 59)), EventStatus.Cancelled);
            e6.CancellationReason = "The trainer is unavailable due to a medical emergency. A new date will be announced.";
            foreach (var u in p.Skip(10).Take(3).Append(me))
            {
                var b = PaidBooking(e6, u, BookingStatus.Cancelled, now.AddDays(-7));
                AddRefund(b, RefundReason.EventCancelled, now.AddDays(-2));
            }

            // ---- E7: completed workshop (attendance, feedback, certificates) ----
            var e7 = AddEvent(org, trainer, "Literature Review Strategies",
                "Search, screen and synthesise literature systematically, with a PRISMA walkthrough.",
                today.AddDays(-2), 9, 12, DeliveryMode.Physical, "Seminar Room 2, NexScholar Hub", null,
                0m, 25, today.AddDays(-4).ToDateTime(new TimeOnly(17, 0)), EventStatus.Completed);
            var attended = new List<Booking>();
            var meDone = FreeBooking(e7, me, now.AddDays(-9));
            AddAttendance(meDone, org, e7.StartsAt.AddMinutes(-5));
            foreach (var u in p.Take(10)) attended.Add(FreeBooking(e7, u, now.AddDays(-9)));
            string[] comments =
            {
                "Very practical. The PRISMA walkthrough cleared up a lot for me.",
                "Good pace, would like more time on search strings.",
                "Excellent examples from real theses.",
                "Slides were dense but useful to keep.",
                "Helpful, but the room was a bit cold.",
                "Clear explanations and good Q&A.",
                "I finally understand how to screen papers properly.",
                "",
            };
            int[] ratings = { 5, 4, 5, 3, 4, 5, 5, 4 };
            for (int i = 0; i < 8; i++)
            {
                AddAttendance(attended[i], org, e7.StartsAt.AddMinutes(-10 + i));
                store.Feedbacks.Add(new Feedback
                {
                    FeedbackId = store.NextId("Feedbacks"), BookingId = attended[i].BookingId, Rating = ratings[i],
                    Comments = comments[i] == "" ? null : comments[i], SubmittedAt = e7.EndsAt.AddHours(2 + i),
                });
                store.Certificates.Add(new Certificate
                {
                    CertificateId = store.NextId("Certificates"),
                    CertificateCode = i == 0 ? "NXC-7Q4M-K2PA" : "NXC-" + Codes.Random(2, 4),
                    BookingId = attended[i].BookingId, IssuedAt = e7.EndsAt.AddHours(3 + i),
                });
            }
            AddMaterial(e7, trainer, "Session slides", "Slides from the workshop.", "literature-review-slides.pptx", e7.StartsAt.AddDays(-1));
            AddMaterial(e7, trainer, "PRISMA checklist", "Checklist template used in the exercise.", "prisma-checklist.docx", e7.StartsAt.AddDays(-1));

            // ---- E8: draft ----
            AddEvent(org, trainer, "Academic Presentation Skills",
                "Design clear slides and deliver confident conference talks.",
                today.AddDays(30), 9, 12, DeliveryMode.Physical, "Seminar Room 1, NexScholar Hub", null,
                30m, 20, today.AddDays(28).ToDateTime(new TimeOnly(23, 59)), EventStatus.Draft);

            // ---- E9: today, for QR check-in ----
            var e9 = AddEvent(org, trainer2, "Citation and Research Ethics Briefing",
                "Plagiarism, self-citation, authorship and data ethics in a short briefing.",
                today, 8, 23, DeliveryMode.Physical, "Auditorium, NexScholar Hub", null,
                0m, 30, today.ToDateTime(new TimeOnly(7, 0)), EventStatus.Closed);
            e9.EndTime = new TimeOnly(23, 59);
            FreeBooking(e9, me, now.AddDays(-6));
            foreach (var (u, i) in p.Take(15).Select((u, i) => (u, i)))
            {
                var b = FreeBooking(e9, u, now.AddDays(-6));
                if (i < 5) AddAttendance(b, org, e9.StartsAt.AddMinutes(i * 3));
            }

            // ---- A few notifications for the demo participant ----
            Note(me, NotificationType.Booking, $"A seat in \"{e1.Title}\" is held for you for {options.Value.HoldMinutes} minutes. Pay to confirm it.", held.BookingId, now, false);
            Note(me, NotificationType.Cancellation, $"\"{e6.Title}\" has been cancelled. Reason: {e6.CancellationReason} Any payment will be refunded in full.", null, now.AddDays(-2), true);
            Note(me, NotificationType.Refund, $"Your refund of RM60.00 for \"{e6.Title}\" is completed (the workshop was cancelled).", null, now.AddDays(-2), true);
            Note(me, NotificationType.Booking, $"New learning material for \"{e7.Title}\": Session slides.", meDone.BookingId, now.AddDays(-3), true);
            Note(trainer, NotificationType.Booking, $"You have been assigned as trainer for \"{e1.Title}\" on {e1.EventDate:d MMM yyyy}.", null, now.AddDays(-12), false);
        }
    }

    // ---------- helpers ----------
    private User AddUser(string name, string email, string password, string role)
    {
        var user = new User
        {
            UserId = store.NextId("Users"), RoleId = store.RoleId(role), FullName = name, Email = email,
            Status = UserStatus.Active, CreatedAt = Clock.Now.AddDays(-30),
        };
        // Hashing is slow on purpose; seed users that share a password share one hash.
        if (!_hashCache.TryGetValue(password, out var hash)) _hashCache[password] = hash = hasher.HashPassword(user, password);
        user.PasswordHash = hash;
        store.Users.Add(user);
        return user;
    }

    private Event AddEvent(User organiser, User trainer, string title, string description, DateOnly date, int startHour, int endHour,
        DeliveryMode mode, string? venue, string? url, decimal fee, int capacity, DateTime deadline, EventStatus status)
    {
        var ev = new Event
        {
            EventId = store.NextId("Events"), OrganiserId = organiser.UserId, TrainerId = trainer.UserId, Title = title,
            Description = description, EventDate = date, StartTime = new TimeOnly(startHour, 0), EndTime = new TimeOnly(endHour, 0),
            DeliveryMode = mode, Venue = venue, MeetingUrl = url, Fee = fee, Currency = "MYR", Capacity = capacity,
            RegistrationDeadline = deadline, Status = status, CreatedAt = Clock.Now.AddDays(-20),
        };
        store.Events.Add(ev);
        return ev;
    }

    private Booking AddBooking(Event ev, User u, BookingStatus status, DateTime at)
    {
        var b = new Booking
        {
            BookingId = store.NextId("Bookings"), BookingRef = "NX-" + Codes.Random(2, 4), EventId = ev.EventId,
            ParticipantId = u.UserId, Status = status, CreatedAt = at,
        };
        if (status == BookingStatus.Confirmed) { b.ConfirmedAt = at; b.QrToken = Codes.Random(); }
        store.Bookings.Add(b);
        return b;
    }

    private Booking FreeBooking(Event ev, User u, DateTime at) => AddBooking(ev, u, BookingStatus.Confirmed, at);

    private Booking PaidBooking(Event ev, User u, BookingStatus status, DateTime at, string purpose = "payment")
    {
        var b = AddBooking(ev, u, status, at);
        var session = AddSession(b, ev, purpose);
        session.Status = SessionStatus.Completed;
        var txn = new GatewayTransaction
        {
            GatewayTxnId = "txn_seed" + b.BookingId.ToString("0000"), SessionId = session.SessionId, CardLast4 = "4242",
            Amount = ev.Fee, Currency = ev.Currency, Outcome = CardOutcome.Succeeded,
            WebhookEventId = "evt_seed" + b.BookingId.ToString("0000"), ProcessedAt = at.AddMinutes(2),
        };
        store.GatewayTransactions.Add(txn);
        AddPayment(b, ev, PaymentStatus.Succeeded, txn.GatewayTxnId, session.SessionId, at.AddMinutes(2));
        return b;
    }

    private PaymentSession AddSession(Booking b, Event ev, string purpose)
    {
        var s = new PaymentSession
        {
            SessionId = "cs_seed" + b.BookingId.ToString("0000"), BookingRef = b.BookingRef, Amount = ev.Fee,
            Currency = ev.Currency, CallbackUrl = "/webhooks/gateway", Status = SessionStatus.Open, CreatedAt = b.CreatedAt, Purpose = purpose,
        };
        store.PaymentSessions.Add(s);
        return s;
    }

    private void AddPayment(Booking b, Event ev, PaymentStatus status, string? txnId, string sessionId, DateTime? paidAt = null) =>
        store.Payments.Add(new Payment
        {
            PaymentId = store.NextId("Payments"), BookingId = b.BookingId, GatewayTxnId = txnId, Amount = ev.Fee,
            Currency = ev.Currency, Status = status, CreatedAt = b.CreatedAt, PaidAt = paidAt, SessionId = sessionId,
        });

    private void AddRefund(Booking b, RefundReason reason, DateTime at)
    {
        var payment = store.PaymentFor(b.BookingId)!;
        payment.Status = PaymentStatus.Refunded;
        var gr = "rf_seed" + b.BookingId.ToString("0000");
        store.GatewayRefunds.Add(new GatewayRefund
        {
            GatewayRefundId = gr, GatewayTxnId = payment.GatewayTxnId!, Amount = payment.Amount, Currency = payment.Currency,
            Reason = reason.ToString(), Status = RefundStatus.Completed, WebhookEventId = "evt_seedrf" + b.BookingId.ToString("0000"), ProcessedAt = at,
        });
        store.Refunds.Add(new Refund
        {
            RefundId = store.NextId("Refunds"), PaymentId = payment.PaymentId, Amount = payment.Amount, Reason = reason,
            Status = RefundStatus.Completed, GatewayRefundId = gr, RequestedAt = at, CompletedAt = at,
        });
    }

    private void AddAttendance(Booking b, User scannedBy, DateTime at) =>
        store.Attendances.Add(new Attendance { AttendanceId = store.NextId("Attendances"), BookingId = b.BookingId, ScannedBy = scannedBy.UserId, CheckedInAt = at });

    private void AddMaterial(Event ev, User trainer, string title, string description, string file, DateTime at) =>
        store.Materials.Add(new Material
        {
            MaterialId = store.NextId("Materials"), EventId = ev.EventId, UploadedBy = trainer.UserId, Title = title,
            Description = description, FilePath = $"materials/{ev.EventId}/{file}", UploadedAt = at,
        });

    private void Note(User u, NotificationType type, string message, int? bookingId, DateTime at, bool read) =>
        store.Notifications.Add(new Notification
        {
            NotificationId = store.NextId("Notifications"), UserId = u.UserId, BookingId = bookingId, Type = type,
            Message = message, IsRead = read, CreatedAt = at,
        });
}
