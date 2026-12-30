using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NexScholar.Web.Data;
using NexScholar.Web.Infrastructure;
using NexScholar.Web.Models;
using NexScholar.Web.Services;

namespace NexScholar.Web.Controllers;

/// <summary>M1 / UC001: login, register, profile.</summary>
public class AccountController(AccountService accounts, MockDataStore store) : AppController
{
    [HttpGet]
    public IActionResult Login(string? returnUrl) => View(new LoginInput { ReturnUrl = returnUrl });

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginInput input)
    {
        if (!ModelState.IsValid) return View(input);
        var (user, error) = accounts.Login(input.Email, input.Password);
        if (user == null)
        {
            ModelState.AddModelError("", error!);
            return View(input);
        }
        await SignIn(user);
        if (!string.IsNullOrEmpty(input.ReturnUrl) && Url.IsLocalUrl(input.ReturnUrl)) return LocalRedirect(input.ReturnUrl);
        return RedirectToAction("Index", "Home");
    }

    /// <summary>Prototype shortcut: one click on a test account on the login page.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> QuickLogin(string email, string? returnUrl)
    {
        User? user;
        lock (store.Gate) user = store.Users.FirstOrDefault(u => u.Email == email && u.Status == UserStatus.Active);
        if (user == null) { Error("That test account is not available."); return RedirectToAction(nameof(Login)); }
        await SignIn(user);
        if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl)) return LocalRedirect(returnUrl);
        return RedirectToAction("Index", "Home");
    }

    [HttpGet]
    public IActionResult Register() => View(new RegisterInput());

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Register(RegisterInput input)
    {
        if (!ModelState.IsValid) return View(input);
        var error = accounts.Register(input);
        if (error != null)
        {
            ModelState.AddModelError(nameof(input.Email), error);
            return View(input);
        }
        Success("Your account is ready. Log in to continue.");
        return RedirectToAction(nameof(Login));
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToAction("Index", "Home");
    }

    [HttpGet, Authorize]
    public IActionResult Profile()
    {
        User user;
        lock (store.Gate) user = store.User(CurrentUserId)!;
        ViewBag.User = user;
        ViewBag.Role = store.RoleOf(user);
        return View(new ProfileInput { FullName = user.FullName, Phone = user.Phone });
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize]
    public async Task<IActionResult> Profile(ProfileInput input)
    {
        var user = store.User(CurrentUserId)!;
        if (!ModelState.IsValid)
        {
            ViewBag.User = user;
            ViewBag.Role = store.RoleOf(user);
            return View(input);
        }
        accounts.UpdateProfile(CurrentUserId, input);
        await SignIn(user); // refresh the name shown in the menu
        Success("Your profile was saved.");
        return RedirectToAction(nameof(Profile));
    }

    public IActionResult AccessDenied()
    {
        Response.StatusCode = 403;
        return View();
    }

    private async Task SignIn(User user)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.UserId.ToString()),
            new(ClaimTypes.Name, user.FullName),
            new(ClaimTypes.Email, user.Email),
            new(ClaimTypes.Role, store.RoleOf(user)),
        };
        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));
    }
}

[Authorize]
public class NotificationsController(NotificationService notifications) : AppController
{
    public IActionResult Index() => View(notifications.For(CurrentUserId));

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Read(int id)
    {
        notifications.MarkRead(CurrentUserId, id);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult ReadAll()
    {
        notifications.MarkAllRead(CurrentUserId);
        return RedirectToAction(nameof(Index));
    }
}
