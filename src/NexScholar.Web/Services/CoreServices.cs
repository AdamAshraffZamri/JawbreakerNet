using NexScholar.Web.Data;
using NexScholar.Web.Infrastructure;
using NexScholar.Web.Models;

namespace NexScholar.Web.Services;

/// <summary>M1-F6: in-app notification centre.</summary>
public class NotificationService(MockDataStore store)
{
    public void Send(int userId, NotificationType type, string message, int? bookingId = null)
    {
        lock (store.Gate)
        {
            store.Notifications.Add(new Notification
            {
                NotificationId = store.NextId("Notifications"),
                UserId = userId,
                BookingId = bookingId,
                Type = type,
                Message = message,
                CreatedAt = Clock.Now,
            });
        }
    }

    public void SendToRole(string role, NotificationType type, string message)
    {
        lock (store.Gate)
        {
            var roleId = store.RoleId(role);
            foreach (var u in store.Users.Where(u => u.RoleId == roleId && u.Status == UserStatus.Active).ToList())
                Send(u.UserId, type, message);
        }
    }

    public List<Notification> For(int userId)
    {
        lock (store.Gate)
            return store.Notifications.Where(n => n.UserId == userId)
                .OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.NotificationId).ToList();
    }

    public int UnreadCount(int userId)
    {
        lock (store.Gate) return store.Notifications.Count(n => n.UserId == userId && !n.IsRead);
    }

    public void MarkRead(int userId, int notificationId)
    {
        lock (store.Gate)
        {
            var n = store.Notifications.FirstOrDefault(x => x.NotificationId == notificationId && x.UserId == userId);
            if (n != null) n.IsRead = true;
        }
    }

    public void MarkAllRead(int userId)
    {
        lock (store.Gate)
            foreach (var n in store.Notifications.Where(x => x.UserId == userId)) n.IsRead = true;
    }
}

/// <summary>
/// M3 core seat rules shared by booking, webhook, sweep and event services:
/// confirming, releasing holds and FIFO promotion (M3-F4, F5, F8).
/// </summary>
public class SeatService(MockDataStore store, NotificationService notify)
{
    public void Confirm(Booking booking, string message)
    {
        lock (store.Gate)
        {
            booking.Status = BookingStatus.Confirmed;
            booking.ConfirmedAt = Clock.Now;
            booking.QrToken ??= Codes.Random();
            var hold = store.ActiveHold(booking.BookingId);
            if (hold != null) hold.Status = HoldStatus.Converted;
            notify.Send(booking.ParticipantId, NotificationType.Booking, message, booking.BookingId);
        }
    }

    /// <summary>Ends a hold at once (expiry or failed payment) and gives the seat to the queue.</summary>
    public void ReleaseHold(Booking booking, string message)
    {
        lock (store.Gate)
        {
            var hold = store.ActiveHold(booking.BookingId);
            if (hold != null) hold.Status = HoldStatus.Expired;
            booking.Status = BookingStatus.Expired;
            notify.Send(booking.ParticipantId, NotificationType.Booking, message, booking.BookingId);
            Promote(booking.EventId);
        }
    }

    /// <summary>
    /// M3-F8: while seats are free and registration is open, confirm the first person
    /// in the queue. They already paid when joining, so no second payment is asked.
    /// </summary>
    public int Promote(int eventId)
    {
        lock (store.Gate)
        {
            var ev = store.Event(eventId);
            if (ev == null || ev.Status != EventStatus.Published) return 0;

            int promoted = 0;
            while (store.AvailableSeats(ev) > 0)
            {
                var first = store.Queue(eventId).FirstOrDefault();
                if (first == null) break;
                Confirm(first, $"A seat opened up in \"{ev.Title}\". You were first in the queue, so your booking is now confirmed. No further payment is needed.");
                promoted++;
            }

            if (promoted > 0)
            {
                var queue = store.Queue(eventId);
                for (int i = 0; i < queue.Count; i++)
                    notify.Send(queue[i].ParticipantId, NotificationType.Queue,
                        $"The queue for \"{ev.Title}\" moved. You are now number {i + 1}.", queue[i].BookingId);
            }
            return promoted;
        }
    }
}

/// <summary>M5-F7, F8: automatic full refunds through the gateway refund API.</summary>
public class RefundService(MockDataStore store, NotificationService notify, MockGatewayService gateway)
{
    public Refund? Create(Payment payment, RefundReason reason)
    {
        lock (store.Gate)
        {
            // Once per payment: never refund a payment twice.
            if (payment.Status != PaymentStatus.Succeeded) return null;
            if (store.Refunds.Any(r => r.PaymentId == payment.PaymentId && r.Status != RefundStatus.Failed)) return null;

            var refund = new Refund
            {
                RefundId = store.NextId("Refunds"),
                PaymentId = payment.PaymentId,
                Amount = payment.Amount,
                Reason = reason,
                Status = RefundStatus.Pending,
                RequestedAt = Clock.Now,
            };
            store.Refunds.Add(refund);
            Send(refund, payment);
            return refund;
        }
    }

    /// <summary>Administrator retries a failed refund.</summary>
    public bool Retry(int refundId)
    {
        lock (store.Gate)
        {
            var refund = store.Refunds.FirstOrDefault(r => r.RefundId == refundId);
            if (refund == null || refund.Status != RefundStatus.Failed) return false;
            var payment = store.Payments.First(p => p.PaymentId == refund.PaymentId);
            refund.Status = RefundStatus.Pending;
            Send(refund, payment);
            return refund.Status == RefundStatus.Completed;
        }
    }

    private void Send(Refund refund, Payment payment)
    {
        // The gateway answers and then posts a signed refund notification, which
        // WebhookService uses to mark the refund Completed (UC008 Alt flow 4).
        var gatewayRefund = gateway.RequestRefund(payment.GatewayTxnId!, refund.Amount, payment.Currency, refund.Reason.ToString());
        if (gatewayRefund == null)
        {
            refund.Status = RefundStatus.Failed;
            var booking = store.Booking(payment.BookingId)!;
            notify.SendToRole(RoleNames.Administrator, NotificationType.Refund,
                $"Refund #{refund.RefundId} for booking {booking.BookingRef} failed at the payment gateway. Retry it on the Refunds page.");
            return;
        }
        refund.GatewayRefundId = gatewayRefund.GatewayRefundId;
        gateway.SendRefundNotification(gatewayRefund);
    }
}
