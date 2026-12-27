using Microsoft.EntityFrameworkCore;
using NexScholar.Web.Models;
using NexScholar.Web.Services;

namespace NexScholar.Web.Data;

public static class DbInitializer
{
    public static async Task SeedAsync(IServiceProvider services)//seed database with initial data untuk testing
    {
        using var scope = services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var authService = scope.ServiceProvider.GetRequiredService<AuthService>();

        await context.Database.MigrateAsync();//check database exists or not, if not create and migrate again

        if (!await context.Users.AnyAsync())//kalau ada user dalam database, tak payah seed lagi
        {
            var roles = await context.Roles.ToDictionaryAsync(r => r.RoleName, r => r.RoleId);//amik semua role dalam db untuk masukkan data

            var seedUsers = new List<(string FullName, string Email, string Role, string Password)>
            {
                ("MUHAMMAD ADAM ASHRAFF BIN ZAMRI", "adam@nexscholar.com", "Administrator", "12345678"),
                ("AHMAD WILDAN BIN MAZANI", "ahmad@nexscholar.com", "Organiser", "12345678"),
                ("MIKAEL HAQIMI BIN NAHAR JUNAIDI", "mikael@nexscholar.com", "Trainer", "12345678"),
                ("GAVENESH A/L BATUMALAI", "gave@nexscholar.com", "Trainer", "12345678"),
                ("KAVINESH REDDY A/L GOPALAKRISHNAN", "kavinesh@nexscholar.com", "Participant", "12345678")
            };

            foreach (var (fullName, email, role, password) in seedUsers)//loop untuk masukkan detail dalamm db
            {
                var user = new User
                {
                    RoleId = roles[role],
                    FullName = fullName,
                    Email = email,
                    Status = "Active",
                    CreatedAt = DateTime.UtcNow
                };
                user.PasswordHash = authService.HashPassword(user, password);
                context.Users.Add(user);
            }

            await context.SaveChangesAsync();//save changes to db
        }

        if (!await context.Notifications.AnyAsync())
        {
            var participant = await context.Users.FirstOrDefaultAsync(u => u.Email == "kavinesh@nexscholar.com");
            var trainer = await context.Users.FirstOrDefaultAsync(u => u.Email == "mikael@nexscholar.com");
            var organiser = await context.Users.FirstOrDefaultAsync(u => u.Email == "ahmad@nexscholar.com");

            var seededNotifications = new List<Notification>();

            if (participant != null)
            {
                seededNotifications.AddRange(new[]
                {
                    new Notification
                    {
                        UserId = participant.UserId,
                        Type = "Booking",
                        Message = "Your 10-minute seat hold for \"Research Writing Masterclass\" ended before a payment came in, so the seat was released.",
                        IsRead = false,
                        CreatedAt = DateTime.UtcNow.AddMinutes(-15)
                    },
                    new Notification
                    {
                        UserId = participant.UserId,
                        Type = "Booking",
                        Message = "A seat in \"Research Writing Masterclass\" is held for you for 10 minutes. Pay to confirm it.",
                        IsRead = false,
                        CreatedAt = DateTime.UtcNow.AddMinutes(-30)
                    },
                    new Notification
                    {
                        UserId = participant.UserId,
                        Type = "Refund",
                        Message = "Your refund of RM60.00 for \"Statistics for Social Science Research\" is completed (the workshop was cancelled).",
                        IsRead = true,
                        CreatedAt = DateTime.UtcNow.AddDays(-2)
                    },
                    new Notification
                    {
                        UserId = participant.UserId,
                        Type = "Cancellation",
                        Message = "\"Statistics for Social Science Research\" has been cancelled. Reason: The trainer is unavailable due to a medical emergency. A new date will be announced. Any payment will be refunded in full.",
                        IsRead = true,
                        CreatedAt = DateTime.UtcNow.AddDays(-2)
                    },
                    new Notification
                    {
                        UserId = participant.UserId,
                        Type = "Booking",
                        Message = "New learning material for \"Literature Review Strategies\": Session slides.",
                        IsRead = true,
                        CreatedAt = DateTime.UtcNow.AddDays(-3)
                    }
                });
            }

            if (trainer != null)
            {
                seededNotifications.Add(new Notification
                {
                    UserId = trainer.UserId,
                    Type = "Booking",
                    Message = "You have been assigned as the trainer for \"Research Writing Masterclass\".",
                    IsRead = false,
                    CreatedAt = DateTime.UtcNow.AddHours(-3)
                });
            }

            if (organiser != null)
            {
                seededNotifications.Add(new Notification
                {
                    UserId = organiser.UserId,
                    Type = "Queue",
                    Message = "There are currently 4 participants waiting in the queue for \"Research Writing Masterclass\".",
                    IsRead = false,
                    CreatedAt = DateTime.UtcNow.AddHours(-1)
                });
            }

            if (seededNotifications.Count > 0)
            {
                context.Notifications.AddRange(seededNotifications);
                await context.SaveChangesAsync();//save changes to db
            }
        }
    }
}