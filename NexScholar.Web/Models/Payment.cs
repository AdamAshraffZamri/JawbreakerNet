using System.ComponentModel.DataAnnotations;

namespace NexScholar.Web.Models;

// Shared with M5 (SDD 4.2 Payments) by Kavinesh.
// M3 creates the Pending row; M5 fills in the result.
public class Payment
{
    public int PaymentId { get; set; }
    public int BookingId { get; set; }

    [MaxLength(60)]
    public string? GatewayTxnId { get; set; } //Gateway Transaction ID.

    public decimal Amount { get; set; }

    [Required, MaxLength(3)]
    public string Currency { get; set; } = "MYR";

    // Pending, Succeeded, Declined, Failed, Expired, Refunded
    [Required, MaxLength(20)]
    public string Status { get; set; } = "Pending";

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow; //current date and time in UTC
    public DateTime? PaidAt { get; set; }

    public Booking? Booking { get; set; }
}