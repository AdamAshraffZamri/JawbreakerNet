using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using NexScholar.Web.Data;
using NexScholar.Web.Infrastructure;
using NexScholar.Web.Models;

namespace NexScholar.Web.Services;

/// <summary>M1: accounts, login, profile and Administrator user management.</summary>
public class AccountService(MockDataStore store, IPasswordHasher<User> hasher)
{
    public (User? User, string? Error) Login(string email, string password)
    {
        lock (store.Gate)
        {
            var user = store.Users.FirstOrDefault(u => u.Email.Equals(email.Trim(), StringComparison.OrdinalIgnoreCase));
            if (user == null || hasher.VerifyHashedPassword(user, user.PasswordHash, password) == PasswordVerificationResult.Failed)
                return (null, "Invalid email or password.");
            if (user.Status != UserStatus.Active)
                return (null, "This account is deactivated. Contact the Administrator.");
            return (user, null);
        }
    }

    public string? Register(RegisterInput input)
    {
        lock (store.Gate)
        {
            if (EmailTaken(input.Email, null)) return "Email is not available.";
            Add(input.FullName, input.Email, null, input.Password, RoleNames.Participant);
            return null;
        }
    }

    public string? UpdateProfile(int userId, ProfileInput input)
    {
        lock (store.Gate)
        {
            var user = store.User(userId);
            if (user == null) return "Account not found.";
            user.FullName = input.FullName.Trim();
            user.Phone = string.IsNullOrWhiteSpace(input.Phone) ? null : input.Phone.Trim();
            if (!string.IsNullOrEmpty(input.NewPassword)) user.PasswordHash = hasher.HashPassword(user, input.NewPassword);
            return null;
        }
    }

    public List<User> All()
    {
        lock (store.Gate) return store.Users.OrderBy(u => u.RoleId).ThenBy(u => u.FullName).ToList();
    }

    public List<User> ActiveTrainers()
    {
        lock (store.Gate)
        {
            var roleId = store.RoleId(RoleNames.Trainer);
            return store.Users.Where(u => u.RoleId == roleId && u.Status == UserStatus.Active).OrderBy(u => u.FullName).ToList();
        }
    }

    public string? Create(UserInput input)
    {
        lock (store.Gate)
        {
            if (!RoleNames.All.Contains(input.Role)) return "Choose a valid role.";
            if (string.IsNullOrEmpty(input.Password)) return "Enter a temporary password.";
            if (EmailTaken(input.Email, null)) return "Email already in use.";
            Add(input.FullName, input.Email, input.Phone, input.Password, input.Role);
            return null;
        }
    }

    public string? Edit(UserInput input, int actingAdminId)
    {
        lock (store.Gate)
        {
            var user = store.User(input.UserId ?? 0);
            if (user == null) return "User not found.";
            if (!RoleNames.All.Contains(input.Role)) return "Choose a valid role.";
            if (EmailTaken(input.Email, user.UserId)) return "Email already in use.";
            if (user.UserId == actingAdminId && input.Role != RoleNames.Administrator)
                return "You cannot remove the Administrator role from your own account.";
            user.FullName = input.FullName.Trim();
            user.Email = input.Email.Trim();
            user.Phone = string.IsNullOrWhiteSpace(input.Phone) ? null : input.Phone.Trim();
            user.RoleId = store.RoleId(input.Role);
            if (!string.IsNullOrEmpty(input.Password)) user.PasswordHash = hasher.HashPassword(user, input.Password);
            return null;
        }
    }

    public string? SetStatus(int userId, UserStatus status, int actingAdminId)
    {
        lock (store.Gate)
        {
            if (userId == actingAdminId && status == UserStatus.Inactive) return "You cannot deactivate your own account.";
            var user = store.User(userId);
            if (user == null) return "User not found.";
            user.Status = status;
            return null;
        }
    }

