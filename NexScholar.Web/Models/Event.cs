using System.ComponentModel.DataAnnotations;

namespace NexScholar.Web.Models;

public class Event
{
    public int EventId { get; set; }
    public int OrganiserId { get; set; }
    public int? TrainerId { get; set; }

    [Required, MaxLength(200)]
    public string Title { get; set; } = string.Empty;

    public DateTime EventDate { get; set; }
    public string DeliveryMode { get; set; } = "Physical";
    public string? Venue { get; set; }
    public decimal Fee { get; set; }
    public string Status { get; set; } = "Published";

    public User? Organiser { get; set; }
    public User? Trainer { get; set; }
    public ICollection<Material> Materials { get; set; } = new List<Material>();
    public ICollection<Booking> Bookings { get; set; } = new List<Booking>();
}
