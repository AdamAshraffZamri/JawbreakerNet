using System.ComponentModel.DataAnnotations; //used for [] for Required, MaxLength, Key, etc.

namespace NexScholar.Web.Models;

// 10-minute hold on a seat while the participant pays the booking
public class SeatHold
{
    [Key] //Tells EF Core this column is the primary key for migration bcs it requires pk
    public int HoldId { get; set; }

    public int BookingId { get; set; }
    public DateTime HeldAt { get; set; }
    public DateTime ExpiresAt { get; set; }

    // Active (initial label), Converted, Expired, Cancelled
    [Required, MaxLength(20)]
    public string Status { get; set; } = "Active";

    public Booking? Booking { get; set; }
}