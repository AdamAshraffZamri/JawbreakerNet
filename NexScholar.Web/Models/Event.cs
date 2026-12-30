using System.ComponentModel.DataAnnotations;

namespace NexScholar.Web.Models;

public class Event
{
    public int EventId { get; set; }
    public int OrganiserId { get; set; }
    public int? TrainerId { get; set; }

    [Required, MaxLength(150)]
    public string Title { get; set; } = string.Empty;

    public string? Description { get; set; }

    // Kept as DateTime so existing Module 6 views/seed stay compatible
    public DateTime EventDate { get; set; }
    public TimeSpan StartTime { get; set; } = new(9, 0, 0);
    public TimeSpan EndTime { get; set; } = new(17, 0, 0);

    [Required, MaxLength(20)]
    public string DeliveryMode { get; set; } = "Physical"; // Physical, Online, Hybrid

    [MaxLength(200)]
    public string? Venue { get; set; }

    [MaxLength(300)]
    public string? MeetingUrl { get; set; }

    public decimal Fee { get; set; }

    [Required, MaxLength(3)]
    public string Currency { get; set; } = "MYR";

    public int Capacity { get; set; } = 30;
    public DateTime RegistrationDeadline { get; set; }

    [Required, MaxLength(20)]
    public string Status { get; set; } = "Draft"; // Draft, Published, Closed, Cancelled, Completed

    [MaxLength(500)]
    public string? CancellationReason { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public User? Organiser { get; set; }
    public User? Trainer { get; set; }
    public ICollection<Material> Materials { get; set; } = new List<Material>();
    public ICollection<Booking> Bookings { get; set; } = new List<Booking>();

    public int ConfirmedCount => Bookings.Count(b => b.Status == "Confirmed");
    public int HeldCount => Bookings.Count(b => b.Status == "Held");
    public int QueuedCount => Bookings.Count(b => b.Status == "Queued");

    // Counts both confirmed bookings and active seat holds against capacity
    public int CalculateAvailableSeats()
    {
        var remaining = Capacity - ConfirmedCount - HeldCount;
        return remaining > 0 ? remaining : 0;
    }

    public bool CanUpdateCapacity(int newCapacity)
    {
        var occupied = ConfirmedCount + HeldCount;
        return newCapacity > 0 && newCapacity >= occupied;
    }

    public bool IsRegistrationOpen() =>
        Status == "Published" && DateTime.UtcNow < RegistrationDeadline;
}
