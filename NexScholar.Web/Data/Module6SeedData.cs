using Microsoft.EntityFrameworkCore;
using NexScholar.Web.Models;

namespace NexScholar.Web.Data;

public static class Module6SeedData
{
    public static async Task SeedAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        if (await context.Events.AnyAsync()) return;

        var organiser = await context.Users.FirstOrDefaultAsync(u => u.Email == "ahmad@nexscholar.com");
        var trainer = await context.Users.FirstOrDefaultAsync(u => u.Email == "gave@nexscholar.com");
        var participant = await context.Users.FirstOrDefaultAsync(u => u.Email == "kavinesh@nexscholar.com");

        if (organiser == null || trainer == null || participant == null) return;

        var ev = new Event
        {
            OrganiserId = organiser.UserId,
            TrainerId = trainer.UserId,
            Title = "Research Writing Masterclass",
            Description = "Practical workshop on structuring journal papers, abstracts, and literature reviews.",
            EventDate = DateTime.UtcNow.Date.AddDays(3),
            StartTime = new TimeSpan(9, 0, 0),
            EndTime = new TimeSpan(17, 0, 0),
            DeliveryMode = "Physical",
            Venue = "Dewan Seminar UTM",
            Fee = 50.00m,
            Currency = "MYR",
            Capacity = 30,
            RegistrationDeadline = DateTime.UtcNow.AddDays(2),
            Status = "Published",
            CreatedAt = DateTime.UtcNow.AddDays(-5)
        };
        context.Events.Add(ev);
        await context.SaveChangesAsync();

        var booking = new Booking
        {
            BookingRef = "NXS-BK-0001",
            EventId = ev.EventId,
            ParticipantId = participant.UserId,
            Status = "Confirmed",
            QrToken = "QR-NXS-TEST-0001",
            CreatedAt = DateTime.UtcNow.AddDays(-1),
            ConfirmedAt = DateTime.UtcNow.AddDays(-1)
        };
        context.Bookings.Add(booking);
        await context.SaveChangesAsync();
    }
}
