using NexScholar.Web.Models;

namespace NexScholar.Web.Data;

/// <summary>
/// In-memory stand-in for SQL Server. One instance for the whole app.
/// Every change goes through <see cref="Gate"/> so two requests can never take the
/// same last seat (SRS 2.5.1: 50 people try the last seat, only 1 hold).
/// </summary>
public class MockDataStore
{
    public object Gate { get; } = new();

    // NexScholarDB
    public List<Role> Roles { get; } = new();
    public List<User> Users { get; } = new();
    public List<Notification> Notifications { get; } = new();
    public List<Event> Events { get; } = new();
    public List<Booking> Bookings { get; } = new();
    public List<SeatHold> SeatHolds { get; } = new();
    public List<Payment> Payments { get; } = new();
    public List<WebhookEvent> WebhookEvents { get; } = new();
    public List<Refund> Refunds { get; } = new();
    public List<Material> Materials { get; } = new();
    public List<Attendance> Attendances { get; } = new();
    public List<Feedback> Feedbacks { get; } = new();
    public List<Certificate> Certificates { get; } = new();

    // NexScholarPaymentGatewayDB (separate service in the real system)
    public List<PaymentSession> PaymentSessions { get; } = new();
    public List<GatewayTransaction> GatewayTransactions { get; } = new();
    public List<GatewayRefund> GatewayRefunds { get; } = new();

    // Demo switches (Demo console)
    public bool GatewayOffline { get; set; }
    public bool GatewayRefundsFail { get; set; }
    /// <summary>Last payment notification the gateway sent, for the "resend" demo.</summary>
    public string? LastPaymentTxnId { get; set; }

    private readonly Dictionary<string, int> _ids = new();

    public int NextId(string table)
    {
        _ids.TryGetValue(table, out var last);
        _ids[table] = last + 1;
        return last + 1;
    }

    public void Clear()
    {
        Roles.Clear(); Users.Clear(); Notifications.Clear(); Events.Clear(); Bookings.Clear();
        SeatHolds.Clear(); Payments.Clear(); WebhookEvents.Clear(); Refunds.Clear(); Materials.Clear();
        Attendances.Clear(); Feedbacks.Clear(); Certificates.Clear();
        PaymentSessions.Clear(); GatewayTransactions.Clear(); GatewayRefunds.Clear();
        GatewayOffline = false; GatewayRefundsFail = false; LastPaymentTxnId = null;
        _ids.Clear();
    }

    // ---- Lookups ----
    public User? User(int id) => Users.FirstOrDefault(u => u.UserId == id);
    public Event? Event(int id) => Events.FirstOrDefault(e => e.EventId == id);
    public Booking? Booking(int id) => Bookings.FirstOrDefault(b => b.BookingId == id);
    public string RoleOf(User u) => Roles.First(r => r.RoleId == u.RoleId).RoleName;
    public int RoleId(string roleName) => Roles.First(r => r.RoleName == roleName).RoleId;
    public string NameOf(int? userId) => userId is int id ? User(id)?.FullName ?? "Unknown" : "Not assigned";

    public Payment? PaymentFor(int bookingId) =>
        Payments.Where(p => p.BookingId == bookingId).OrderByDescending(p => p.PaymentId).FirstOrDefault();

    public SeatHold? ActiveHold(int bookingId) =>
        SeatHolds.FirstOrDefault(h => h.BookingId == bookingId && h.Status == HoldStatus.Active);

    public SeatHold? LatestHold(int bookingId) =>
        SeatHolds.Where(h => h.BookingId == bookingId).OrderByDescending(h => h.HoldId).FirstOrDefault();

    public IEnumerable<Booking> BookingsFor(int eventId) => Bookings.Where(b => b.EventId == eventId);

    public int ConfirmedCount(int eventId) => BookingsFor(eventId).Count(b => b.Status == BookingStatus.Confirmed);
    public int HeldCount(int eventId) => BookingsFor(eventId).Count(b => b.Status == BookingStatus.Held);

    /// <summary>M3-F3: capacity minus confirmed minus held.</summary>
    public int AvailableSeats(Event e) => Math.Max(0, e.Capacity - ConfirmedCount(e.EventId) - HeldCount(e.EventId));

    /// <summary>FIFO order: payment confirmed time, then lower BookingId (UC006).</summary>
    public List<Booking> Queue(int eventId) => BookingsFor(eventId)
        .Where(b => b.IsInQueue)
        .OrderBy(b => b.QueuedAt).ThenBy(b => b.BookingId)
        .ToList();

    public int? QueueNumber(Booking b)
    {
        if (!b.IsInQueue) return null;
        var idx = Queue(b.EventId).FindIndex(x => x.BookingId == b.BookingId);
        return idx < 0 ? null : idx + 1;
    }

    public Booking? ActiveBooking(int eventId, int participantId) =>
        Bookings.FirstOrDefault(b => b.EventId == eventId && b.ParticipantId == participantId && b.IsActive);

    public Attendance? AttendanceFor(int bookingId) => Attendances.FirstOrDefault(a => a.BookingId == bookingId);
    public Feedback? FeedbackFor(int bookingId) => Feedbacks.FirstOrDefault(f => f.BookingId == bookingId);
    public Certificate? CertificateFor(int bookingId) => Certificates.FirstOrDefault(c => c.BookingId == bookingId);

    public IEnumerable<Refund> RefundsFor(int bookingId)
    {
        var paymentIds = Payments.Where(p => p.BookingId == bookingId).Select(p => p.PaymentId).ToHashSet();
        return Refunds.Where(r => paymentIds.Contains(r.PaymentId));
    }
}
