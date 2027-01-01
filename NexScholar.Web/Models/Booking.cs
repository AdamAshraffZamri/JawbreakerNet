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
    
    // For seat hold and payment queue management
    public DateTime? QueuedAt { get; set; }


    //Module 3 navigation towards Seathold n Payment
    //I means Interface, Collection means many, List means many but in order
    //basically, this is a list of SeatHold and Payment objects associated with this Booking
    public ICollection<SeatHold> SeatHolds { get; set; } = new List<SeatHold>();

    public ICollection<Payment> Payments { get; set; } = new List<Payment>();

    public Event? Event { get; set; }
    public User? Participant { get; set; }
    public Attendance? Attendance { get; set; }
    public Feedback? Feedback { get; set; }
    public Certificate? Certificate { get; set; }
}