    private bool EmailTaken(string email, int? exceptUserId) =>
        store.Users.Any(u => u.UserId != exceptUserId && u.Email.Equals(email.Trim(), StringComparison.OrdinalIgnoreCase));

    private void Add(string name, string email, string? phone, string password, string role)
    {
        var user = new User
        {
            UserId = store.NextId("Users"),
            RoleId = store.RoleId(role),
            FullName = name.Trim(),
            Email = email.Trim(),
            Phone = string.IsNullOrWhiteSpace(phone) ? null : phone.Trim(),
            Status = UserStatus.Active,
            CreatedAt = Clock.Now,
        };
        user.PasswordHash = hasher.HashPassword(user, password);
        store.Users.Add(user);
    }
}

/// <summary>M2: workshop lifecycle (create, edit, publish, close, cancel).</summary>
public class EventService(MockDataStore store, NotificationService notify, SeatService seats, RefundService refunds)
{
    public List<Event> ForParticipants(string? keyword, int? trainerId, string? price, bool openOnly)
    {
        lock (store.Gate)
        {
            var q = store.Events.Where(e => e.Status != EventStatus.Draft);
            if (!string.IsNullOrWhiteSpace(keyword))
                q = q.Where(e => e.Title.Contains(keyword, StringComparison.OrdinalIgnoreCase)
                              || (e.Description ?? "").Contains(keyword, StringComparison.OrdinalIgnoreCase));
            if (trainerId != null) q = q.Where(e => e.TrainerId == trainerId);
            if (price == "free") q = q.Where(e => e.Fee == 0);
            if (price == "paid") q = q.Where(e => e.Fee > 0);
            if (openOnly) q = q.Where(IsOpen);
            return q.OrderBy(e => e.Status is EventStatus.Cancelled or EventStatus.Completed).ThenBy(e => e.StartsAt).ToList();
        }
    }

    public static bool IsOpen(Event e) => e.Status == EventStatus.Published && Clock.Now < e.RegistrationDeadline;

    public List<Event> ForOrganiser(int organiserId)
    {
        lock (store.Gate) return store.Events.Where(e => e.OrganiserId == organiserId).OrderByDescending(e => e.StartsAt).ToList();
    }

    public List<Event> ForTrainer(int trainerId)
    {
        lock (store.Gate)
            return store.Events.Where(e => e.TrainerId == trainerId && e.Status != EventStatus.Draft).OrderByDescending(e => e.StartsAt).ToList();
    }

    public Dictionary<string, string> Validate(EventInput input, Event? existing)
    {
        var errors = new Dictionary<string, string>();
        if (input.EndTime <= input.StartTime) errors[nameof(input.EndTime)] = "End time must be after the start time.";
        if (input.RegistrationDeadline >= input.EventDate.ToDateTime(input.StartTime))
            errors[nameof(input.RegistrationDeadline)] = "The registration deadline must be before the workshop starts.";
        if (input.DeliveryMode != DeliveryMode.Online && string.IsNullOrWhiteSpace(input.Venue))
            errors[nameof(input.Venue)] = "Enter the venue for a physical or hybrid workshop.";
        if (input.DeliveryMode != DeliveryMode.Physical && string.IsNullOrWhiteSpace(input.MeetingUrl))
            errors[nameof(input.MeetingUrl)] = "Enter the meeting link for an online or hybrid workshop.";
        if (input.Fee < 0) errors[nameof(input.Fee)] = "The fee cannot be negative.";
        if (input.Capacity <= 0) errors[nameof(input.Capacity)] = "Capacity must be at least 1.";

        bool willBePublished = input.Publish || (existing != null && existing.Status != EventStatus.Draft);
        if (willBePublished && input.TrainerId == null) errors[nameof(input.TrainerId)] = "Assign a trainer before publishing.";
        if (input.TrainerId != null)
        {
            var t = store.User(input.TrainerId.Value);
            if (t == null || store.RoleOf(t) != RoleNames.Trainer || t.Status != UserStatus.Active)
                errors[nameof(input.TrainerId)] = "Choose an active trainer.";
        }
        if (existing != null)
        {
            int taken = store.ConfirmedCount(existing.EventId) + store.HeldCount(existing.EventId);
            if (input.Capacity < taken)
                errors[nameof(input.Capacity)] = $"Capacity cannot be lower than the {taken} seats already confirmed or on hold.";
            if (existing.Status != EventStatus.Draft && input.Fee != existing.Fee && store.BookingsFor(existing.EventId).Any())
                errors[nameof(input.Fee)] = "The fee cannot change once people have booked.";
        }
        return errors;
    }

