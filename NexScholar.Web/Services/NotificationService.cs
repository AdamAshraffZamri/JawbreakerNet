using Microsoft.EntityFrameworkCore;
using NexScholar.Web.Data;
using NexScholar.Web.Models;

namespace NexScholar.Web.Services;

public class NotificationService
{
    private readonly AppDbContext _context;// db context untuk handle database operations

    // constructor untuk inject db context
    public NotificationService(AppDbContext context) => _context = context;

    // method untuk queries semua notification untuk current user based on userId
    public Task<List<Notification>> GetForUserAsync(int currentUserId) =>
        _context.Notifications
            .Where(n => n.UserId == currentUserId)
            .OrderByDescending(n => n.CreatedAt)
            .ToListAsync();

    // additional method untuk mark each notif sebagai dah baca
    public async Task<string> MarkAsReadAsync(int currentUserId, int notificationId)
    {
        var notif = await _context.Notifications.FindAsync(notificationId);
        if (notif == null) return "NotFound";
        if (notif.UserId != currentUserId) return "Forbidden";

        notif.IsRead = true;
        await _context.SaveChangesAsync();
        return "Ok";
    }

    // additional method untuk create notification
    public async Task CreateAsync(int userId, int? bookingId, string type, string message)
    {
        _context.Notifications.Add(new Notification
        {
            UserId = userId,
            BookingId = bookingId,
            Type = type,
            Message = message,
            IsRead = false,
            CreatedAt = DateTime.UtcNow
        });
        await _context.SaveChangesAsync();
    }

    // additional method untuk tunjuk berapa notif tak baca lagi
    public async Task<int> GetUnreadCountAsync(int userId)
    {
        return await _context.Notifications
            .CountAsync(n => n.UserId == userId && !n.IsRead);
    }

    // additional method untuk mark semua notif dah baca
    public async Task MarkAllAsReadAsync(int userId)
    {
        var unread = await _context.Notifications
            .Where(n => n.UserId == userId && !n.IsRead)
            .ToListAsync();

        if (unread.Count == 0) return;

        foreach (var n in unread)
            n.IsRead = true;

        await _context.SaveChangesAsync();
    }
}