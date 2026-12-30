using Microsoft.EntityFrameworkCore;
using NexScholar.Web.Models;

namespace NexScholar.Web.Data;

public static class Module2SeedData
{
    public static async Task SeedAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        // Backfill Module 2 columns on any pre-existing Module 6 seed event
        var existingMasterclass = await context.Events
            .FirstOrDefaultAsync(e => e.Title == "Research Writing Masterclass");

        if (existingMasterclass != null && existingMasterclass.RegistrationDeadline == default)
        {
            existingMasterclass.Description ??= "Practical workshop on structuring journal papers, abstracts, and literature reviews.";
            existingMasterclass.StartTime = new TimeSpan(9, 0, 0);
            existingMasterclass.EndTime = new TimeSpan(17, 0, 0);
            existingMasterclass.Currency = "MYR";
            existingMasterclass.Capacity = existingMasterclass.Capacity <= 0 ? 30 : existingMasterclass.Capacity;
            existingMasterclass.RegistrationDeadline = existingMasterclass.EventDate.AddDays(-1);
            existingMasterclass.CreatedAt = DateTime.UtcNow.AddDays(-5);
            await context.SaveChangesAsync();
        }

        // Only add extra demo workshops if only the single M6 seed event exists
        if (await context.Events.CountAsync() > 1) return;

        var organiser = await context.Users.FirstOrDefaultAsync(u => u.Email == "ahmad@nexscholar.com");
        var trainer1 = await context.Users.FirstOrDefaultAsync(u => u.Email == "mikael@nexscholar.com");
        var trainer2 = await context.Users.FirstOrDefaultAsync(u => u.Email == "gave@nexscholar.com");

        if (organiser == null || trainer1 == null || trainer2 == null) return;

        var today = DateTime.UtcNow.Date;

        var sampleEvents = new List<Event>
        {
            new()
            {
                OrganiserId = organiser.UserId,
                TrainerId = trainer1.UserId,
                Title = "Thesis Formatting Clinic",
                Description = "Step-by-step guide to UTM thesis templates, citations, and formatting rules.",
                EventDate = today.AddDays(5),
                StartTime = new TimeSpan(15, 0, 0),
                EndTime = new TimeSpan(17, 30, 0),
                DeliveryMode = "Physical",
                Venue = "Meeting Room A, NexScholar Hub",
                Fee = 0.00m,
                Currency = "MYR",
                Capacity = 25,
                RegistrationDeadline = today.AddDays(4).AddHours(15),
                Status = "Published",
                CreatedAt = DateTime.UtcNow.AddDays(-4)
            },
            new()
            {
                OrganiserId = organiser.UserId,
                TrainerId = trainer2.UserId,
                Title = "Reference Management with Zotero",
                Description = "Organise academic references, PDFs, and Word bibliographies using Zotero.",
                EventDate = today.AddDays(8),
                StartTime = new TimeSpan(10, 0, 0),
                EndTime = new TimeSpan(13, 0, 0),
                DeliveryMode = "Hybrid",
                Venue = "Lab 1, NexScholar Hub",
                MeetingUrl = "https://meet.nexscholar.my/zotero-lab",
                Fee = 0.00m,
                Currency = "MYR",
                Capacity = 40,
                RegistrationDeadline = today.AddDays(7).AddHours(15),
                Status = "Published",
                CreatedAt = DateTime.UtcNow.AddDays(-3)
            },
            new()
            {
                OrganiserId = organiser.UserId,
                TrainerId = trainer1.UserId,
                Title = "Data Analysis with Python for Researchers",
                Description = "Hands-on introduction to pandas and matplotlib for cleaning and visualising research data.",
                EventDate = today.AddDays(14),
                StartTime = new TimeSpan(14, 0, 0),
                EndTime = new TimeSpan(17, 0, 0),
                DeliveryMode = "Online",
                MeetingUrl = "https://meet.nexscholar.my/python-research",
                Fee = 80.00m,
                Currency = "MYR",
                Capacity = 20,
                RegistrationDeadline = today.AddDays(12).AddHours(15),
                Status = "Published",
                CreatedAt = DateTime.UtcNow.AddDays(-2)
            },
            new()
            {
                OrganiserId = organiser.UserId,
                TrainerId = trainer2.UserId,
                Title = "Academic Presentation Skills",
                Description = "Design clear conference slides and handle viva Q&A with confidence.",
                EventDate = today.AddDays(21),
                StartTime = new TimeSpan(9, 30, 0),
                EndTime = new TimeSpan(12, 30, 0),
                DeliveryMode = "Physical",
                Venue = "Seminar Room 2, Level 3, NexScholar Hub",
                Fee = 30.00m,
                Currency = "MYR",
                Capacity = 20,
                RegistrationDeadline = today.AddDays(19).AddHours(15),
                Status = "Draft",
                CreatedAt = DateTime.UtcNow.AddDays(-1)
            },
            new()
            {
                OrganiserId = organiser.UserId,
                TrainerId = trainer2.UserId,
                Title = "Grant Proposal Writing",
                Description = "Structuring impactful research grant proposals and budgets.",
                EventDate = today.AddDays(2),
                StartTime = new TimeSpan(9, 0, 0),
                EndTime = new TimeSpan(13, 0, 0),
                DeliveryMode = "Physical",
                Venue = "Seminar Room 1, NexScholar Hub",
                Fee = 120.00m,
                Currency = "MYR",
                Capacity = 15,
                RegistrationDeadline = today.AddDays(-1),
                Status = "Closed",
                CreatedAt = DateTime.UtcNow.AddDays(-7)
            },
            new()
            {
                OrganiserId = organiser.UserId,
                TrainerId = trainer1.UserId,
                Title = "Statistics for Social Science Research",
                Description = "Core statistical tests and survey data interpretation using SPSS.",
                EventDate = today.AddDays(10),
                StartTime = new TimeSpan(9, 0, 0),
                EndTime = new TimeSpan(16, 0, 0),
                DeliveryMode = "Physical",
                Venue = "Auditorium, NexScholar Hub",
                Fee = 60.00m,
                Currency = "MYR",
                Capacity = 25,
                RegistrationDeadline = today.AddDays(8),
                Status = "Cancelled",
                CancellationReason = "Trainer unavailable due to schedule conflict. A new date will be announced.",
                CreatedAt = DateTime.UtcNow.AddDays(-6)
            }
        };

        context.Events.AddRange(sampleEvents);
        await context.SaveChangesAsync();
    }
}