    public Event Create(int organiserId, EventInput input)
    {
        lock (store.Gate)
        {
            var ev = new Event
            {
                EventId = store.NextId("Events"),
                OrganiserId = organiserId,
                Status = EventStatus.Draft,
                CreatedAt = Clock.Now,
                Currency = "MYR",
            };
            Apply(ev, input);
            store.Events.Add(ev);
            if (input.Publish) Publish(ev);
            return ev;
        }
    }

    public void Update(Event ev, EventInput input)
    {
        lock (store.Gate)
        {
            var oldTrainer = ev.TrainerId;
            Apply(ev, input);
            if (ev.Status != EventStatus.Draft && ev.TrainerId != oldTrainer && ev.TrainerId != null)
                notify.Send(ev.TrainerId.Value, NotificationType.Booking, $"You have been assigned as trainer for \"{ev.Title}\" on {ev.EventDate:d MMM yyyy}.");
            if (input.Publish && ev.Status == EventStatus.Draft) Publish(ev);
            else seats.Promote(ev.EventId); // capacity may have grown
        }
    }

    private static void Apply(Event ev, EventInput i)
    {
        ev.Title = i.Title.Trim();
        ev.Description = i.Description;
        ev.TrainerId = i.TrainerId;
        ev.EventDate = i.EventDate;
        ev.StartTime = i.StartTime;
        ev.EndTime = i.EndTime;
        ev.DeliveryMode = i.DeliveryMode;
        ev.Venue = i.DeliveryMode == DeliveryMode.Online ? null : i.Venue;
        ev.MeetingUrl = i.DeliveryMode == DeliveryMode.Physical ? null : i.MeetingUrl;
        ev.Fee = i.Fee;
        ev.Capacity = i.Capacity;
        ev.RegistrationDeadline = i.RegistrationDeadline;
    }

    public void Publish(Event ev)
    {
        lock (store.Gate)
        {
            if (ev.Status != EventStatus.Draft) return;
            ev.Status = EventStatus.Published;
            if (ev.TrainerId != null)
                notify.Send(ev.TrainerId.Value, NotificationType.Booking, $"You have been assigned as trainer for \"{ev.Title}\" on {ev.EventDate:d MMM yyyy}.");
        }
    }

    /// <summary>M3-F10 / UC003 Alt flow 2: stop registrations and refund everyone still queued.</summary>
    public int CloseRegistration(Event ev, bool automatic)
    {
        lock (store.Gate)
        {
            if (ev.Status != EventStatus.Published) return 0;
            ev.Status = EventStatus.Closed;
            int refunded = 0;
            foreach (var b in store.BookingsFor(ev.EventId).Where(b => b.Status == BookingStatus.Queued).ToList())
            {
                var payment = store.PaymentFor(b.BookingId);
                if (b.IsInQueue)
                {
                    b.Status = BookingStatus.Unplaced;
                    notify.Send(b.ParticipantId, NotificationType.Queue,
                        $"Registration for \"{ev.Title}\" has closed and no seat became free. You will get a full refund.", b.BookingId);
                    if (payment != null && refunds.Create(payment, RefundReason.RegistrationClosed) != null) refunded++;
                }
                else
                {
                    b.Status = BookingStatus.Expired; // was still paying to join the queue
                    if (payment?.Status == PaymentStatus.Pending) payment.Status = PaymentStatus.Expired;
                }
            }
            return refunded;
        }
    }

