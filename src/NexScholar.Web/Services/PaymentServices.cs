using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using NexScholar.Web.Data;
using NexScholar.Web.Infrastructure;
using NexScholar.Web.Models;

namespace NexScholar.Web.Services;

/// <summary>The JSON body the gateway signs and posts to /webhooks/gateway.</summary>
public class GatewayNotification
{
    public string Id { get; set; } = "";           // unique event ID (idempotency)
    public string Type { get; set; } = "";         // payment.succeeded | payment.declined | payment.failed | refund.completed
    public string BookingRef { get; set; } = "";
    public string? TxnId { get; set; }
    public string? RefundId { get; set; }
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}

public static class Signature
{
    public const string Header = "X-NexPay-Signature";
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static string Sign(string body, string secret)
    {
        var hash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(body));
        return "sha256=" + Convert.ToHexString(hash).ToLowerInvariant();
    }

    public static bool Verify(string body, string? signature, string secret) =>
        signature != null && CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(Sign(body, secret)), Encoding.UTF8.GetBytes(signature));
}

/// <summary>
/// M4: stand-in for the separate NexScholar.PaymentGateway service. It has its own
/// tables (PaymentSessions, GatewayTransactions, GatewayRefunds) and only talks to the
/// main app through signed notifications, exactly as the real service would.
/// </summary>
public class MockGatewayService(MockDataStore store, IOptions<NexScholarOptions> options, IServiceProvider services)
{
    public const string CardSuccess = "4242424242424242";
    public const string CardDeclined = "4000000000000002";
    public const string CardFailed = "4000000000009995";

    private string Secret => options.Value.WebhookSecret;
    private WebhookService Webhooks => services.GetRequiredService<WebhookService>();

    /// <summary>M4-F1. Returns null when the gateway is offline.</summary>
    public PaymentSession? CreateSession(string bookingRef, decimal amount, string currency, string purpose)
    {
        lock (store.Gate)
        {
            if (store.GatewayOffline) return null;
            var session = new PaymentSession
            {
                SessionId = "cs_" + Codes.Random(3, 4).Replace("-", "").ToLowerInvariant(),
                BookingRef = bookingRef,
                Amount = amount,
                Currency = currency,
                CallbackUrl = "/webhooks/gateway",
                Status = SessionStatus.Open,
                CreatedAt = Clock.Now,
                ExpiresAt = null, // SDD has the column but the SRS sets no length (plan gap 6)
                Purpose = purpose,
            };
            store.PaymentSessions.Add(session);
            return session;
        }
    }

    public PaymentSession? Session(string sessionId)
    {
        lock (store.Gate) return store.PaymentSessions.FirstOrDefault(s => s.SessionId == sessionId);
    }

    public GatewayTransaction? TransactionFor(string sessionId)
    {
        lock (store.Gate) return store.GatewayTransactions.LastOrDefault(t => t.SessionId == sessionId);
    }

    /// <summary>M4-F3, F4, F5: evaluate the test card, record the transaction and post the signed result.</summary>
    public (GatewayTransaction? Txn, string? Error) Pay(string sessionId, string cardNumber)
    {
        lock (store.Gate)
        {
            var session = Session(sessionId);
            if (session == null) return (null, "Checkout session not found.");
            if (session.Status != SessionStatus.Open) return (null, "This checkout session is already completed.");

            var digits = new string(cardNumber.Where(char.IsDigit).ToArray());
            CardOutcome outcome;
            if (digits == CardSuccess) outcome = CardOutcome.Succeeded;
            else if (digits == CardDeclined) outcome = CardOutcome.Declined;
            else if (digits == CardFailed) outcome = CardOutcome.Failed;
            else return (null, "Use one of the test cards listed on this page.");

            var txn = new GatewayTransaction
            {
                GatewayTxnId = "txn_" + Codes.Random(3, 4).Replace("-", "").ToLowerInvariant(),
                SessionId = session.SessionId,
                CardLast4 = digits[^4..],
                Amount = session.Amount,
                Currency = session.Currency,
                Outcome = outcome,
                WebhookEventId = NewEventId(),
                ProcessedAt = Clock.Now,
            };
            session.Status = SessionStatus.Completed;

            var note = new GatewayNotification
            {
                Id = txn.WebhookEventId,
                Type = outcome switch
                {
                    CardOutcome.Succeeded => "payment.succeeded",
                    CardOutcome.Declined => "payment.declined",
                    _ => "payment.failed",
                },
                BookingRef = session.BookingRef,
                TxnId = txn.GatewayTxnId,
                Amount = session.Amount,
                Currency = session.Currency,
                CreatedAt = txn.ProcessedAt,
            };
            txn.LastPayload = JsonSerializer.Serialize(note, Signature.Json);
            txn.LastSignature = Signature.Sign(txn.LastPayload, Secret);
            store.GatewayTransactions.Add(txn);
            store.LastPaymentTxnId = txn.GatewayTxnId;

            Webhooks.Receive(txn.LastPayload, txn.LastSignature);
            return (txn, null);
        }
    }

