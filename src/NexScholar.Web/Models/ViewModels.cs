using System.ComponentModel.DataAnnotations;

namespace NexScholar.Web.Models;

public class LoginInput
{
    [Required, EmailAddress] public string Email { get; set; } = "";
    [Required, DataType(DataType.Password)] public string Password { get; set; } = "";
    public string? ReturnUrl { get; set; }
}

public class RegisterInput
{
    [Required, StringLength(100), Display(Name = "Full name")] public string FullName { get; set; } = "";
    [Required, EmailAddress, StringLength(150)] public string Email { get; set; } = "";
    [Required, StringLength(100, MinimumLength = 8), DataType(DataType.Password)] public string Password { get; set; } = "";
    [Required, Compare(nameof(Password)), DataType(DataType.Password), Display(Name = "Confirm password")]
    public string ConfirmPassword { get; set; } = "";
}

public class ProfileInput
{
    [Required, StringLength(100), Display(Name = "Full name")] public string FullName { get; set; } = "";
    [Phone, StringLength(20)] public string? Phone { get; set; }
    [StringLength(100, MinimumLength = 8), DataType(DataType.Password), Display(Name = "New password (optional)")]
    public string? NewPassword { get; set; }
    [Compare(nameof(NewPassword)), DataType(DataType.Password), Display(Name = "Confirm new password")]
    public string? ConfirmPassword { get; set; }
}

public class UserInput
{
    public int? UserId { get; set; }
    [Required, StringLength(100), Display(Name = "Full name")] public string FullName { get; set; } = "";
    [Required, EmailAddress, StringLength(150)] public string Email { get; set; } = "";
    [Phone, StringLength(20)] public string? Phone { get; set; }
    [Required] public string Role { get; set; } = RoleNames.Organiser;
    [StringLength(100, MinimumLength = 8), DataType(DataType.Password), Display(Name = "Temporary password")]
    public string? Password { get; set; }
}

public class EventInput
{
    public int? EventId { get; set; }
    [Required, StringLength(150)] public string Title { get; set; } = "";
    public string? Description { get; set; }
    [Display(Name = "Trainer")] public int? TrainerId { get; set; }
    [Required, Display(Name = "Date")] public DateOnly EventDate { get; set; }
    [Required, Display(Name = "Start time")] public TimeOnly StartTime { get; set; } = new(9, 0);
    [Required, Display(Name = "End time")] public TimeOnly EndTime { get; set; } = new(17, 0);
    [Display(Name = "Delivery mode")] public DeliveryMode DeliveryMode { get; set; }
    [StringLength(200)] public string? Venue { get; set; }
    [StringLength(300), Url, Display(Name = "Meeting URL")] public string? MeetingUrl { get; set; }
    [Range(0, 100000), Display(Name = "Fee (RM, 0 for free)")] public decimal Fee { get; set; }
    [Range(1, 10000)] public int Capacity { get; set; } = 30;
    [Required, Display(Name = "Registration deadline")] public DateTime RegistrationDeadline { get; set; }
    public bool Publish { get; set; }
}

public class FeedbackInput
{
    public int BookingId { get; set; }
    [Range(1, 5, ErrorMessage = "Choose a rating from 1 to 5.")] public int Rating { get; set; }
    [StringLength(1000)] public string? Comments { get; set; }
}

public class MaterialInput
{
    public int EventId { get; set; }
    [Required, StringLength(150)] public string Title { get; set; } = "";
    [StringLength(500)] public string? Description { get; set; }
    [Required(ErrorMessage = "Choose a file.")] public IFormFile? File { get; set; }
}

/// <summary>Financial summary row (M5-F9).</summary>
public record FinanceRow(Event Event, string Organiser, int Confirmed, decimal Received, decimal Refunded, int FailedRefunds)
{
    public decimal Net => Received - Refunded;
}

/// <summary>Cross-event review row (M2-F7).</summary>
public record ReviewRow(Event Event, string Organiser, string Trainer, int Confirmed, int Held, int Queue,
    int Attended, decimal Received, decimal Refunded, double? AverageRating, int FeedbackCount);

public record FeedbackSummary(int Count, double? Average, int[] Distribution, List<(int Rating, string Comment, DateTime At)> Comments);

public enum CheckInOutcome { CheckedIn, AlreadyCheckedIn, InvalidTicket, NotYourEvent }

public record CheckInResult(CheckInOutcome Outcome, string Message, Event? Event = null, Booking? Booking = null,
    string? ParticipantName = null, DateTime? CheckedInAt = null);
