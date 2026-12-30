using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;
using NexScholar.Web.Models;

namespace NexScholar.Web.ViewModels;

public class EventCatalogueViewModel
{
    public string? Keyword { get; set; }
    public int? TrainerId { get; set; }
    public string? PriceFilter { get; set; } // all, free, paid
    public bool OpenOnly { get; set; }

    public List<SelectListItem> Trainers { get; set; } = new();
    public List<EventCardItem> Workshops { get; set; } = new();

    public bool HasActiveFilters =>
        !string.IsNullOrWhiteSpace(Keyword) ||
        TrainerId.HasValue ||
        (!string.IsNullOrWhiteSpace(PriceFilter) && PriceFilter != "all") ||
        OpenOnly;
}

public class EventCardItem
{
    public Event Event { get; set; } = null!;
    public int ConfirmedCount { get; set; }
    public int HeldCount { get; set; }
    public int QueuedCount { get; set; }
    public int AvailableSeats { get; set; }
    public bool IsOpen { get; set; }
}

public class EventDetailsViewModel
{
    public Event Event { get; set; } = null!;
    public int ConfirmedCount { get; set; }
    public int HeldCount { get; set; }
    public int QueuedCount { get; set; }
    public int AvailableSeats { get; set; }
    public bool IsOpen { get; set; }
    public Booking? UserActiveBooking { get; set; }
    public bool IsParticipant { get; set; }
    public bool IsAuthenticated { get; set; }
}

public class EventFormViewModel
{
    public int? EventId { get; set; }

    [Required(ErrorMessage = "Workshop title is required.")]
    [MaxLength(150)]
    public string Title { get; set; } = string.Empty;

    [Display(Name = "Description / Agenda")]
    public string? Description { get; set; }

    [Display(Name = "Assigned Trainer")]
    public int? TrainerId { get; set; }

    [Required]
    [DataType(DataType.Date)]
    [Display(Name = "Workshop Date")]
    public DateTime EventDate { get; set; } = DateTime.Today.AddDays(7);

    [Required]
    [DataType(DataType.Time)]
    [Display(Name = "Start Time")]
    public TimeSpan StartTime { get; set; } = new(9, 0, 0);

    [Required]
    [DataType(DataType.Time)]
    [Display(Name = "End Time")]
    public TimeSpan EndTime { get; set; } = new(17, 0, 0);

    [Required]
    [Display(Name = "Delivery Mode")]
    public string DeliveryMode { get; set; } = "Physical";

    [MaxLength(200)]
    public string? Venue { get; set; }

    [MaxLength(300)]
    [Display(Name = "Meeting URL")]
    public string? MeetingUrl { get; set; }

    [Range(0, 99999.99, ErrorMessage = "Fee cannot be negative.")]
    [Display(Name = "Fee (MYR, 0 for free)")]
    public decimal Fee { get; set; }

    [Range(1, 5000, ErrorMessage = "Capacity must be at least 1.")]
    public int Capacity { get; set; } = 30;

    [Required]
    [Display(Name = "Registration Deadline")]
    public DateTime RegistrationDeadline { get; set; } = DateTime.Today.AddDays(6).AddHours(23).AddMinutes(59);

    public string CurrentStatus { get; set; } = "Draft";
    public int OccupiedSeats { get; set; }
    public bool HasBookings { get; set; }

    public List<SelectListItem> Trainers { get; set; } = new();
}

public class EventManageListViewModel
{
    public string RoleName { get; set; } = string.Empty;
    public string? Keyword { get; set; }
    public string? StatusFilter { get; set; }
    public string? DeliveryMode { get; set; }

    public List<EventManageRow> Workshops { get; set; } = new();

    public bool HasActiveFilters =>
        !string.IsNullOrWhiteSpace(Keyword) ||
        !string.IsNullOrWhiteSpace(StatusFilter) ||
        !string.IsNullOrWhiteSpace(DeliveryMode);
}

public class EventManageRow
{
    public Event Event { get; set; } = null!;
    public int ConfirmedCount { get; set; }
    public int HeldCount { get; set; }
    public int QueuedCount { get; set; }
    public int MaterialsCount { get; set; }
    public int FeedbackCount { get; set; }
    public double? AverageRating { get; set; }
}

public class OrganiserDashboardViewModel
{
    public Event Event { get; set; } = null!;
    public int ConfirmedCount { get; set; }
    public int HeldCount { get; set; }
    public int QueuedCount { get; set; }
    public int CheckedInCount { get; set; }
    public int AvailableSeats { get; set; }
    public decimal EstimatedReceived { get; set; }
    public decimal EstimatedRefunded { get; set; }
    public decimal EstimatedNet => EstimatedReceived - EstimatedRefunded;

    public List<Booking> ConfirmedBookings { get; set; } = new();
    public List<Booking> ActiveHoldAndQueueBookings { get; set; } = new();
    public List<Booking> EndedBookings { get; set; } = new();
}

public class OrganiserOverviewViewModel
{
    public string OrganiserName { get; set; } = string.Empty;
    public int TotalWorkshops { get; set; }
    public int OpenWorkshops { get; set; }
    public int TotalConfirmedSeats { get; set; }
    public int TotalQueued { get; set; }
    public List<EventCardItem> RunningWorkshops { get; set; } = new();
}

public class AdminCrossEventDashboardViewModel
{
    public int TotalUsers { get; set; }
    public int ActiveUsers { get; set; }
    public int TotalWorkshops { get; set; }
    public int OpenWorkshops { get; set; }
    public int TotalConfirmedBookings { get; set; }
    public int TotalAttendances { get; set; }

    public Dictionary<string, int> StatusCounts { get; set; } = new();
    public List<AdminCrossEventRow> Events { get; set; } = new();
}

public class AdminCrossEventRow
{
    public Event Event { get; set; } = null!;
    public int ConfirmedCount { get; set; }
    public int HeldCount { get; set; }
    public int QueuedCount { get; set; }
    public int AttendedCount { get; set; }
    public int FeedbackCount { get; set; }
    public double? AverageRating { get; set; }
}

public class PublicHomeViewModel
{
    public List<EventCardItem> UpcomingWorkshops { get; set; } = new();
    public int PublishedCount { get; set; }
}
