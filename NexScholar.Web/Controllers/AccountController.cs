using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NexScholar.Web.Models;
using NexScholar.Web.Services;
using NexScholar.Web.ViewModels;
using System.Security.Claims;

namespace NexScholar.Web.Controllers;

public class AccountController : Controller
{
    private readonly AuthService _authService;//service untuk handle authentication
    private readonly UserService _userService;//service untuk handle user management
    private readonly NotificationService _notificationService;//service untuk handle notification management

    // constructor for account controller, inject the required services
    public AccountController(
        AuthService authService,
        UserService userService,
        NotificationService notificationService)
    {
        _authService = authService;
        _userService = userService;
        _notificationService = notificationService;
    }
    // helper method to get current id 
    private int GetCurrentUserId() => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [HttpGet]//display login page
    public IActionResult Login() => View();

    [HttpPost, ValidateAntiForgeryToken]//handle submission form for login
    public async Task<IActionResult> Login(LoginViewModel model)
    {
        if (!ModelState.IsValid)
            return View(model);

        var user = await _authService.ValidateCredentialsAsync(model.Email, model.Password);
        if (user == null)
        {
            ModelState.AddModelError(string.Empty, "Invalid email or password.");
            return View(model);
        }

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.UserId.ToString()),
            new(ClaimTypes.Name, user.FullName),
            new(ClaimTypes.Email, user.Email),
            new(ClaimTypes.Role, user.Role.RoleName)
        };

        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(identity));

        return RedirectToRoleDashboard(user.Role.RoleName);
    }

    [HttpGet]//display register page
    public IActionResult Register() => View();

    [HttpPost, ValidateAntiForgeryToken]//handle submission form for registration
    public async Task<IActionResult> Register(RegisterViewModel model)
    {
        if (!ModelState.IsValid)
            return View(model);

        var (success, message) = await _authService.RegisterParticipantAsync(model);
        if (!success)
        {
            ModelState.AddModelError(nameof(model.Email), message);
            return View(model);
        }

        TempData["SuccessMessage"] = message;
        return RedirectToAction(nameof(Login));
    }

    [HttpPost, Authorize, ValidateAntiForgeryToken]//handle logout request
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);//
        return RedirectToAction(nameof(Login));
    }

    [HttpGet, Authorize]//display profile page
    public async Task<IActionResult> Profile()
    {
        var user = await _userService.GetByIdAsync(GetCurrentUserId());
        if (user == null) return NotFound();

        ViewBag.Email = user.Email;
        ViewBag.RoleName = user.Role.RoleName;
        ViewBag.CreatedAt = user.CreatedAt;

        return View(new ProfileViewModel
        {
            FullName = user.FullName,
            Phone = user.Phone
        });
    }

    [HttpPost, Authorize, ValidateAntiForgeryToken]//handle submission form for profile update
    public async Task<IActionResult> Profile(ProfileViewModel model)
    {
        var currentUserId = GetCurrentUserId();
        var user = await _userService.GetByIdAsync(currentUserId);
        if (user == null) return NotFound();

        ViewBag.Email = user.Email;
        ViewBag.RoleName = user.Role.RoleName;
        ViewBag.CreatedAt = user.CreatedAt;

        if (!ModelState.IsValid)
            return View(model);

        var (success, message) = await _userService.UpdateOwnProfileAsync(currentUserId, model);
        if (!success)
        {
            ModelState.AddModelError(string.Empty, message);
            return View(model);
        }

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.UserId.ToString()),
            new(ClaimTypes.Name, model.FullName),
            new(ClaimTypes.Email, user.Email),
            new(ClaimTypes.Role, user.Role.RoleName)
        };

        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(identity));

        TempData["SuccessMessage"] = message;
        return RedirectToAction(nameof(Profile));
    }

    [HttpGet, Authorize]//display notification page
    public async Task<IActionResult> Notifications()
    {
        var list = await _notificationService.GetForUserAsync(GetCurrentUserId());
        return View(list);
    }

    [HttpPost, Authorize, ValidateAntiForgeryToken]//handle request untuk mark as read
    public async Task<IActionResult> MarkNotificationRead(int notificationId)
    {
        var result = await _notificationService.MarkAsReadAsync(GetCurrentUserId(), notificationId);
        if (result == "NotFound") return NotFound();
        if (result == "Forbidden") return Forbid();

        return RedirectToAction(nameof(Notifications));
    }

    [HttpGet]//display access denied page kalau user try masuk page yang takde permission
    public IActionResult AccessDenied() => View();

    //helper method untuk RBAC dashboard
    private IActionResult RedirectToRoleDashboard(string roleName) => roleName switch
    {
        "Administrator" => RedirectToAction("Index", "Users"),
        "Organiser" => RedirectToAction("Index", "Home"),
        "Trainer" => RedirectToAction("Index", "Home"),
        _ => RedirectToAction("Index", "Home")
    };

    // helper method untuk mark all as read
    [HttpPost, Authorize, ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkAllNotificationsRead()
    {
        await _notificationService.MarkAllAsReadAsync(GetCurrentUserId());
        return RedirectToAction(nameof(Notifications));
    }
}