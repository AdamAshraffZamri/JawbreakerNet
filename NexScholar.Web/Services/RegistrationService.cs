using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using NexScholar.Web.Data;
using NexScholar.Web.Models;

namespace NexScholar.Web.Services;

// UC005 Register and Hold Seat
public class RegistrationService
{
    private readonly AppDbContext _db;
    private readonly SeatHoldService _holds;
    private readonly IPaymentGatewayClient _gateway;
    private readonly NotificationService _notifications;
    private readonly ILogger<RegistrationService> _log;

    public RegistrationService(AppDbContext db, SeatHoldService holds, IPaymentGatewayClient gateway,
        NotificationService notifications, ILogger<RegistrationService> log)
    {
        _db = db;
        _holds = holds;
        _gateway = gateway;
        _notifications = notifications;
        _log = log;
    }

    // SDD 3.2.3 Register. Free workshop: Confirmed at once. Paid workshop: Held until paid.
    public async Task<BookingResult> RegisterAsync(int eventId, int participantId)
    {
        Booking booking;
        Event? ev;

        await using (var tx = await _db.Database.BeginTransactionAsync())
        {
            await LockEventRowAsync(eventId);

            ev = await _db.Events.AsNoTracking().Include(e => e.Bookings)
                .FirstOrDefaultAsync(e => e.EventId == eventId);
            if (ev == null) return new BookingResult(false, "Workshop not found.");
            if (!ev.IsRegistrationOpen()) return new BookingResult(false, "Registration for this workshop is closed.");

            var existing = ev.Bookings.FirstOrDefault(b =>
                b.ParticipantId == participantId && (b.Status is "Held" or "Queued" or "Confirmed"));
            if (existing != null)
                return new BookingResult(false, "You already have a booking for this workshop.", existing.BookingId);

            var isFree = ev.Fee <= 0;
            if (QueueService.SeatsForNewBooking(ev) <= 0)
                return new BookingResult(false, isFree
                    ? "Workshop full."
                    : "Workshop full. You can join the queue instead.");

            booking = new Booking
            {
                // Both must be unique, so every booking gets its own random value
                BookingRef = "NXS-BK-" + Guid.NewGuid().ToString("N")[..12].ToUpper(),
                QrToken = "QR-NXS-" + Guid.NewGuid().ToString("N"),
                EventId = eventId,
                ParticipantId = participantId,
                Status = isFree ? "Confirmed" : "Held",
                ConfirmedAt = isFree ? DateTime.UtcNow : null
            };
            if (!isFree)
            {
                _holds.CreateHold(booking);
                // The amount comes from the database, never from the browser
                booking.Payments.Add(new Payment { Amount = ev.Fee, Currency = ev.Currency });
            }
            _db.Bookings.Add(booking);

            try
            {
                await _db.SaveChangesAsync();
                await tx.CommitAsync();
            }
            catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
            {
                // The unique index refused a second active booking (for example a double click)
                _db.ChangeTracker.Clear();
                return new BookingResult(false, "You already have a booking for this workshop.");
            }
        }

        var message = booking.Status == "Confirmed"
            ? $"Your booking for \"{ev.Title}\" is confirmed."
            : $"Your seat for \"{ev.Title}\" is held. Please pay before the time runs out.";
        await _notifications.CreateAsync(participantId, booking.BookingId, "Booking", message);
        return new BookingResult(true, message, booking.BookingId);
    }

    // SDD 3.2.3 PayNow. Uses the same BookingRef every time, so the gateway can return its open session.
    public async Task<BookingResult> PayNowAsync(int bookingId, int participantId)
    {
        var booking = await GetBookingAsync(bookingId, participantId);
        if (booking == null) return new BookingResult(false, "Booking not found.");

        var now = DateTime.UtcNow;
        var payment = booking.Payments.FirstOrDefault(p => p.Status == "Pending");
        if (booking.Status != "Held" || payment == null ||
            !booking.SeatHolds.Any(h => h.Status == "Active" && h.ExpiresAt > now))
            return new BookingResult(false, "Your seat hold has ended.", bookingId);

        var session = await _gateway.CreateCheckoutSessionAsync(booking.BookingRef, payment.Amount, payment.Currency);
        if (session.Success)
            return new BookingResult(true, "Please complete your payment.", bookingId, session.CheckoutUrl);

        // UC007 exception flow: the gateway is down, so do not block the seat
        _log.LogWarning("Checkout for booking {BookingId} failed: {Error}", bookingId, session.Error);
        const string message = "The payment page is not available, so your seat hold was cancelled. Please try again later.";
        await _holds.ReleaseHoldAsync(bookingId, message, "Cancelled");
        return new BookingResult(false, message, bookingId);
    }

    // My Bookings, newest first
    public Task<List<Booking>> GetMyBookingsAsync(int participantId) =>
        _db.Bookings.AsNoTracking()
            .Include(b => b.Event)
            .Include(b => b.SeatHolds)
            .Where(b => b.ParticipantId == participantId)
            .OrderByDescending(b => b.CreatedAt)
            .ToListAsync();

    // Returns null if the booking belongs to someone else, so the controller can answer 404
    public Task<Booking?> GetBookingAsync(int bookingId, int participantId) =>
        _db.Bookings.AsNoTracking()
            .Include(b => b.Event)
            .Include(b => b.SeatHolds)
            .Include(b => b.Payments)
            .FirstOrDefaultAsync(b => b.BookingId == bookingId && b.ParticipantId == participantId);

    // Makes other requests for the same workshop wait until this transaction ends (Step 5)
    private async Task LockEventRowAsync(int eventId)
    {
        if (_db.Database.IsSqlServer())
            await _db.Database.ExecuteSqlAsync(
                $"SELECT EventId FROM Events WITH (UPDLOCK, ROWLOCK) WHERE EventId = {eventId}");
    }
}
