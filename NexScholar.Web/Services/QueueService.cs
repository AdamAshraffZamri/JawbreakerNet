using Microsoft.EntityFrameworkCore;
using NexScholar.Web.Data;
using NexScholar.Web.Models;

namespace NexScholar.Web.Services;

// What the M3 services give back to the controllers
public record BookingResult(bool Success, string Message, int? BookingId = null, string? CheckoutUrl = null);

// UC006 Manage Pre-Paid FIFO Queue
// A Queued booking with an empty QueuedAt has not been paid yet, so it has no queue number.
public class QueueService
{
    private readonly AppDbContext _db;
    private readonly IPaymentGatewayClient _gateway;
    private readonly IRefundService _refunds;
    private readonly NotificationService _notifications;
    private readonly ILogger<QueueService> _log;

    public QueueService(AppDbContext db, IPaymentGatewayClient gateway, IRefundService refunds,
        NotificationService notifications, ILogger<QueueService> log)
    {
        _db = db;
        _gateway = gateway;
        _refunds = refunds;
        _notifications = notifications;
        _log = log;
    }

    // The paid queue of one workshop, first in line first (same time: lower BookingId wins)
    private IQueryable<Booking> PaidQueue(int eventId) =>
        _db.Bookings
            .Where(b => b.EventId == eventId && b.Status == "Queued" && b.QueuedAt != null)
            .OrderBy(b => b.QueuedAt)
            .ThenBy(b => b.BookingId);

    // Free seats that are not already owed to people who paid to queue.
    // Without this, a new person could take a freed seat just before the queue is promoted.
    public static int SeatsForNewBooking(Event ev) =>
        ev.CalculateAvailableSeats() - ev.Bookings.Count(b => b.Status == "Queued" && b.QueuedAt != null);

    // Returns 1, 2, 3... or null if this booking is not in the paid queue
    public async Task<int?> GetQueuePositionAsync(int bookingId, int participantId)
    {
        var mine = await _db.Bookings.AsNoTracking()
            .FirstOrDefaultAsync(b => b.BookingId == bookingId && b.ParticipantId == participantId);
        if (mine == null || mine.Status != "Queued" || mine.QueuedAt == null) return null;

        var ahead = await _db.Bookings.CountAsync(b =>
            b.EventId == mine.EventId && b.Status == "Queued" &&
            (b.QueuedAt < mine.QueuedAt || (b.QueuedAt == mine.QueuedAt && b.BookingId < mine.BookingId)));
        return ahead + 1;
    }

    // SDD 3.2.3 JoinQueue. The person gets a queue number only after paying.
    public async Task<BookingResult> JoinQueueAsync(int eventId, int participantId)
    {
        int bookingId;
        string bookingRef;
        decimal amount;
        string currency;

        await using (var tx = await _db.Database.BeginTransactionAsync())
        {
            await LockEventRowAsync(eventId);

            var ev = await _db.Events.AsNoTracking().Include(e => e.Bookings)
                .FirstOrDefaultAsync(e => e.EventId == eventId);
            if (ev == null) return new BookingResult(false, "Workshop not found.");
            if (!ev.IsRegistrationOpen()) return new BookingResult(false, "Registration for this workshop is closed.");
            if (ev.Fee <= 0) return new BookingResult(false, "Free workshops do not have a queue.");

            var existing = ev.Bookings.FirstOrDefault(b =>
                b.ParticipantId == participantId && (b.Status is "Held" or "Queued" or "Confirmed"));
            if (existing != null && (existing.Status != "Queued" || existing.QueuedAt != null))
                return new BookingResult(false, "You already have a booking for this workshop.", existing.BookingId);

            if (existing == null)
            {
                if (SeatsForNewBooking(ev) > 0)
                    return new BookingResult(false, "This workshop still has free seats. Please book a seat instead.");

                var booking = new Booking
                {
                    BookingRef = "NXS-BK-" + Guid.NewGuid().ToString("N")[..12].ToUpper(),
                    QrToken = "QR-NXS-" + Guid.NewGuid().ToString("N"),
                    EventId = eventId,
                    ParticipantId = participantId,
                    Status = "Queued",
                    QueuedAt = null // filled in after the payment is verified
                };
                booking.Payments.Add(new Payment { Amount = ev.Fee, Currency = ev.Currency });
                _db.Bookings.Add(booking);
                await _db.SaveChangesAsync();

                bookingId = booking.BookingId;
                bookingRef = booking.BookingRef;
            }
            else
            {
                // UC006 Alt flow 2: an earlier queue payment failed, so reuse the same booking and try again
                bookingId = existing.BookingId;
                bookingRef = existing.BookingRef;
                if (!await _db.Payments.AnyAsync(p => p.BookingId == bookingId && p.Status == "Pending"))
                {
                    _db.Payments.Add(new Payment { BookingId = bookingId, Amount = ev.Fee, Currency = ev.Currency });
                    await _db.SaveChangesAsync();
                }
            }

            amount = ev.Fee; // always from the database, never from the browser
            currency = ev.Currency;
            await tx.CommitAsync();
        }

        // After the commit, so the workshop row is not locked while we wait for the gateway
        var session = await _gateway.CreateCheckoutSessionAsync(bookingRef, amount, currency);
        if (!session.Success)
        {
            _log.LogWarning("Checkout for queue booking {BookingId} failed: {Error}", bookingId, session.Error);
            return new BookingResult(false, "The payment page is not available right now. Please try again.", bookingId);
        }
        return new BookingResult(true, "Please pay to get your queue number.", bookingId, session.CheckoutUrl);
    }

