namespace NexScholar.Web.Models;

// Mirrors SDD 4.2 Database 2 (NexScholarPaymentGatewayDB). In the real system these
// belong to the separate NexScholar.PaymentGateway service.

public enum SessionStatus { Open, Completed, Expired }
public enum CardOutcome { Succeeded, Declined, Failed }

public class PaymentSession
{
    public string SessionId { get; set; } = "";
    public string BookingRef { get; set; } = "";
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "MYR";
    public string CallbackUrl { get; set; } = "";
    public SessionStatus Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? ExpiresAt { get; set; }
    // "payment" or "queue": shown on the checkout page.
    public string Purpose { get; set; } = "payment";
}

public class GatewayTransaction
{
    public string GatewayTxnId { get; set; } = "";
    public string SessionId { get; set; } = "";
    public string CardLast4 { get; set; } = "";
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "MYR";
    public CardOutcome Outcome { get; set; }
    public string WebhookEventId { get; set; } = "";
    public DateTime ProcessedAt { get; set; }

    // Prototype: kept so the gateway can redeliver the exact same notification (M4-F6).
    public string LastPayload { get; set; } = "";
    public string LastSignature { get; set; } = "";
}

public class GatewayRefund
{
    public string GatewayRefundId { get; set; } = "";
    public string GatewayTxnId { get; set; } = "";
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "MYR";
    public string Reason { get; set; } = "";
    public RefundStatus Status { get; set; }
    public string WebhookEventId { get; set; } = "";
    public DateTime ProcessedAt { get; set; }
}
