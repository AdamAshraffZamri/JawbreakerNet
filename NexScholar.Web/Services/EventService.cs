using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using NexScholar.Web.Data;
using NexScholar.Web.Models;
using NexScholar.Web.ViewModels;

namespace NexScholar.Web.Services;

public class EventService
{
    private static readonly string[] ValidDeliveryModes = { "Physical", "Online", "Hybrid" };
    private static readonly string[] ActiveBookingStatuses = { "Confirmed", "Held", "Queued" };

    private readonly AppDbContext _db;
    private readonly NotificationService _notifications;
    private readonly IEventRefundHook _refundHook;

    public EventService(AppDbContext db, NotificationService notifications, IEventRefundHook refundHook)
    {
        _db = db;
        _notifications = notifications;
        _refundHook = refundHook;
    }

    public async Task<List<SelectListItem>> GetActiveTrainersAsync()
    {
        return await _db.Users
            .Include(u => u.Role)
            .Where(u => u.Role.RoleName == "Trainer" && u.Status == "Active")
            .OrderBy(u => u.FullName)
            .Select(u => new SelectListItem(u.FullName, u.UserId.ToString()))
            .ToListAsync();
    }

    public async Task<EventCatalogueViewModel> GetCatalogueAsync(string? keyword, int? trainerId, string? priceFilter, bool openOnly)
    {
        var query = _db.Events
            .Include(e => e.Trainer)
            .Include(e => e.Bookings)
            .Where(e => e.Status != "Draft")
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var term = keyword.Trim();
            query = query.Where(e => e.Title.Contains(term) || (e.Description != null && e.Description.Contains(term)));
        }

        if (trainerId.HasValue)
            query = query.Where(e => e.TrainerId == trainerId.Value);

        if (string.Equals(priceFilter, "free", StringComparison.OrdinalIgnoreCase))
            query = query.Where(e => e.Fee == 0);
        else if (string.Equals(priceFilter, "paid", StringComparison.OrdinalIgnoreCase))
            query = query.Where(e => e.Fee > 0);

        var nowUtc = DateTime.UtcNow;

        if (openOnly)
            query = query.Where(e => e.Status == "Published" && e.RegistrationDeadline > nowUtc);

        // Show open workshops first, followed by closed, completed, and cancelled
        var events = await query
            .OrderBy(e => e.Status == "Published" && e.RegistrationDeadline > nowUtc ? 0
                : (e.Status == "Closed" || e.Status == "Published") ? 1
                : e.Status == "Completed" ? 2
                : 3)
            .ThenBy(e => e.EventDate)
            .ThenBy(e => e.StartTime)
            .ToListAsync();