    // M5 calls this after a verified queue payment. False means the place is gone and M5 must refund.
    public async Task<bool> AddPaidToQueueAsync(int bookingId, DateTime paidAt)
    {
        var changed = await _db.Bookings
            .Where(b => b.BookingId == bookingId && b.Status == "Queued" && b.QueuedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(b => b.QueuedAt, paidAt));

        if (changed == 0)
        {
            // The same webhook sent twice is not an error, so it must not cause a refund
            return await _db.Bookings.AnyAsync(b => b.BookingId == bookingId && b.QueuedAt == paidAt
                && (b.Status == "Queued" || b.Status == "Confirmed"));
        }

        var booking = await _db.Bookings.AsNoTracking().FirstAsync(b => b.BookingId == bookingId);
        var position = await GetQueuePositionAsync(bookingId, booking.ParticipantId);
        if (position != null)
            await _notifications.CreateAsync(booking.ParticipantId, bookingId, "Queue",
                $"Payment received. Your queue number is {position}.");

        // A seat may have become free while this person was paying
        await PromoteAsync(booking.EventId);
        return true;
    }

    // SDD 3.2.3 LeaveQueue
    public async Task<BookingResult> LeaveQueueAsync(int bookingId, int participantId)
    {
        var booking = await _db.Bookings.AsNoTracking()
            .FirstOrDefaultAsync(b => b.BookingId == bookingId && b.ParticipantId == participantId);
        if (booking == null) return new BookingResult(false, "Booking not found.");

        // Each update only works if the booking is still in that state,
        // so leaving and being promoted at the same moment cannot both happen
        var leftPaid = await _db.Bookings
            .Where(b => b.BookingId == bookingId && b.Status == "Queued" && b.QueuedAt != null)
            .ExecuteUpdateAsync(s => s.SetProperty(b => b.Status, "LeftQueue"));
        if (leftPaid == 1)
        {
            await RefundAsync(bookingId, "LeftQueue");
            await _notifications.CreateAsync(participantId, bookingId, "Queue",
                "You left the queue. A full refund has been requested.");
            await NotifyQueuePositionsAsync(booking.EventId);
            return new BookingResult(true, "You left the queue. A full refund has been requested.", bookingId);
        }

        var leftUnpaid = await _db.Bookings
            .Where(b => b.BookingId == bookingId && b.Status == "Queued" && b.QueuedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(b => b.Status, "Expired"));
        if (leftUnpaid == 1)
        {
            await ExpirePendingPaymentsAsync(new List<int> { bookingId });
            return new BookingResult(true, "You left the queue. No payment was taken.", bookingId);
        }

        return new BookingResult(false, "This booking is not in the queue.", bookingId);
    }