    /// <summary>M2-F4 / UC003 Alt flow 3: cancel, refund every paid booking and queue entry, notify all.</summary>
    public void Cancel(Event ev, string reason)
    {
        lock (store.Gate)
        {
            if (ev.Status is EventStatus.Cancelled or EventStatus.Completed) return;
            ev.Status = EventStatus.Cancelled;
            ev.CancellationReason = reason;
            foreach (var b in store.BookingsFor(ev.EventId).Where(b => b.IsActive).ToList())
            {
                var hold = store.ActiveHold(b.BookingId);
                if (hold != null) hold.Status = HoldStatus.Cancelled;
                b.Status = BookingStatus.Cancelled;
                notify.Send(b.ParticipantId, NotificationType.Cancellation,
                    $"\"{ev.Title}\" has been cancelled. Reason: {reason}" + (ev.IsFree ? "" : " Any payment will be refunded in full."), b.BookingId);
                var payment = store.PaymentFor(b.BookingId);
                if (payment?.Status == PaymentStatus.Succeeded) refunds.Create(payment, RefundReason.EventCancelled);
                else if (payment?.Status == PaymentStatus.Pending) payment.Status = PaymentStatus.Expired;
            }
            if (ev.TrainerId != null)
                notify.Send(ev.TrainerId.Value, NotificationType.Cancellation, $"\"{ev.Title}\" has been cancelled. Reason: {reason}");
        }
    }
}

public record BookingResult(Booking? Booking, string? Error, string? CheckoutSessionId = null);

