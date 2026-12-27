using Microsoft.EntityFrameworkCore;
using NexScholar.Web.Data;
using NexScholar.Web.Models;
using NexScholar.Web.ViewModels;

namespace NexScholar.Web.Services;

public class UserService
{
    private readonly AppDbContext _context;
    private readonly AuthService _authService;

    public UserService(AppDbContext context, AuthService authService)
    {
        _context = context;
        _authService = authService;
    }

    public Task<List<User>> GetAllUsersAsync() =>
        _context.Users.Include(u => u.Role).OrderBy(u => u.FullName).ToListAsync();

    public Task<User?> GetByIdAsync(int userId) =>
        _context.Users.Include(u => u.Role).FirstOrDefaultAsync(u => u.UserId == userId);

    public async Task<(bool Success, string Message)> UpdateOwnProfileAsync(int currentUserId, ProfileViewModel model)
    {
        var user = await _context.Users.FindAsync(currentUserId);
        if (user == null) return (false, "User not found.");

        user.FullName = model.FullName.Trim();
        user.Phone = model.Phone?.Trim();

        if (!string.IsNullOrWhiteSpace(model.NewPassword))
            user.PasswordHash = _authService.HashPassword(user, model.NewPassword);

        await _context.SaveChangesAsync();
        return (true, "Profile updated successfully.");
    }

    public async Task<(bool Success, string Message)> SaveUserByAdminAsync(int currentAdminId, UserManageViewModel model)
    {
        var email = model.Email.Trim();

        if (model.UserId == currentAdminId && model.Status == "Inactive")
            return (false, "You cannot deactivate your own account.");

        var emailTaken = await _context.Users
            .AnyAsync(u => u.Email == email && u.UserId != model.UserId);
        if (emailTaken)
            return (false, "Email already in use.");

        if (model.UserId == null)
        {
            if (string.IsNullOrWhiteSpace(model.TempPassword))
                return (false, "Temporary password is required for new accounts.");

            var user = new User
            {
                FullName = model.FullName.Trim(),
                Email = email,
                Phone = model.Phone?.Trim(),
                RoleId = model.RoleId,
                Status = model.Status,
                CreatedAt = DateTime.UtcNow
            };
            user.PasswordHash = _authService.HashPassword(user, model.TempPassword);
            _context.Users.Add(user);
        }
        else
        {
            var user = await _context.Users.FindAsync(model.UserId.Value);
            if (user == null) return (false, "User not found.");

            user.FullName = model.FullName.Trim();
            user.Email = email;
            user.Phone = model.Phone?.Trim();
            user.RoleId = model.RoleId;
            user.Status = model.Status;

            if (!string.IsNullOrWhiteSpace(model.TempPassword))
                user.PasswordHash = _authService.HashPassword(user, model.TempPassword);
        }

        await _context.SaveChangesAsync();
        return (true, "User saved successfully.");
    }

    public async Task<(bool Success, string Message)> ToggleStatusAsync(int currentAdminId, int targetUserId)
    {
        if (targetUserId == currentAdminId)
            return (false, "You cannot deactivate your own account.");

        var user = await _context.Users.FindAsync(targetUserId);
        if (user == null) return (false, "User not found.");

        user.Status = user.Status == "Active" ? "Inactive" : "Active";
        await _context.SaveChangesAsync();
        return (true, $"User status changed to {user.Status}.");
    }
}