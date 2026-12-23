namespace NexScholar.Web.Models;

// Entities mirror the SDD 4.2 data dictionary (NexScholarDB) so an EF Core DbContext
// can replace MockDataStore later. Status columns are enums here; they map to NVARCHAR.

public static class RoleNames
{
    public const string Administrator = "Administrator";
    public const string Organiser = "Organiser";
    public const string Trainer = "Trainer";
    public const string Participant = "Participant";
    public static readonly string[] All = { Administrator, Organiser, Trainer, Participant };
}

public enum UserStatus { Active, Inactive }
public enum NotificationType { Booking, Queue, Refund, Reminder, Cancellation }
public enum EventStatus { Draft, Published, Closed, Cancelled, Completed }
public enum DeliveryMode { Physical, Online, Hybrid }
public enum BookingStatus { Held, Queued, Confirmed, Expired, Cancelled, LeftQueue, Unplaced }
public enum HoldStatus { Active, Converted, Expired, Cancelled }
public enum PaymentStatus { Pending, Succeeded, Declined, Failed, Expired, Refunded }
public enum WebhookOutcome { Accepted, Duplicate, Rejected }
public enum RefundReason { LeftQueue, RegistrationClosed, EventCancelled, LatePayment }
public enum RefundStatus { Pending, Completed, Failed }

public class Role
{
    public int RoleId { get; set; }
    public string RoleName { get; set; } = "";
}

public class User
{
    public int UserId { get; set; }
    public int RoleId { get; set; }
    public string FullName { get; set; } = "";
    public string Email { get; set; } = "";
    public string? Phone { get; set; }
    public string PasswordHash { get; set; } = "";
    public UserStatus Status { get; set; } = UserStatus.Active;
    public DateTime CreatedAt { get; set; }
}

public class Notification
{
    public int NotificationId { get; set; }
    public int UserId { get; set; }
    public int? BookingId { get; set; }
    public NotificationType Type { get; set; }
    public string Message { get; set; } = "";
    public bool IsRead { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class Event
{
    public int EventId { get; set; }
    public int OrganiserId { get; set; }
    public int? TrainerId { get; set; }
    public string Title { get; set; } = "";
    public string? Description { get; set; }
    public DateOnly EventDate { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public DeliveryMode DeliveryMode { get; set; }
    public string? Venue { get; set; }
    public string? MeetingUrl { get; set; }
    public decimal Fee { get; set; }
    public string Currency { get; set; } = "MYR";
    public int Capacity { get; set; }
    public DateTime RegistrationDeadline { get; set; }
    public EventStatus Status { get; set; }
    public DateTime CreatedAt { get; set; }

    // Not in the SDD: UC003 Alt flow 3 asks for a reason when cancelling (see plan gaps).
    public string? CancellationReason { get; set; }

    public bool IsFree => Fee == 0;
    public DateTime StartsAt => EventDate.ToDateTime(StartTime);
    public DateTime EndsAt => EventDate.ToDateTime(EndTime);
}

public class Booking
{
    public int BookingId { get; set; }
    public string BookingRef { get; set; } = "";
    public int EventId { get; set; }
    public int ParticipantId { get; set; }
    public BookingStatus Status { get; set; }
    public DateTime? QueuedAt { get; set; }
    public string? QrToken { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? ConfirmedAt { get; set; }

    public bool IsActive => Status is BookingStatus.Held or BookingStatus.Queued or BookingStatus.Confirmed;
    // A queue booking whose payment has not been verified yet (plan gap 1).
    public bool IsAwaitingQueuePayment => Status == BookingStatus.Queued && QueuedAt == null;
    public bool IsInQueue => Status == BookingStatus.Queued && QueuedAt != null;
}

public class SeatHold
{
    public int HoldId { get; set; }
    public int BookingId { get; set; }
    public DateTime HeldAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public HoldStatus Status { get; set; }
}

public class Payment
{
    public int PaymentId { get; set; }
    public int BookingId { get; set; }
    public string? GatewayTxnId { get; set; }
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "MYR";
    public PaymentStatus Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? PaidAt { get; set; }

    // Prototype only: the gateway checkout session for this payment.
    public string? SessionId { get; set; }
}

public class WebhookEvent
{
    public int WebhookEventId { get; set; }
    public string GatewayEventId { get; set; } = "";
    public int? PaymentId { get; set; }
    public string EventType { get; set; } = "";
    public bool SignatureValid { get; set; }
    public WebhookOutcome Outcome { get; set; }
    public string? RejectionReason { get; set; }
    public string RawPayload { get; set; } = "";
    public DateTime ReceivedAt { get; set; }
}

public class Refund
{
    public int RefundId { get; set; }
    public int PaymentId { get; set; }
    public decimal Amount { get; set; }
    public RefundReason Reason { get; set; }
    public RefundStatus Status { get; set; }
    public string? GatewayRefundId { get; set; }
    public DateTime RequestedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
}

public class Material
{
    public int MaterialId { get; set; }
    public int EventId { get; set; }
    public int UploadedBy { get; set; }
    public string Title { get; set; } = "";
    public string? Description { get; set; }
    public string FilePath { get; set; } = "";
    public DateTime UploadedAt { get; set; }
}

public class Attendance
{
    public int AttendanceId { get; set; }
    public int BookingId { get; set; }
    public int ScannedBy { get; set; }
    public DateTime CheckedInAt { get; set; }
}

public class Feedback
{
    public int FeedbackId { get; set; }
    public int BookingId { get; set; }
    public int Rating { get; set; }
    public string? Comments { get; set; }
    public DateTime SubmittedAt { get; set; }
}

public class Certificate
{
    public int CertificateId { get; set; }
    public string CertificateCode { get; set; } = "";
    public int BookingId { get; set; }
    public DateTime IssuedAt { get; set; }
    public string? PdfPath { get; set; }
}
