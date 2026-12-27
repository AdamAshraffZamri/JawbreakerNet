using System.ComponentModel.DataAnnotations;

namespace NexScholar.Web.Models;

public class Notification
{
    //pk
    public int NotificationId { get; set; }
    //fk
    public int UserId { get; set; }
    public User User { get; set; } = null!;

    public int? BookingId { get; set; }//optinal fk

    [Required, MaxLength(30)]
    public string Type { get; set; } = string.Empty;

    [Required, MaxLength(500)]
    public string Message { get; set; } = string.Empty;

    public bool IsRead { get; set; } = false;//default value is false

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;// using UTC because we want to store the information

}
