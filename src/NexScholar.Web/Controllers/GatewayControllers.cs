using Microsoft.AspNetCore.Mvc;
using NexScholar.Web.Data;
using NexScholar.Web.Infrastructure;
using NexScholar.Web.Services;

namespace NexScholar.Web.Controllers;

/// <summary>
/// M4: the gateway's own hosted checkout pages. They use a separate layout and never
/// read NexScholar booking data, only the gateway's PaymentSessions.
/// </summary>
[Route("gateway")]
public class GatewayController(MockGatewayService gateway) : AppController
{
    [HttpGet("checkout/{id}")]
    public IActionResult Checkout(string id)
    {
        var session = gateway.Session(id);
        if (session == null) return NotFound();
        if (session.Status != Models.SessionStatus.Open) return RedirectToAction(nameof(Result), new { id });
        return View(session);
    }

    [HttpPost("checkout/{id}"), ValidateAntiForgeryToken]
    public IActionResult Pay(string id, string cardNumber, string? cardName, string? expiry, string? cvv)
    {
        var (_, error) = gateway.Pay(id, cardNumber ?? "");
        if (error != null)
        {
            Error(error);
            return RedirectToAction(nameof(Checkout), new { id });
        }
        return RedirectToAction(nameof(Result), new { id });
    }

    [HttpGet("result/{id}")]
    public IActionResult Result(string id)
    {
        var session = gateway.Session(id);
        if (session == null) return NotFound();
        ViewBag.Txn = gateway.TransactionFor(id);
        return View(session);
    }
}

/// <summary>M5-F1: webhook endpoint for gateway notifications.</summary>
[ApiController]
[Route("webhooks")]
public class WebhooksController(WebhookService webhooks) : ControllerBase
{
    [HttpPost("gateway")]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> Gateway()
    {
        using var reader = new StreamReader(Request.Body);
        var body = await reader.ReadToEndAsync();
        var log = webhooks.Receive(body, Request.Headers[Signature.Header].FirstOrDefault());
        return log.Outcome == Models.WebhookOutcome.Rejected
            ? BadRequest(new { outcome = log.Outcome.ToString(), reason = log.RejectionReason })
            : Ok(new { outcome = log.Outcome.ToString() });
    }
}
