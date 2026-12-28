using System.ComponentModel.DataAnnotations;

namespace NexScholar.Web.Models;

public class Feedback
{
    public int FeedbackId { get; set; }
    public int BookingId { get; set; }

    [Range(1, 5)]
    public int Rating { get; set; }

    [MaxLength(2000)]
    public string? Comments { get; set; }

    public DateTime SubmittedAt { get; set; } = DateTime.UtcNow;

    public Booking? Booking { get; set; }
}
