using Microsoft.EntityFrameworkCore;
using NexScholar.Web.Models;

namespace NexScholar.Web.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) {}
    public DbSet<Role> Roles => Set<Role>();//set method
    public DbSet<User> Users => Set<User>();//set method
    public DbSet<Notification> Notifications => Set<Notification>();//set method

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Role>(e =>
        {
            e.HasIndex(x => x.RoleName).IsUnique();
            e.HasData(
                new Role { RoleId = 1, RoleName = "Administrator" },
                new Role { RoleId = 2, RoleName = "Organiser" },
                new Role { RoleId = 3, RoleName = "Trainer" },
                new Role { RoleId = 4, RoleName = "Participant" });
        });

        modelBuilder.Entity<User>(e =>
        {
            e.HasIndex(x => x.Email).IsUnique();
            e.HasOne(x => x.Role)
            .WithMany(y => y.Users)
            .HasForeignKey(x => x.RoleId)
            .OnDelete(DeleteBehavior.Restrict);//elak cascade delete
        });

        modelBuilder.Entity<Notification>(e =>
        {
            e.HasOne(x => x.User)
            .WithMany(y => y.Notifications)
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);//cascade delete sebab kalau user delete, notification dia pun delete
        });
    }
}