        return new EventCatalogueViewModel
        {
            Keyword = keyword,
            TrainerId = trainerId,
            PriceFilter = string.IsNullOrWhiteSpace(priceFilter) ? "all" : priceFilter.ToLowerInvariant(),
            OpenOnly = openOnly,
            Trainers = await GetActiveTrainersAsync(),
            Workshops = events.Select(ToCardItem).ToList()
        };
    }

    public async Task<EventDetailsViewModel?> GetDetailsAsync(int eventId, int? currentUserId, bool isParticipant, bool isAuthenticated)
    {
        var ev = await _db.Events
            .Include(e => e.Organiser)
            .Include(e => e.Trainer)
            .Include(e => e.Bookings)
            .FirstOrDefaultAsync(e => e.EventId == eventId);

        // Draft workshops must stay hidden from the public details route
        if (ev == null || ev.Status == "Draft")
            return null;

        Booking? activeBooking = null;
        if (currentUserId.HasValue && isParticipant)
        {
            activeBooking = ev.Bookings.FirstOrDefault(b =>
                b.ParticipantId == currentUserId.Value &&
                ActiveBookingStatuses.Contains(b.Status));
        }

        return new EventDetailsViewModel
        {
            Event = ev,
            ConfirmedCount = ev.ConfirmedCount,
            HeldCount = ev.HeldCount,
            QueuedCount = ev.QueuedCount,
            AvailableSeats = ev.CalculateAvailableSeats(),
            IsOpen = ev.IsRegistrationOpen(),
            UserActiveBooking = activeBooking,
            IsParticipant = isParticipant,
            IsAuthenticated = isAuthenticated
        };
    }

    public async Task<EventManageListViewModel> GetManageListAsync(
        int currentUserId,
        string roleName,
        string? keyword = null,
        string? status = null,
        string? deliveryMode = null)
    {
        var nowUtc = DateTime.UtcNow;

        var query = _db.Events
            .Include(e => e.Organiser)
            .Include(e => e.Trainer)
            .Include(e => e.Materials)
            .Include(e => e.Bookings).ThenInclude(b => b.Feedback)
            .AsQueryable();

        if (roleName == "Organiser")
            query = query.Where(e => e.OrganiserId == currentUserId);
        else if (roleName == "Trainer")
            query = query.Where(e => e.TrainerId == currentUserId && e.Status != "Draft");

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var term = keyword.Trim();
            query = query.Where(e => e.Title.Contains(term) || (e.Description != null && e.Description.Contains(term)));
        }

        if (!string.IsNullOrWhiteSpace(deliveryMode))
            query = query.Where(e => e.DeliveryMode == deliveryMode);

        if (!string.IsNullOrWhiteSpace(status))
        {
            query = status.ToLowerInvariant() switch
            {
                "open" => query.Where(e => e.Status == "Published" && e.RegistrationDeadline > nowUtc),
                "closed" => query.Where(e => e.Status == "Closed" || (e.Status == "Published" && e.RegistrationDeadline <= nowUtc)),
                "draft" => query.Where(e => e.Status == "Draft"),
                "completed" => query.Where(e => e.Status == "Completed"),
                "cancelled" => query.Where(e => e.Status == "Cancelled"),
                _ => query
            };
        }

        var list = await query
            .OrderBy(e => e.Status == "Published" && e.RegistrationDeadline > nowUtc ? 0
                : (e.Status == "Closed" || e.Status == "Published") ? 1
                : e.Status == "Draft" ? 2
                : e.Status == "Completed" ? 3
                : 4)
            .ThenBy(e => e.EventDate)
            .ThenBy(e => e.StartTime)
            .ToListAsync();

        return new EventManageListViewModel
        {
            RoleName = roleName,
            Keyword = keyword,
            StatusFilter = status,
            DeliveryMode = deliveryMode,
            Workshops = list.Select(e =>
            {
                var ratings = e.Bookings
                    .Where(b => b.Feedback != null)
                    .Select(b => b.Feedback!.Rating)
                    .ToList();

                return new EventManageRow
                {
                    Event = e,
                    ConfirmedCount = e.ConfirmedCount,
                    HeldCount = e.HeldCount,
                    QueuedCount = e.QueuedCount,
                    MaterialsCount = e.Materials.Count,
                    FeedbackCount = ratings.Count,
                    AverageRating = ratings.Count > 0 ? ratings.Average() : null
                };
            }).ToList()
        };
    }

    public Task<Event?> GetEventWithBookingsAsync(int eventId) =>
        _db.Events
            .Include(e => e.Trainer)
            .Include(e => e.Organiser)
            .Include(e => e.Bookings).ThenInclude(b => b.Participant)
            .Include(e => e.Bookings).ThenInclude(b => b.Attendance)
            .FirstOrDefaultAsync(e => e.EventId == eventId);

    public async Task<Dictionary<string, string>> ValidateFormAsync(EventFormViewModel model, Event? existing, bool publishNow)
    {
        var errors = new Dictionary<string, string>();

        if (!ValidDeliveryModes.Contains(model.DeliveryMode))
            errors[nameof(model.DeliveryMode)] = "Choose Physical, Online, or Hybrid.";

        if (model.EndTime <= model.StartTime)
            errors[nameof(model.EndTime)] = "End time must be after the start time.";

        var eventStartLocal = model.EventDate.Date.Add(model.StartTime);
        if (model.RegistrationDeadline >= eventStartLocal)
            errors[nameof(model.RegistrationDeadline)] = "Registration deadline must be before the workshop starts.";

        if (model.DeliveryMode != "Online" && string.IsNullOrWhiteSpace(model.Venue))
            errors[nameof(model.Venue)] = "Venue is required for Physical or Hybrid workshops.";

        if (model.DeliveryMode != "Physical")
        {
            if (string.IsNullOrWhiteSpace(model.MeetingUrl))
                errors[nameof(model.MeetingUrl)] = "Meeting URL is required for Online or Hybrid workshops.";
            else if (!Uri.TryCreate(model.MeetingUrl.Trim(), UriKind.Absolute, out var uri) ||
                     (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                errors[nameof(model.MeetingUrl)] = "Enter a valid http:// or https:// meeting URL.";
        }

        if (model.Fee < 0)
            errors[nameof(model.Fee)] = "Fee cannot be negative.";

        if (model.Capacity <= 0)
            errors[nameof(model.Capacity)] = "Capacity must be greater than 0.";

        bool willBePublished = publishNow || (existing != null && existing.Status != "Draft");
        if (willBePublished && !model.TrainerId.HasValue)
            errors[nameof(model.TrainerId)] = "Assign an active trainer before publishing.";

        if (model.TrainerId.HasValue)
        {
            var trainerValid = await _db.Users
                .Include(u => u.Role)
                .AnyAsync(u => u.UserId == model.TrainerId.Value &&
                               u.Role.RoleName == "Trainer" &&
                               u.Status == "Active");
            if (!trainerValid)
                errors[nameof(model.TrainerId)] = "Selected trainer must be an active Trainer account.";
        }

        if (existing != null)
        {
            if (!existing.CanUpdateCapacity(model.Capacity))
            {
                var occupied = existing.ConfirmedCount + existing.HeldCount;
                errors[nameof(model.Capacity)] = $"Capacity cannot be lower than the {occupied} confirmed/held seats.";
            }

            if (existing.Status != "Draft" && existing.Bookings.Any() && model.Fee != existing.Fee)
                errors[nameof(model.Fee)] = "Fee cannot be changed once bookings exist.";
        }

        return errors;
    }

    public async Task<Event> CreateAsync(int organiserId, EventFormViewModel model, bool publishNow)
    {
        var ev = new Event
        {
            OrganiserId = organiserId,
            Status = publishNow ? "Published" : "Draft",
            Currency = "MYR",
            CreatedAt = DateTime.UtcNow
        };

        ApplyForm(ev, model);
        _db.Events.Add(ev);
        await _db.SaveChangesAsync();

        if (publishNow && ev.TrainerId.HasValue)
        {
            await _notifications.CreateAsync(
                ev.TrainerId.Value,
                null,
                "Booking",
                $"You have been assigned as the trainer for \"{ev.Title}\" on {ev.EventDate:dd MMM yyyy}.");
        }

        return ev;
    }

    public async Task UpdateAsync(Event existing, EventFormViewModel model, bool publishNow)
    {
        var previousTrainerId = existing.TrainerId;
        var wasDraft = existing.Status == "Draft";

        ApplyForm(existing, model);

        if (wasDraft && publishNow)
            existing.Status = "Published";

        await _db.SaveChangesAsync();

        // Notify trainer when publishing a draft or reassigning trainer on an active workshop
        if (existing.Status != "Draft" && existing.TrainerId.HasValue &&
            (wasDraft || existing.TrainerId != previousTrainerId))
        {
            await _notifications.CreateAsync(
                existing.TrainerId.Value,
                null,
                "Booking",
                $"You have been assigned as the trainer for \"{existing.Title}\" on {existing.EventDate:dd MMM yyyy}.");
        }
    }

    public async Task<(string Result, string Message)> PublishAsync(int eventId, int organiserId)
    {
        var ev = await _db.Events.FirstOrDefaultAsync(e => e.EventId == eventId);
        if (ev == null) return ("NotFound", "Workshop not found.");
        if (ev.OrganiserId != organiserId) return ("Forbidden", "You do not own this workshop.");
        if (ev.Status != "Draft") return ("Invalid", "Only draft workshops can be published.");

        if (!ev.TrainerId.HasValue)
            return ("Invalid", "Assign an active trainer before publishing this workshop.");

        var trainerActive = await _db.Users
            .Include(u => u.Role)
            .AnyAsync(u => u.UserId == ev.TrainerId.Value && u.Role.RoleName == "Trainer" && u.Status == "Active");
        if (!trainerActive)
            return ("Invalid", "The assigned trainer account is no longer active. Please assign an active trainer.");

        if (ev.Capacity <= 0 || ev.Fee < 0)
            return ("Invalid", "Check workshop capacity and fee before publishing.");

        ev.Status = "Published";
        await _db.SaveChangesAsync();

        await _notifications.CreateAsync(
            ev.TrainerId.Value,
            null,
            "Booking",
            $"You have been assigned as the trainer for \"{ev.Title}\" on {ev.EventDate:dd MMM yyyy}.");

        return ("Ok", $"\"{ev.Title}\" is now published and visible in the workshop catalogue.");
    }

    public async Task<(string Result, string Message)> CloseRegistrationAsync(int eventId, int organiserId)
    {
        var ev = await _db.Events
            .Include(e => e.Bookings)
            .FirstOrDefaultAsync(e => e.EventId == eventId);

        if (ev == null) return ("NotFound", "Workshop not found.");
        if (ev.OrganiserId != organiserId) return ("Forbidden", "You do not own this workshop.");
        if (ev.Status != "Published") return ("Invalid", "Only published workshops can have registration closed.");

        ev.Status = "Closed";

        var queuedBookings = ev.Bookings.Where(b => b.Status == "Queued").ToList();
        foreach (var booking in queuedBookings)
        {
            booking.Status = "Unplaced";
        }

        await _db.SaveChangesAsync();

        var refundWarning = string.Empty;
        if (ev.Fee > 0 && queuedBookings.Count > 0)
        {
            var refundResult = await _refundHook.RefundQueuedBookingsAsync(
                ev.EventId,
                queuedBookings.Select(b => b.BookingId).ToList());

            if (!refundResult.GatewayReachable)
            {
                await NotifyAdminsAsync(
                    "Refund",
                    $"Refunds failed during registration close for \"{ev.Title}\" (gateway unreachable). Retry required.");
                refundWarning = " Payment gateway was unreachable — refunds marked for retry and Administrator notified.";
            }
        }

        foreach (var booking in queuedBookings)
        {
            var msg = ev.Fee > 0
                ? $"Registration for \"{ev.Title}\" has closed and no seat became available. Your full refund has been initiated."
                : $"Registration for \"{ev.Title}\" has closed.";

            await _notifications.CreateAsync(booking.ParticipantId, booking.BookingId, "Queue", msg);
        }

        return ("Ok", $"Registration closed for \"{ev.Title}\". {queuedBookings.Count} queued booking(s) marked unplaced.{refundWarning}");
    }

    public async Task<(string Result, string Message)> CancelWorkshopAsync(int eventId, int organiserId, string reason)
    {
        var ev = await _db.Events
            .Include(e => e.Bookings)
            .FirstOrDefaultAsync(e => e.EventId == eventId);

        if (ev == null) return ("NotFound", "Workshop not found.");
        if (ev.OrganiserId != organiserId) return ("Forbidden", "You do not own this workshop.");
        if (ev.Status is "Cancelled" or "Completed")
            return ("Invalid", $"Workshop is already {ev.Status.ToLowerInvariant()}.");

        if (string.IsNullOrWhiteSpace(reason))
            return ("Invalid", "Please provide a reason for cancelling the workshop.");

        var trimmedReason = reason.Trim();
        ev.Status = "Cancelled";
        ev.CancellationReason = trimmedReason;

        var affectedBookings = ev.Bookings
            .Where(b => ActiveBookingStatuses.Contains(b.Status))
            .ToList();

        foreach (var booking in affectedBookings)
        {
            booking.Status = "Cancelled";
        }

        await _db.SaveChangesAsync();

        var refundWarning = string.Empty;
        if (ev.Fee > 0 && affectedBookings.Count > 0)
        {
            var refundResult = await _refundHook.RefundCancelledEventAsync(
                ev.EventId,
                affectedBookings.Select(b => b.BookingId).ToList());

            if (!refundResult.GatewayReachable)
            {
                await NotifyAdminsAsync(
                    "Refund",
                    $"Refunds failed during cancellation of \"{ev.Title}\" (gateway unreachable). Retry required.");
                refundWarning = " Payment gateway was unreachable — refunds marked for retry and Administrator notified.";
            }
        }

        foreach (var booking in affectedBookings)
        {
            var refundNote = ev.Fee > 0 ? " Any payment will be refunded in full." : string.Empty;
            await _notifications.CreateAsync(
                booking.ParticipantId,
                booking.BookingId,
                "Cancellation",
                $"\"{ev.Title}\" has been cancelled. Reason: {trimmedReason}.{refundNote}");
        }

        if (ev.TrainerId.HasValue)
        {
            await _notifications.CreateAsync(
                ev.TrainerId.Value,
                null,
                "Cancellation",
                $"Workshop \"{ev.Title}\" has been cancelled by the organiser. Reason: {trimmedReason}.");
        }

        return ("Ok", $"\"{ev.Title}\" has been cancelled. {affectedBookings.Count} participant(s) notified.{refundWarning}");
    }

    public async Task<(string Result, OrganiserDashboardViewModel? Model)> GetOrganiserDashboardAsync(int eventId, int organiserId)
    {
        var ev = await GetEventWithBookingsAsync(eventId);
        if (ev == null) return ("NotFound", null);
        if (ev.OrganiserId != organiserId) return ("Forbidden", null);

        var confirmed = ev.Bookings
            .Where(b => b.Status == "Confirmed")
            .OrderBy(b => b.ConfirmedAt ?? b.CreatedAt)
            .ToList();

        var activeHoldAndQueue = ev.Bookings
            .Where(b => b.Status is "Held" or "Queued")
            .OrderBy(b => b.Status == "Queued")
            .ThenBy(b => b.CreatedAt)
            .ToList();

        var ended = ev.Bookings
            .Where(b => b.Status is "Expired" or "Cancelled" or "LeftQueue" or "Unplaced")
            .OrderByDescending(b => b.CreatedAt)
            .ToList();

        // Placeholder totals until Module 5 Payments/Refunds tables are added
        var paidActiveCount = ev.Fee > 0 ? confirmed.Count + ev.QueuedCount : 0;
        var refundedCount = ev.Fee > 0 ? ended.Count(b => b.Status is "Cancelled" or "LeftQueue" or "Unplaced") : 0;

        var vm = new OrganiserDashboardViewModel
        {
            Event = ev,
            ConfirmedCount = confirmed.Count,
            HeldCount = ev.HeldCount,
            QueuedCount = ev.QueuedCount,
            CheckedInCount = confirmed.Count(b => b.Attendance != null),
            AvailableSeats = ev.CalculateAvailableSeats(),
            EstimatedReceived = paidActiveCount * ev.Fee,
            EstimatedRefunded = refundedCount * ev.Fee,
            ConfirmedBookings = confirmed,
            ActiveHoldAndQueueBookings = activeHoldAndQueue,
            EndedBookings = ended
        };

        return ("Ok", vm);
    }

    public async Task<OrganiserOverviewViewModel> GetOrganiserOverviewAsync(int organiserId, string organiserName)
    {
        var events = await _db.Events
            .Include(e => e.Trainer)
            .Include(e => e.Bookings)
            .Where(e => e.OrganiserId == organiserId)
            .OrderBy(e => e.EventDate)
            .ToListAsync();

        var running = events
            .Where(e => e.Status is "Published" or "Closed")
            .Select(ToCardItem)
            .ToList();

        return new OrganiserOverviewViewModel
        {
            OrganiserName = organiserName,
            TotalWorkshops = events.Count,
            OpenWorkshops = events.Count(e => e.IsRegistrationOpen()),
            TotalConfirmedSeats = events.Sum(e => e.ConfirmedCount),
            TotalQueued = events.Sum(e => e.QueuedCount),
            RunningWorkshops = running
        };
    }

    public async Task<AdminCrossEventDashboardViewModel> GetAdminCrossEventDashboardAsync()
    {
        var totalUsers = await _db.Users.CountAsync();
        var activeUsers = await _db.Users.CountAsync(u => u.Status == "Active");

        var events = await _db.Events
            .Include(e => e.Organiser)
            .Include(e => e.Trainer)
            .Include(e => e.Bookings).ThenInclude(b => b.Attendance)
            .Include(e => e.Bookings).ThenInclude(b => b.Feedback)
            .OrderByDescending(e => e.EventDate)
            .ToListAsync();

        var statuses = new[] { "Draft", "Published", "Closed", "Cancelled", "Completed" };
        var statusCounts = statuses.ToDictionary(s => s, s => events.Count(e => e.Status == s));

        var rows = events.Select(e =>
        {
            var ratings = e.Bookings
                .Where(b => b.Feedback != null)
                .Select(b => b.Feedback!.Rating)
                .ToList();

            return new AdminCrossEventRow
            {
                Event = e,
                ConfirmedCount = e.ConfirmedCount,
                HeldCount = e.HeldCount,
                QueuedCount = e.QueuedCount,
                AttendedCount = e.Bookings.Count(b => b.Attendance != null),
                FeedbackCount = ratings.Count,
                AverageRating = ratings.Count > 0 ? ratings.Average() : null
            };
        }).ToList();

        return new AdminCrossEventDashboardViewModel
        {
            TotalUsers = totalUsers,
            ActiveUsers = activeUsers,
            TotalWorkshops = events.Count,
            OpenWorkshops = events.Count(e => e.IsRegistrationOpen()),
            TotalConfirmedBookings = rows.Sum(r => r.ConfirmedCount),
            TotalAttendances = rows.Sum(r => r.AttendedCount),
            StatusCounts = statusCounts,
            Events = rows
        };
    }

    public async Task<PublicHomeViewModel> GetPublicHomeAsync()
    {
        var published = await _db.Events
            .Include(e => e.Trainer)
            .Include(e => e.Bookings)
            .Where(e => e.Status == "Published")
            .OrderBy(e => e.EventDate)
            .ThenBy(e => e.StartTime)
            .ToListAsync();

        return new PublicHomeViewModel
        {
            PublishedCount = published.Count,
            UpcomingWorkshops = published.Take(4).Select(ToCardItem).ToList()
        };
    }

    private static void ApplyForm(Event ev, EventFormViewModel model)
    {
        ev.Title = model.Title.Trim();
        ev.Description = string.IsNullOrWhiteSpace(model.Description) ? null : model.Description.Trim();
        ev.TrainerId = model.TrainerId;
        ev.EventDate = DateTime.SpecifyKind(model.EventDate.Date, DateTimeKind.Utc);
        ev.StartTime = model.StartTime;
        ev.EndTime = model.EndTime;
        ev.DeliveryMode = model.DeliveryMode;
        ev.Venue = model.DeliveryMode == "Online" ? null : model.Venue?.Trim();
        ev.MeetingUrl = model.DeliveryMode == "Physical" ? null : model.MeetingUrl?.Trim();
        ev.Fee = model.Fee;
        ev.Capacity = model.Capacity;
        ev.RegistrationDeadline = DateTime.SpecifyKind(model.RegistrationDeadline, DateTimeKind.Local).ToUniversalTime();
    }

    private static EventCardItem ToCardItem(Event e) => new()
    {
        Event = e,
        ConfirmedCount = e.ConfirmedCount,
        HeldCount = e.HeldCount,
        QueuedCount = e.QueuedCount,
        AvailableSeats = e.CalculateAvailableSeats(),
        IsOpen = e.IsRegistrationOpen()
    };

    private async Task NotifyAdminsAsync(string type, string message)
    {
        var adminIds = await _db.Users
            .Include(u => u.Role)
            .Where(u => u.Role.RoleName == "Administrator" && u.Status == "Active")
            .Select(u => u.UserId)
            .ToListAsync();

        foreach (var adminId in adminIds)
            await _notifications.CreateAsync(adminId, null, type, message);
    }
}