    /// <summary>M4-F6: send the same notification again (same event ID).</summary>
    public WebhookEvent? Redeliver(string txnId)
    {
        lock (store.Gate)
        {
            var txn = store.GatewayTransactions.FirstOrDefault(t => t.GatewayTxnId == txnId);
            return txn == null ? null : Webhooks.Receive(txn.LastPayload, txn.LastSignature);
        }
    }

    /// <summary>M4-F8: change the amount after signing, so the signature no longer matches.</summary>
    public WebhookEvent? SendTampered(string txnId, decimal fakeAmount)
    {
        lock (store.Gate)
        {
            var txn = store.GatewayTransactions.FirstOrDefault(t => t.GatewayTxnId == txnId);
            if (txn == null) return null;
            var note = JsonSerializer.Deserialize<GatewayNotification>(txn.LastPayload, Signature.Json)!;
            note.Id = NewEventId();
            var signedBody = JsonSerializer.Serialize(note, Signature.Json);
            var signature = Signature.Sign(signedBody, Secret);
            note.Amount = fakeAmount; // tampered in transit
            var tamperedBody = JsonSerializer.Serialize(note, Signature.Json);
            return Webhooks.Receive(tamperedBody, signature);
        }
    }

    /// <summary>M4-F7: refund API. Returns null when the gateway cannot process it.</summary>
    public GatewayRefund? RequestRefund(string txnId, decimal amount, string currency, string reason)
    {
        lock (store.Gate)
        {
            if (store.GatewayOffline || store.GatewayRefundsFail) return null;
            var refund = new GatewayRefund
            {
                GatewayRefundId = "rf_" + Codes.Random(3, 4).Replace("-", "").ToLowerInvariant(),
                GatewayTxnId = txnId,
                Amount = amount,
                Currency = currency,
                Reason = reason,
                Status = RefundStatus.Completed,
                WebhookEventId = NewEventId(),
                ProcessedAt = Clock.Now,
            };
            store.GatewayRefunds.Add(refund);
            return refund;
        }
    }

    public void SendRefundNotification(GatewayRefund refund)
    {
        lock (store.Gate)
        {
            var session = store.GatewayTransactions.Where(t => t.GatewayTxnId == refund.GatewayTxnId)
                .Select(t => Session(t.SessionId)).FirstOrDefault();
            var note = new GatewayNotification
            {
                Id = refund.WebhookEventId,
                Type = "refund.completed",
                BookingRef = session?.BookingRef ?? "",
                TxnId = refund.GatewayTxnId,
                RefundId = refund.GatewayRefundId,
                Amount = refund.Amount,
                Currency = refund.Currency,
                CreatedAt = refund.ProcessedAt,
            };
            var body = JsonSerializer.Serialize(note, Signature.Json);
            Webhooks.Receive(body, Signature.Sign(body, Secret));
        }
    }

    private static string NewEventId() => "evt_" + Codes.Random(3, 4).Replace("-", "").ToLowerInvariant();
}

