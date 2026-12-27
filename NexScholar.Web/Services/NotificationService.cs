using Microsoft.EntityFrameworkCore;
using NexScholar.Web.Data;
using NexScholar.Web.Models;

namespace NexScholar.Web.Services;

public class NotificationService
{
    private readonly AppDbContext _context;

    public NotificationService(AppDbContext context) => _context = context;

    public Task<List<Notification>> GetForUserAsync(int currentUserId) =>
        _context.Notifications
            .Where(n => n.UserId == currentUserId)
            .OrderByDescending(n => n.CreatedAt)
            .ToListAsync();

    public async Task<string> MarkAsReadAsync(int currentUserId, int notificationId)
    {
        var notif = await _context.Notifications.FindAsync(notificationId);
        if (notif == null) return "NotFound";
        if (notif.UserId != currentUserId) return "Forbidden";

        notif.IsRead = true;
        await _context.SaveChangesAsync();
        return "Ok";
    }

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
}