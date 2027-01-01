using Microsoft.EntityFrameworkCore;
using NexScholar.Web.Models;

namespace NexScholar.Web.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }
    public DbSet<Role> Roles => Set<Role>();//set method
    public DbSet<User> Users => Set<User>();//set method
    public DbSet<Notification> Notifications => Set<Notification>();//set method

    // Module 6 (dengan temporary Event/Booking stubs for M2/M3)
    public DbSet<Event> Events => Set<Event>();
    public DbSet<Booking> Bookings => Set<Booking>();
    public DbSet<Material> Materials => Set<Material>();
    public DbSet<Attendance> Attendances => Set<Attendance>();
    public DbSet<Feedback> Feedbacks => Set<Feedback>();
    public DbSet<Certificate> Certificates => Set<Certificate>();

    // Module 3 (duirng migrations, make a SeatHolds table and a Payments table)
    public DbSet<SeatHold> SeatHolds => Set<SeatHold>();
    public DbSet<Payment> Payments => Set<Payment>();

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

        // Module 2 & 6 Event configuration (keep Restrict on both User FKs to avoid multiple cascade paths)
        modelBuilder.Entity<Event>(e =>
        {
            e.Property(x => x.Fee).HasColumnType("decimal(10,2)");
            e.Property(x => x.Currency).HasColumnType("char(3)").HasDefaultValue("MYR");
            e.Property(x => x.Capacity).HasDefaultValue(30);
            e.HasOne(x => x.Organiser).WithMany().HasForeignKey(x => x.OrganiserId).OnDelete(DeleteBehavior.Restrict);//restrict delete sebab it protects important past history 
            e.HasOne(x => x.Trainer).WithMany().HasForeignKey(x => x.TrainerId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Booking>(e =>
        {
            e.HasIndex(x => x.BookingRef).IsUnique();
            e.HasIndex(x => x.QrToken).IsUnique();
            e.HasOne(x => x.Event).WithMany(y => y.Bookings).HasForeignKey(x => x.EventId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Participant).WithMany().HasForeignKey(x => x.ParticipantId).OnDelete(DeleteBehavior.Restrict);

            //Module 3: One active booking for every participant per workshop
            e.HasIndex(x => new { x.EventId, x.ParticipantId }).IsUnique().HasFilter("[Status] IN ('Held', 'Queued', 'Confirmed')");
        });

        // Module 3
        //the expiry job searches in SeatHold
        //indexing for searching faster
        modelBuilder.Entity<SeatHold>(e =>
        {
            e.HasOne(x => x.Booking).WithMany(y => y.SeatHolds).HasForeignKey(x => x.BookingId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.Status, x.ExpiresAt }); // the expiry job searches by these two
        });

        // Module 3 
        //the expiry job searches in Payment
        //indexing for searching faster
        modelBuilder.Entity<Payment>(e =>
        {
            e.Property(x => x.Amount).HasColumnType("decimal(10,2)");
            e.Property(x => x.Currency).HasColumnType("char(3)");
            e.HasIndex(x => x.GatewayTxnId).IsUnique().HasFilter("[GatewayTxnId] IS NOT NULL"); //this is the one stios a repeated webhook from trying new payment
            e.HasOne(x => x.Booking).WithMany(y => y.Payments).HasForeignKey(x => x.BookingId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Material>(e =>
        {
            e.HasOne(x => x.Event).WithMany(y => y.Materials).HasForeignKey(x => x.EventId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Uploader).WithMany().HasForeignKey(x => x.UploadedBy).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Attendance>(e =>
        {
            e.HasIndex(x => x.BookingId).IsUnique();
            e.HasOne(x => x.Booking).WithOne(y => y.Attendance).HasForeignKey<Attendance>(x => x.BookingId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Scanner).WithMany().HasForeignKey(x => x.ScannedBy).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Feedback>(e =>
        {
            e.HasIndex(x => x.BookingId).IsUnique();
            e.HasOne(x => x.Booking).WithOne(y => y.Feedback).HasForeignKey<Feedback>(x => x.BookingId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Certificate>(e =>
        {
            e.HasIndex(x => x.CertificateCode).IsUnique();
            e.HasIndex(x => x.BookingId).IsUnique();
            e.HasOne(x => x.Booking).WithOne(y => y.Certificate).HasForeignKey<Certificate>(x => x.BookingId).OnDelete(DeleteBehavior.Cascade);
        });

            
}
}
