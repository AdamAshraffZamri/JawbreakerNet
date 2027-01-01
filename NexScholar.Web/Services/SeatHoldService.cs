using Microsoft.EntityFrameworkCore;
using NexScholar.Web.Data;
using NexScholar.Web.Models;

namespace NexScholar.Web.Services;

// UC005: the 10-minute seat hold of a paid workshop
public class SeatHoldService
{
    private readonly AppDbContext _db;
    private readonly QueueService _queue;
    private readonly NotificationService _notifications;
    private readonly int _holdMinutes;

    public SeatHoldService(AppDbContext db, QueueService queue, NotificationService notifications, IConfiguration config)
    {
        _db = db;
        _queue = queue;
        _notifications = notifications;
        _holdMinutes = config.GetValue("M3:HoldMinutes", 10); // 10 if the setting is missing
    }

    // Adds an Active hold to a new booking. RegisterAsync saves it together with the booking.
    public SeatHold CreateHold(Booking booking)
    {
        var now = DateTime.UtcNow;
        var hold = new SeatHold
        {
            HeldAt = now,
            ExpiresAt = now.AddMinutes(_holdMinutes),
            Status = "Active"
        };
        booking.SeatHolds.Add(hold);
        return hold;
    }

    // M5 calls this after a verified successful payment.
    // Returns "Confirmed", "AlreadyConfirmed" (same webhook sent twice, do nothing)
    // or "TooLate" (M5 must refund with reason LatePayment).
    public async Task<string> ConfirmPaidHoldAsync(int bookingId)
    {
        await using (var tx = await _db.Database.BeginTransactionAsync())
        {
            var now = DateTime.UtcNow;

            // The expiry job may try to end this hold at the same second.
            // WHERE Status = 'Active' lets only one of the two change the row.
            var holdChanged = await _db.SeatHolds
                .Where(h => h.BookingId == bookingId && h.Status == "Active" && h.ExpiresAt > now)
                .ExecuteUpdateAsync(s => s.SetProperty(h => h.Status, "Converted"));
            if (holdChanged == 0)
            {
                var already = await _db.Bookings.AnyAsync(b => b.BookingId == bookingId && b.Status == "Confirmed");
                return already ? "AlreadyConfirmed" : "TooLate";
            }

            // Not Held any more, for example the organiser cancelled the workshop.
            // Leaving without a commit also undoes the hold change above.
            var bookingChanged = await _db.Bookings
                .Where(b => b.BookingId == bookingId && b.Status == "Held")
                .ExecuteUpdateAsync(s => s
                    .SetProperty(b => b.Status, "Confirmed")
                    .SetProperty(b => b.ConfirmedAt, now));
            if (bookingChanged == 0) return "TooLate";

            await tx.CommitAsync();
        }

        var booking = await _db.Bookings.AsNoTracking().Include(b => b.Event).FirstAsync(b => b.BookingId == bookingId);
        await _notifications.CreateAsync(booking.ParticipantId, bookingId, "Booking",
            $"Payment received. Your booking for \"{booking.Event?.Title}\" is confirmed.");
        return "Confirmed";
    }

    // Ends a hold and gives the seat to the queue. endStatus is "Expired" or "Cancelled".
    // Called by SeatHoldExpiryJob, by M5 (declined or failed) and by Pay Now when the gateway is down.
    // Returns false if the hold was already ended or paid.
    public async Task<bool> ReleaseHoldAsync(int bookingId, string message, string endStatus = "Expired")
    {
        int bookingChanged;

        await using (var tx = await _db.Database.BeginTransactionAsync())
        {
            var holdChanged = await _db.SeatHolds
                .Where(h => h.BookingId == bookingId && h.Status == "Active")
                .ExecuteUpdateAsync(s => s.SetProperty(h => h.Status, endStatus));
            if (holdChanged == 0) return false;

            // Only a Held booking changes, so a booking cancelled by the organiser stays Cancelled
            bookingChanged = await _db.Bookings
                .Where(b => b.BookingId == bookingId && b.Status == "Held")
                .ExecuteUpdateAsync(s => s.SetProperty(b => b.Status, endStatus));

            await _db.Payments
                .Where(p => p.BookingId == bookingId && p.Status == "Pending")
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.Status, "Expired"));

            await tx.CommitAsync();
        }

        if (bookingChanged == 1)
        {
            var booking = await _db.Bookings.AsNoTracking().FirstAsync(b => b.BookingId == bookingId);
            await _notifications.CreateAsync(booking.ParticipantId, bookingId, "Booking", message);
            await _queue.PromoteAsync(booking.EventId);
        }
        return true;
    }
}