    // Gives free seats to the people at the front of the queue, in order. No second payment.
    // Returns how many people got a seat.
    public async Task<int> PromoteAsync(int eventId)
    {
        var promoted = new List<Booking>();
        string title;

        await using (var tx = await _db.Database.BeginTransactionAsync())
        {
            await LockEventRowAsync(eventId);

            var ev = await _db.Events.AsNoTracking().Include(e => e.Bookings)
                .FirstOrDefaultAsync(e => e.EventId == eventId);
            if (ev == null || !ev.IsRegistrationOpen()) return 0;
            title = ev.Title;

            var freeSeats = ev.CalculateAvailableSeats();
            if (freeSeats == 0) return 0;

            var now = DateTime.UtcNow;
            var firstInLine = await PaidQueue(eventId).AsNoTracking().Take(freeSeats).ToListAsync();
            foreach (var booking in firstInLine)
            {
                var changed = await _db.Bookings
                    .Where(b => b.BookingId == booking.BookingId && b.Status == "Queued")
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(b => b.Status, "Confirmed")
                        .SetProperty(b => b.ConfirmedAt, now));
                if (changed == 1) promoted.Add(booking);
            }
            await tx.CommitAsync();
        }

        foreach (var booking in promoted)
            await _notifications.CreateAsync(booking.ParticipantId, booking.BookingId, "Booking",
                $"A seat is free. Your booking for \"{title}\" is now confirmed.");
        if (promoted.Count > 0) await NotifyQueuePositionsAsync(eventId);

        return promoted.Count;
    }

    // Used by RegistrationCloseJob. Paid people become Unplaced with a refund, unpaid become Expired.
    public async Task<int> CloseQueueForEventAsync(int eventId)
    {
        List<Booking> paid;
        string title;

        await using (var tx = await _db.Database.BeginTransactionAsync())
        {
            await LockEventRowAsync(eventId);

            var ev = await _db.Events.AsNoTracking().FirstOrDefaultAsync(e => e.EventId == eventId);
            if (ev == null) return 0;
            title = ev.Title;

            // Unpaid first: if one of them pays right now, it is either expired here (M5 refunds) or in the paid list below
            var unpaidIds = await _db.Bookings
                .Where(b => b.EventId == eventId && b.Status == "Queued" && b.QueuedAt == null)
                .Select(b => b.BookingId).ToListAsync();
            await _db.Bookings
                .Where(b => unpaidIds.Contains(b.BookingId) && b.Status == "Queued" && b.QueuedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(b => b.Status, "Expired"));
            await ExpirePendingPaymentsAsync(unpaidIds);

            paid = new List<Booking>();
            foreach (var booking in await PaidQueue(eventId).AsNoTracking().ToListAsync())
            {
                var changed = await _db.Bookings
                    .Where(b => b.BookingId == booking.BookingId && b.Status == "Queued")
                    .ExecuteUpdateAsync(s => s.SetProperty(b => b.Status, "Unplaced"));
                if (changed == 1) paid.Add(booking);
            }
            await tx.CommitAsync();
        }

        foreach (var booking in paid)
        {
            await RefundAsync(booking.BookingId, "Unplaced");
            await _notifications.CreateAsync(booking.ParticipantId, booking.BookingId, "Queue",
                $"Registration for \"{title}\" has closed and no seat became free. A full refund has been requested.");
        }
        return paid.Count;
    }

    // One failed refund must not stop the refunds of the other people
    private async Task RefundAsync(int bookingId, string reason)
    {
        try
        {
            await _refunds.RefundBookingAsync(bookingId, reason);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Refund failed for booking {BookingId}, reason {Reason}. Retry required.", bookingId, reason);
        }
    }

    // Only for bookings that are already Expired
    private Task<int> ExpirePendingPaymentsAsync(List<int> bookingIds) =>
        _db.Payments
            .Where(p => bookingIds.Contains(p.BookingId) && p.Status == "Pending" && p.Booking!.Status == "Expired")
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.Status, "Expired"));

    private async Task NotifyQueuePositionsAsync(int eventId)
    {
        var queue = await PaidQueue(eventId).AsNoTracking().ToListAsync();
        for (var i = 0; i < queue.Count; i++)
            await _notifications.CreateAsync(queue[i].ParticipantId, queue[i].BookingId, "Queue",
                $"The queue has moved. Your queue number is now {i + 1}.");
    }

    // Makes other requests for the same workshop wait until this transaction ends (Step 5)
    private async Task LockEventRowAsync(int eventId)
    {
        if (_db.Database.IsSqlServer())
            await _db.Database.ExecuteSqlAsync(
                $"SELECT EventId FROM Events WITH (UPDLOCK, ROWLOCK) WHERE EventId = {eventId}");
    }
}
