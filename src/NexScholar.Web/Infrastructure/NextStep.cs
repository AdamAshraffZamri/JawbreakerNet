using NexScholar.Web.Data;
using NexScholar.Web.Models;

namespace NexScholar.Web.Infrastructure;

/// <summary>M3-F11: the next thing a participant should do with a booking, in plain words.</summary>
public static class NextStep
{
    public static (string Text, string Css) For(Booking b, MockDataStore store)
    {
        var ev = store.Event(b.EventId)!;
        switch (b.Status)
        {
            case BookingStatus.Held:
                var hold = store.ActiveHold(b.BookingId);
                return hold == null ? ("Hold ended", "secondary")
                    : ($"Pay before {Format.Time(hold.ExpiresAt)} to keep your seat", "warning");
            case BookingStatus.Queued:
                return b.IsAwaitingQueuePayment
                    ? ("Finish paying to join the queue", "warning")
                    : ($"Wait: you are number {store.QueueNumber(b)} in the queue", "info");
            case BookingStatus.Confirmed:
                if (ev.Status == EventStatus.Cancelled) return ("Workshop cancelled", "danger");
                var attended = store.AttendanceFor(b.BookingId) != null;
                if (!attended)
                    return ev.Status == EventStatus.Completed ? ("Check-in was not recorded", "secondary") : ("Show your QR ticket at check-in", "primary");
                if (store.FeedbackFor(b.BookingId) == null) return ("Give feedback to unlock your certificate", "primary");
                return ("Download your certificate", "success");
            case BookingStatus.Expired:
                var lateRefund = store.RefundsFor(b.BookingId).FirstOrDefault();
                return lateRefund != null ? ($"Refund {lateRefund.Status.ToString().ToLower()}", "secondary") : ("No action needed", "secondary");
            default:
                var refund = store.RefundsFor(b.BookingId).FirstOrDefault();
                return refund != null ? ($"Refund {refund.Status.ToString().ToLower()}", refund.Status == RefundStatus.Completed ? "success" : "warning")
                    : ("No action needed", "secondary");
        }
    }
}