/// <summary>
/// M5: the only place a payment can confirm a booking. Checks signature, amount,
/// currency, booking reference and duplicates, then logs Accepted, Duplicate or Rejected.
/// </summary>
public class WebhookService(
    MockDataStore store, IOptions<NexScholarOptions> options, NotificationService notify,
    SeatService seats, IServiceProvider services)
{
    private RefundService Refunds => services.GetRequiredService<RefundService>();

    public WebhookEvent Receive(string rawBody, string? signature)
    {
        lock (store.Gate)
        {
            var log = new WebhookEvent
            {
                WebhookEventId = store.NextId("WebhookEvents"),
                RawPayload = rawBody,
                ReceivedAt = Clock.Now,
            };
            store.WebhookEvents.Add(log);

            GatewayNotification? note = null;
            try { note = JsonSerializer.Deserialize<GatewayNotification>(rawBody, Signature.Json); } catch (JsonException) { }
            log.GatewayEventId = note?.Id ?? "(unreadable)";
            log.EventType = note?.Type ?? "(unknown)";
            log.SignatureValid = Signature.Verify(rawBody, signature, options.Value.WebhookSecret);

            if (note == null || string.IsNullOrEmpty(note.Id)) return Reject(log, "Payload could not be read.");

            // M5-F4: a repeat of an accepted event is acknowledged and changes nothing.
            if (store.WebhookEvents.Any(w => w != log && w.GatewayEventId == note.Id && w.Outcome == WebhookOutcome.Accepted))
            {
                log.Outcome = WebhookOutcome.Duplicate;
                log.PaymentId = store.WebhookEvents.First(w => w.GatewayEventId == note.Id && w.Outcome == WebhookOutcome.Accepted).PaymentId;
                return log;
            }

            if (!log.SignatureValid) return Reject(log, "Signature does not match the payload.");

            var booking = store.Bookings.FirstOrDefault(b => b.BookingRef == note.BookingRef);
            if (booking == null) return Reject(log, $"Unknown booking reference \"{note.BookingRef}\".");

            return note.Type.StartsWith("refund.") ? HandleRefund(log, note) : HandlePayment(log, note, booking);
        }
    }

    private WebhookEvent HandlePayment(WebhookEvent log, GatewayNotification note, Booking booking)
    {
        var payment = store.PaymentFor(booking.BookingId);
        if (payment == null) return Reject(log, "No payment session exists for this booking.");
        log.PaymentId = payment.PaymentId;

        if (note.Amount != payment.Amount) return Reject(log, $"Amount {note.Amount:0.00} does not match the expected {payment.Amount:0.00}.");
        if (!string.Equals(note.Currency, payment.Currency, StringComparison.OrdinalIgnoreCase))
            return Reject(log, $"Currency {note.Currency} does not match {payment.Currency}.");
        if (payment.GatewayTxnId != null && payment.GatewayTxnId != note.TxnId)
            return Reject(log, "This payment already has a different gateway transaction.");

        var ev = store.Event(booking.EventId)!;
        log.Outcome = WebhookOutcome.Accepted;

        if (note.Type == "payment.succeeded")
        {
            payment.Status = PaymentStatus.Succeeded;
            payment.GatewayTxnId = note.TxnId;
            payment.PaidAt = Clock.Now;

            var hold = store.ActiveHold(booking.BookingId);
            if (booking.Status == BookingStatus.Held && hold != null && hold.ExpiresAt > Clock.Now)
            {
                seats.Confirm(booking, $"Payment received. Your seat for \"{ev.Title}\" is confirmed. Your QR ticket is ready.");
            }
            else if (booking.IsAwaitingQueuePayment && ev.Status == EventStatus.Published)
            {
                booking.QueuedAt = Clock.Now;
                var number = store.QueueNumber(booking);
                notify.Send(booking.ParticipantId, NotificationType.Queue,
                    $"Payment received. You are number {number} in the queue for \"{ev.Title}\".", booking.BookingId);
                seats.Promote(ev.EventId); // a seat may have opened while paying
            }
            else
            {
                // M5-F6: paid after the hold ended (or booking no longer live): never confirm, refund in full.
                if (booking.IsAwaitingQueuePayment) booking.Status = BookingStatus.Expired;
                notify.Send(booking.ParticipantId, NotificationType.Refund,
                    $"Your payment for \"{ev.Title}\" arrived after your seat hold ended, so the booking was not confirmed. A full refund has been started.", booking.BookingId);
                Refunds.Create(payment, RefundReason.LatePayment);
            }
        }
        else
        {
            var declined = note.Type == "payment.declined";
            payment.Status = declined ? PaymentStatus.Declined : PaymentStatus.Failed;
            payment.GatewayTxnId = note.TxnId;
            var word = declined ? "declined" : "failed";

            if (booking.Status == BookingStatus.Held)
            {
                // UC005 Alt flow 2: hold ends at once, seat goes to the queue, no retry on this hold.
                seats.ReleaseHold(booking, $"Your payment for \"{ev.Title}\" was {word}. The seat hold has ended and the seat was released.");
            }
            else if (booking.IsAwaitingQueuePayment)
            {
                // UC006 Alt flow 2: not added to the queue, may try again.
                booking.Status = BookingStatus.Expired;
                notify.Send(booking.ParticipantId, NotificationType.Queue,
                    $"Your payment to join the queue for \"{ev.Title}\" was {word}. You were not added to the queue. You can try again while the workshop is full.", booking.BookingId);
            }
        }
        return log;
    }

    private WebhookEvent HandleRefund(WebhookEvent log, GatewayNotification note)
    {
        var refund = store.Refunds.FirstOrDefault(r => r.GatewayRefundId == note.RefundId);
        if (refund == null) return Reject(log, $"Unknown refund reference \"{note.RefundId}\".");
        var payment = store.Payments.First(p => p.PaymentId == refund.PaymentId);
        log.PaymentId = payment.PaymentId;
        if (note.Amount != refund.Amount) return Reject(log, "Refund amount does not match.");

        log.Outcome = WebhookOutcome.Accepted;
        refund.Status = RefundStatus.Completed;
        refund.CompletedAt = Clock.Now;
        payment.Status = PaymentStatus.Refunded;

        var booking = store.Booking(payment.BookingId)!;
        var ev = store.Event(booking.EventId)!;
        notify.Send(booking.ParticipantId, NotificationType.Refund,
            $"Your refund of {Format.Money(refund.Amount)} for \"{ev.Title}\" is completed ({Describe(refund.Reason)}).", booking.BookingId);
        return log;
    }

    private static WebhookEvent Reject(WebhookEvent log, string reason)
    {
        log.Outcome = WebhookOutcome.Rejected;
        log.RejectionReason = reason;
        return log;
    }

    public static string Describe(RefundReason reason) => reason switch
    {
        RefundReason.LeftQueue => "you left the queue",
        RefundReason.RegistrationClosed => "registration closed before a seat opened",
        RefundReason.EventCancelled => "the workshop was cancelled",
        RefundReason.LatePayment => "payment arrived after the hold ended",
        _ => reason.ToString(),
    };
}
