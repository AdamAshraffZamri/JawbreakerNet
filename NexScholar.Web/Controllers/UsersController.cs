using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using NexScholar.Web.Data;
using NexScholar.Web.Services;
using NexScholar.Web.ViewModels;

namespace NexScholar.Web.Controllers;

// for admin to manage users
[Authorize(Roles = "Administrator")]
public class UsersController : Controller
{
    private readonly UserService _userService;//service untuk handle user management
    private readonly AppDbContext _context;//service untuk handle database context

    // constructor for users controller, inject the required services
    public UsersController(UserService userService, AppDbContext context)
    {
        _userService = userService;
        _context = context;
    }

    // helper method untuk dapatkan admin id
    private int GetCurrentAdminId() => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [HttpGet]// display all users
    public async Task<IActionResult> Index()
    {
        var users = await _userService.GetAllUsersAsync();
        ViewBag.Roles = await _context.Roles
            .Select(r => new SelectListItem(r.RoleName, r.RoleId.ToString()))
            .ToListAsync();
        return View(users);
    }

    [HttpPost, ValidateAntiForgeryToken]// handle submission form to save user
    public async Task<IActionResult> SaveUser(UserManageViewModel model)
    {
        if (!ModelState.IsValid)
        {
            TempData["ErrorMessage"] = "Please fill in all required fields correctly.";
            return RedirectToAction(nameof(Index));
        }

        var (success, message) = await _userService.SaveUserByAdminAsync(GetCurrentAdminId(), model);
        TempData[success ? "SuccessMessage" : "ErrorMessage"] = message;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]// handle submission form to toggle user status active or inactive
    public async Task<IActionResult> ToggleStatus(int userId)
    {
        var (success, message) = await _userService.ToggleStatusAsync(GetCurrentAdminId(), userId);
        TempData[success ? "SuccessMessage" : "ErrorMessage"] = message;
        return RedirectToAction(nameof(Index));
    }
}