using System.ComponentModel.DataAnnotations;

namespace NexScholar.Web.Models;

public class Booking
{
    public int BookingId { get; set; }

    [Required, MaxLength(50)]
    public string BookingRef { get; set; } = string.Empty;

    public int EventId { get; set; }
    public int ParticipantId { get; set; }

    [Required, MaxLength(30)]
    public string Status { get; set; } = "Confirmed"; // Held, Queued, Confirmed, Cancelled

    [Required, MaxLength(100)]
    public string QrToken { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ConfirmedAt { get; set; }

    public Event? Event { get; set; }
    public User? Participant { get; set; }
    public Attendance? Attendance { get; set; }
    public Feedback? Feedback { get; set; }
    public Certificate? Certificate { get; set; }
}
