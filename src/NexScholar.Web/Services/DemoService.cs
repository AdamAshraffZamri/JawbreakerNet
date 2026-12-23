using NexScholar.Web.Data;
using NexScholar.Web.Infrastructure;
using NexScholar.Web.Models;

namespace NexScholar.Web.Services;

public record DemoStatus(Event Event, int Confirmed, int Held, int QueueLength, decimal Received, decimal Refunded,
    Booking? HolderBooking, bool GatewayOffline, bool RefundsFail, string? LastTxnId)
{
    public decimal Net => Received - Refunded;
}

/// <summary>Runs the brief's scenario on the Research Writing Masterclass, step by step.</summary>
public class DemoService(MockDataStore store, DemoSeeder seeder, SweepService sweep, EventService events,
    MockGatewayService gateway, ReportService reports)
{
    public void Reset() => seeder.Seed();

    public DemoStatus Status()
    {
        lock (store.Gate)
        {
            var ev = store.Event(DemoSeeder.MasterclassId)!;
            var (received, refunded, _) = reports.Money(ev.EventId);
            return new DemoStatus(ev, store.ConfirmedCount(ev.EventId), store.HeldCount(ev.EventId), store.Queue(ev.EventId).Count,
                received, refunded, HolderBooking(), store.GatewayOffline, store.GatewayRefundsFail, store.LastPaymentTxnId);
        }
    }

    private Booking? HolderBooking()
    {
        var holder = store.Users.FirstOrDefault(u => u.Email == DemoSeeder.DemoParticipantEmail);
        return holder == null ? null : store.Bookings.Where(b => b.EventId == DemoSeeder.MasterclassId && b.ParticipantId == holder.UserId)
            .OrderBy(b => b.BookingId).FirstOrDefault();
    }

    public string ExpireHold()
    {
        lock (store.Gate)
        {
            var b = HolderBooking();
            var hold = b == null ? null : store.ActiveHold(b.BookingId);
            if (hold == null) return "There is no active seat hold to expire.";
            hold.ExpiresAt = Clock.Now.AddSeconds(-1);
            sweep.Run();
            return "The 10-minute hold was ended. The seat went to queue number 1, and the others moved up.";
        }
    }

    public string PayLate()
    {
        lock (store.Gate)
        {
            var b = HolderBooking();
            var payment = b == null ? null : store.PaymentFor(b.BookingId);
            if (payment?.SessionId == null) return "No checkout session found for the holder.";
            if (b!.Status == BookingStatus.Held) return "The hold is still active. End the hold first (step 1) to show a late payment.";
            var (txn, error) = gateway.Pay(payment.SessionId, MockGatewayService.CardSuccess);
            return error ?? $"The holder paid with the success test card after the hold ended ({txn!.GatewayTxnId}). The booking stays Expired and a LatePayment refund was made.";
        }
    }

    public string SendTampered()
    {
        lock (store.Gate)
        {
            if (store.LastPaymentTxnId == null) return "No payment notification has been sent yet. Make a payment first.";
            var log = gateway.SendTampered(store.LastPaymentTxnId, 5.00m);
            return $"Sent a copy with the amount changed to RM5.00. Result: {log?.Outcome} ({log?.RejectionReason}).";
        }
    }

    public string Resend()
    {
        lock (store.Gate)
        {
            if (store.LastPaymentTxnId == null) return "No payment notification has been sent yet. Make a payment first.";
            var log = gateway.Redeliver(store.LastPaymentTxnId);
            return $"The gateway sent the same notification again. Result: {log?.Outcome}. No second payment was recorded.";
        }
    }

    public string CloseRegistration()
    {
        lock (store.Gate)
        {
            var ev = store.Event(DemoSeeder.MasterclassId)!;
            if (ev.Status != EventStatus.Published) return "Registration is already closed.";
            var n = events.CloseRegistration(ev, automatic: false);
            return $"Registration closed. {n} people still in the queue were marked Unplaced and refunded in full.";
        }
    }

    public void SetGatewayOffline(bool value) { lock (store.Gate) store.GatewayOffline = value; }
    public void SetRefundsFail(bool value) { lock (store.Gate) store.GatewayRefundsFail = value; }
}
