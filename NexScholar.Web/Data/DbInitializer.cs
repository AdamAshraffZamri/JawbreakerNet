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

        if (await context.Users.AnyAsync())//kalau ada user dalam database, tak payah seed lagi
            return;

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
}