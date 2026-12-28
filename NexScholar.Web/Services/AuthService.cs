using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using NexScholar.Web.Data;
using NexScholar.Web.Models;
using NexScholar.Web.ViewModels;

namespace NexScholar.Web.Services;

public class AuthService
{
    private readonly AppDbContext _context;
    private readonly PasswordHasher<User> _hasher = new();

    public AuthService(AppDbContext context) => _context = context;

    public async Task<User?> ValidateCredentialsAsync(string email, string password)
    {
        var user = await _context.Users
            .Include(u => u.Role)
            .FirstOrDefaultAsync(u => u.Email == email.Trim());

        if (user == null || user.Status != "Active")
            return null;

        var result = _hasher.VerifyHashedPassword(user, user.PasswordHash, password);
        return result == PasswordVerificationResult.Failed ? null : user;
    }

    public async Task<(bool Success, string Message)> RegisterParticipantAsync(RegisterViewModel model)
    {
        var email = model.Email.Trim();
        if (await _context.Users.AnyAsync(u => u.Email == email))
            return (false, "Email is not available.");

        var participantRole = await _context.Roles.FirstAsync(r => r.RoleName == "Participant");

        var user = new User
        {
            RoleId = participantRole.RoleId,
            FullName = model.FullName.Trim(),
            Email = email,
            Status = "Active",
            CreatedAt = DateTime.UtcNow
        };
        user.PasswordHash = _hasher.HashPassword(user, model.Password);

        _context.Users.Add(user);
        await _context.SaveChangesAsync();
        return (true, "Account created. Please log in.");
    }

    public string HashPassword(User user, string plainText) => _hasher.HashPassword(user, plainText);
}