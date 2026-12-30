namespace NexScholar.Web.Models;

public class Attendance
{
    public int AttendanceId { get; set; }
    public int BookingId { get; set; }
    public int ScannedBy { get; set; }
    public DateTime CheckedInAt { get; set; } = DateTime.UtcNow;

    public Booking? Booking { get; set; }
    public User? Scanner { get; set; }
}
