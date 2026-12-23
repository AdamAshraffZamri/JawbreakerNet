using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NexScholar.Web.Data;
using NexScholar.Web.Infrastructure;
using NexScholar.Web.Models;
using NexScholar.Web.Services;

namespace NexScholar.Web.Areas.Admin.Controllers;

/// <summary>M2-F7: cross-event review and platform summary.</summary>
[Area("Admin"), Authorize(Roles = RoleNames.Administrator)]
public class DashboardController(ReportService reports) : AppController
{
    public IActionResult Index() => View(reports.Review());
}

/// <summary>M1 / UC002: user and role management.</summary>
[Area("Admin"), Authorize(Roles = RoleNames.Administrator)]
public class UsersController(AccountService accounts, MockDataStore store) : AppController
{
    public IActionResult Index(string? role, string? q)
    {
        ViewBag.Role = role; ViewBag.Q = q;
        var users = accounts.All().AsEnumerable();
        if (!string.IsNullOrEmpty(role)) users = users.Where(u => store.RoleOf(u) == role);
        if (!string.IsNullOrWhiteSpace(q)) users = users.Where(u => u.FullName.Contains(q, StringComparison.OrdinalIgnoreCase) || u.Email.Contains(q, StringComparison.OrdinalIgnoreCase));
        return View(users.ToList());
    }

    [HttpGet]
    public IActionResult Create() => View("Edit", new UserInput());

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Create(UserInput input)
    {
        if (string.IsNullOrEmpty(input.Password)) ModelState.AddModelError(nameof(input.Password), "Enter a temporary password.");
        if (!ModelState.IsValid) return View("Edit", input);
        var error = accounts.Create(input);
        if (error != null) { ModelState.AddModelError(error.Contains("Email") ? nameof(input.Email) : "", error); return View("Edit", input); }
        Success($"Account created for {input.FullName} as {input.Role}.");
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public IActionResult Edit(int id)
    {
        User? u;
        lock (store.Gate) u = store.User(id);
        if (u == null) return NotFound();
        return View(new UserInput { UserId = u.UserId, FullName = u.FullName, Email = u.Email, Phone = u.Phone, Role = store.RoleOf(u) });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Edit(int id, UserInput input)
    {
        input.UserId = id;
        if (!ModelState.IsValid) return View(input);
        var error = accounts.Edit(input, CurrentUserId);
        if (error != null) { ModelState.AddModelError(error.Contains("Email") ? nameof(input.Email) : "", error); return View(input); }
        Success("Account saved. Role changes apply on the user's next request.");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult SetStatus(int id, UserStatus status)
    {
        var error = accounts.SetStatus(id, status, CurrentUserId);
        if (error != null) Error(error);
        else Success(status == UserStatus.Active ? "Account activated." : "Account deactivated. The user can no longer log in.");
        return RedirectToAction(nameof(Index));
    }
}

/// <summary>M5-F3: every gateway notification with its outcome.</summary>
[Area("Admin"), Authorize(Roles = RoleNames.Administrator)]
public class WebhooksController(MockDataStore store) : AppController
{
    public IActionResult Index(string? outcome)
    {
        ViewBag.Outcome = outcome;
        lock (store.Gate)
        {
            var q = store.WebhookEvents.AsEnumerable();
            if (Enum.TryParse<WebhookOutcome>(outcome, out var o)) q = q.Where(w => w.Outcome == o);
            return View(q.OrderByDescending(w => w.WebhookEventId).ToList());
        }
    }

    public IActionResult Details(int id)
    {
        WebhookEvent? w;
        lock (store.Gate) w = store.WebhookEvents.FirstOrDefault(x => x.WebhookEventId == id);
        return w == null ? NotFound() : View(w);
    }
}

/// <summary>M5-F8: refund records; failed refunds can be retried.</summary>
[Area("Admin"), Authorize(Roles = RoleNames.Administrator)]
public class RefundsController(MockDataStore store, RefundService refunds) : AppController
{
    public IActionResult Index()
    {
        lock (store.Gate) return View(store.Refunds.OrderByDescending(r => r.RefundId).ToList());
    }

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Retry(int id)
    {
        if (refunds.Retry(id)) Success($"Refund #{id} completed.");
        else Error($"Refund #{id} failed again. Is the gateway still failing? Check the Demo console switches.");
        return RedirectToAction(nameof(Index));
    }
}

[Area("Admin"), Authorize(Roles = RoleNames.Administrator)]
public class ReportsController(ReportService reports) : AppController
{
    public IActionResult Index() => View("~/Views/Shared/_FinanceReport.cshtml", reports.Finance());
}

/// <summary>Runs the project brief's demo scenario and failure cases.</summary>
[Area("Admin"), Authorize(Roles = RoleNames.Administrator)]
public class DemoController(DemoService demo) : AppController
{
    public IActionResult Index() => View(demo.Status());

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Run(string step)
    {
        var message = step switch
        {
            "expire" => demo.ExpireHold(),
            "paylate" => demo.PayLate(),
            "tamper" => demo.SendTampered(),
            "resend" => demo.Resend(),
            "close" => demo.CloseRegistration(),
            _ => "Unknown step.",
        };
        Info(message);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Switch(string name, bool value)
    {
        if (name == "offline") demo.SetGatewayOffline(value);
        if (name == "refundfail") demo.SetRefundsFail(value);
        Info("Gateway setting changed.");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Reset()
    {
        demo.Reset();
        Success("Demo data was reset to the starting state. The participant's 10-minute hold starts again now.");
        return RedirectToAction(nameof(Index));
    }
}