/// <summary>M3: register, seat hold, queue join and leave.</summary>
public class BookingService(
    MockDataStore store, IOptions<NexScholarOptions> options, NotificationService notify,
    SeatService seats, MockGatewayService gateway, RefundService refunds)
{
    /// <summary>UC005: free = confirm now; paid = hold the seat for 10 minutes.</summary>
    public BookingResult Register(int eventId, int participantId)
    {
        lock (store.Gate)
        {
            var ev = store.Event(eventId);
            if (ev == null || ev.Status == EventStatus.Draft) return new(null, "Workshop not found.");
            if (!EventService.IsOpen(ev)) return new(null, "Registration for this workshop is closed.");

            var existing = store.ActiveBooking(eventId, participantId);
            if (existing != null) return new(existing, "You already have a booking for this workshop.");

            if (store.AvailableSeats(ev) == 0)
                return new(null, ev.IsFree ? "Workshop full. Free workshops have no queue." : "Workshop full. You can join the queue instead.");

            if (!ev.IsFree && store.GatewayOffline)
                return new(null, "Online payment is not available right now. Please try again later.");

            var booking = NewBooking(ev, participantId, ev.IsFree ? BookingStatus.Confirmed : BookingStatus.Held);
            if (ev.IsFree)
            {
                seats.Confirm(booking, $"You are registered for \"{ev.Title}\". Your QR ticket is ready.");
                return new(booking, null);
            }

            var now = Clock.Now;
            store.SeatHolds.Add(new SeatHold
            {
                HoldId = store.NextId("SeatHolds"),
                BookingId = booking.BookingId,
                HeldAt = now,
                ExpiresAt = now.AddMinutes(options.Value.HoldMinutes),
                Status = HoldStatus.Active,
            });
            NewPayment(booking, ev);
            notify.Send(participantId, NotificationType.Booking,
                $"A seat in \"{ev.Title}\" is held for you for {options.Value.HoldMinutes} minutes. Pay to confirm it.", booking.BookingId);
            return new(booking, null);
        }
    }

    /// <summary>Pay Now on a held seat: open (or reuse) the gateway checkout session.</summary>
    public BookingResult PayNow(int bookingId, int participantId)
    {
        lock (store.Gate)
        {
            var booking = store.Booking(bookingId);
            if (booking == null || booking.ParticipantId != participantId) return new(null, "Booking not found.");
            var hold = store.ActiveHold(bookingId);
            if (booking.Status != BookingStatus.Held || hold == null) return new(booking, "This seat hold has ended.");

            var payment = store.PaymentFor(bookingId)!;
            var session = payment.SessionId != null ? gateway.Session(payment.SessionId) : null;
            if (session is { Status: SessionStatus.Open }) return new(booking, null, session.SessionId);

            var ev = store.Event(booking.EventId)!;
            session = gateway.CreateSession(booking.BookingRef, payment.Amount, payment.Currency, "payment");
            if (session == null)
            {
                // UC007 exception: gateway unreachable, cancel the hold so the seat is not blocked.
                hold.Status = HoldStatus.Cancelled;
                booking.Status = BookingStatus.Cancelled;
                payment.Status = PaymentStatus.Expired;
                seats.Promote(ev.EventId);
                return new(booking, "The payment gateway cannot be reached. Your hold was cancelled so the seat is not blocked.");
            }
            payment.SessionId = session.SessionId;
            return new(booking, null, session.SessionId);
        }
    }

    /// <summary>UC006: a full paid workshop; pay the full fee now to join the queue.</summary>
    public BookingResult JoinQueue(int eventId, int participantId)
    {
        lock (store.Gate)
        {
            var ev = store.Event(eventId);
            if (ev == null || ev.Status == EventStatus.Draft) return new(null, "Workshop not found.");
            if (ev.IsFree) return new(null, "Free workshops have no queue.");
            if (!EventService.IsOpen(ev)) return new(null, "Registration for this workshop is closed.");

            var existing = store.ActiveBooking(eventId, participantId);
            if (existing != null)
            {
                // Came back after leaving checkout: reuse the open session.
                if (existing.IsAwaitingQueuePayment)
                {
                    var p = store.PaymentFor(existing.BookingId);
                    var s = p?.SessionId != null ? gateway.Session(p.SessionId) : null;
                    if (s is { Status: SessionStatus.Open }) return new(existing, null, s.SessionId);
                    existing.Status = BookingStatus.Expired;
                }
                else return new(existing, "You already have a booking for this workshop.");
            }

            if (store.AvailableSeats(ev) > 0) return new(null, "Seats are still available. Book a seat instead of joining the queue.");

            var booking = NewBooking(ev, participantId, BookingStatus.Queued); // QueuedAt stays empty until paid
            var payment = NewPayment(booking, ev);
            var session = gateway.CreateSession(booking.BookingRef, payment.Amount, payment.Currency, "queue");
            if (session == null)
            {
                booking.Status = BookingStatus.Expired;
                payment.Status = PaymentStatus.Expired;
                return new(null, "Online payment is not available right now. Please try again later.");
            }
            payment.SessionId = session.SessionId;
            return new(booking, null, session.SessionId);
        }
    }

    /// <summary>UC006 Alt flow 3: leave the queue for a full refund.</summary>
    public string LeaveQueue(int bookingId, int participantId)
    {
        lock (store.Gate)
        {
            var booking = store.Booking(bookingId);
            if (booking == null || booking.ParticipantId != participantId) return "Booking not found.";
            if (booking.Status == BookingStatus.Confirmed) return "You already have a confirmed seat, so there is nothing to refund.";
            if (booking.IsAwaitingQueuePayment)
            {
                booking.Status = BookingStatus.Expired;
                var pending = store.PaymentFor(bookingId);
                if (pending != null) pending.Status = PaymentStatus.Expired;
                return "Your queue request was cancelled. You were not charged.";
            }
            if (!booking.IsInQueue) return "This booking is not in a queue.";

            var ev = store.Event(booking.EventId)!;
            booking.Status = BookingStatus.LeftQueue;
            notify.Send(participantId, NotificationType.Queue, $"You left the queue for \"{ev.Title}\". A full refund has been started.", bookingId);
            var payment = store.PaymentFor(bookingId);
            if (payment != null) refunds.Create(payment, RefundReason.LeftQueue);

            var queue = store.Queue(ev.EventId);
            for (int i = 0; i < queue.Count; i++)
                notify.Send(queue[i].ParticipantId, NotificationType.Queue, $"The queue for \"{ev.Title}\" moved. You are now number {i + 1}.", queue[i].BookingId);
            return "You left the queue. Your full refund has been started.";
        }
    }

    public List<Booking> ForParticipant(int participantId)
    {
        lock (store.Gate)
            return store.Bookings.Where(b => b.ParticipantId == participantId)
                .OrderBy(b => b.IsActive ? 0 : 1).ThenByDescending(b => b.CreatedAt).ToList();
    }

    private Booking NewBooking(Event ev, int participantId, BookingStatus status)
    {
        var b = new Booking
        {
            BookingId = store.NextId("Bookings"),
            BookingRef = "NX-" + Codes.Random(2, 4),
            EventId = ev.EventId,
            ParticipantId = participantId,
            Status = status,
            CreatedAt = Clock.Now,
        };
        store.Bookings.Add(b);
        return b;
    }

    private Payment NewPayment(Booking booking, Event ev)
    {
        var p = new Payment
        {
            PaymentId = store.NextId("Payments"),
            BookingId = booking.BookingId,
            Amount = ev.Fee,
            Currency = ev.Currency,
            Status = PaymentStatus.Pending,
            CreatedAt = Clock.Now,
        };
        store.Payments.Add(p);
        return p;
    }
}

/// <summary>Stands in for the background worker (M3-F5, M3-F10, M1-F7).</summary>
public class SweepService(MockDataStore store, IOptions<NexScholarOptions> options, NotificationService notify,
    SeatService seats, EventService events)
{
    public void Run()
    {
        lock (store.Gate)
        {
            var now = Clock.Now;

            foreach (var hold in store.SeatHolds.Where(h => h.Status == HoldStatus.Active && h.ExpiresAt <= now).ToList())
            {
                var booking = store.Booking(hold.BookingId)!;
                var payment = store.PaymentFor(booking.BookingId);
                if (payment?.Status == PaymentStatus.Pending) payment.Status = PaymentStatus.Expired;
                var ev = store.Event(booking.EventId)!;
                seats.ReleaseHold(booking, $"Your {options.Value.HoldMinutes}-minute seat hold for \"{ev.Title}\" ended before a payment came in, so the seat was released.");
            }

            foreach (var ev in store.Events.Where(e => e.Status == EventStatus.Published && e.RegistrationDeadline <= now).ToList())
                events.CloseRegistration(ev, automatic: true);

            foreach (var ev in store.Events.Where(e => e.Status is EventStatus.Published or EventStatus.Closed && e.EndsAt < now).ToList())
                ev.Status = EventStatus.Completed;

            var horizon = now.AddHours(options.Value.ReminderHoursBefore);
            foreach (var ev in store.Events.Where(e => e.Status is EventStatus.Published or EventStatus.Closed && e.StartsAt > now && e.StartsAt <= horizon).ToList())
            {
                foreach (var b in store.BookingsFor(ev.EventId).Where(b => b.Status == BookingStatus.Confirmed).ToList())
                {
                    if (store.Notifications.Any(n => n.BookingId == b.BookingId && n.Type == NotificationType.Reminder)) continue;
                    notify.Send(b.ParticipantId, NotificationType.Reminder,
                        $"Reminder: \"{ev.Title}\" starts {ev.StartsAt:dddd, d MMM 'at' h:mm tt}. Show your QR ticket at check-in.", b.BookingId);
                }
            }
        }
    }
}
