using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NexScholar.Web.Data;
using NexScholar.Web.Services;

namespace NexScholar.Web.Controllers;

// TEST PAGE ONLY, until M4 (gateway) and M5 (payments) are merged.
// It pretends to be the gateway and calls the M3 methods the same way M5 will (guide Step 4c).
// Works only while appsettings.json has "PaymentGateway": { "UseFake": true }.
// Delete this file and Views/DevPayment when the real gateway is in.
[Authorize(Roles = "Participant")]
public class DevPaymentController : Controller
{
    private readonly AppDbContext _db;
    private readonly SeatHoldService _holds;
    private readonly QueueService _queue;
    private readonly IRefundService _refunds;
    private readonly bool _enabled;

    public DevPaymentController(AppDbContext db, SeatHoldService holds, QueueService queue,
        IRefundService refunds, IConfiguration config)
    {
        _db = db;
        _holds = holds;
        _queue = queue;
        _refunds = refunds;
        _enabled = config.GetValue<bool>("PaymentGateway:UseFake");
    }

    private int CurrentUserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    // GET /DevPayment/Pay?bookingRef=... : the fake checkout page
    public async Task<IActionResult> Pay(string bookingRef)
    {
        if (!_enabled) return NotFound();

        var booking = await _db.Bookings.AsNoTracking()
            .Include(b => b.Event)
            .Include(b => b.Payments)
            .FirstOrDefaultAsync(b => b.BookingRef == bookingRef && b.ParticipantId == CurrentUserId);
        if (booking == null) return NotFound();

        return View(booking);
    }

    // POST /DevPayment/Pay : outcome is "success", "declined" or "failed"
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Pay(string bookingRef, string outcome)
    {
        if (!_enabled) return NotFound();

        var booking = await _db.Bookings
            .Include(b => b.Payments)
            .FirstOrDefaultAsync(b => b.BookingRef == bookingRef && b.ParticipantId == CurrentUserId);
        if (booking == null) return NotFound();

        var payment = booking.Payments.FirstOrDefault(p => p.Status == "Pending");
        if (payment == null)
        {
            TempData["ErrorMessage"] = "There is no payment waiting for this booking.";
            return RedirectToAction("Details", "Registration", new { id = booking.BookingId });
        }

        var now = DateTime.UtcNow;
        var isQueue = booking.Status == "Queued";

        // What M5 does: save the payment result first
        payment.Status = outcome switch { "success" => "Succeeded", "declined" => "Declined", _ => "Failed" };
        if (outcome == "success")
        {
            payment.GatewayTxnId = "FAKE-" + Guid.NewGuid().ToString("N");
            payment.PaidAt = now;
        }
        await _db.SaveChangesAsync();

        // Then call M3, exactly as the Step 4c table says
        string message;
        if (outcome == "success" && !isQueue)
        {
            var result = await _holds.ConfirmPaidHoldAsync(booking.BookingId);
            if (result == "TooLate")
            {
                await RefundLateAsync(payment.PaymentId, booking.BookingId);
                message = "Payment arrived after your hold ended, so it will be refunded.";
            }
            else
            {
                message = "Payment successful. Your booking is confirmed.";
            }
        }
        else if (outcome == "success")
        {
            if (await _queue.AddPaidToQueueAsync(booking.BookingId, now))
            {
                message = "Payment successful. You are in the queue.";
            }
            else
            {
                await RefundLateAsync(payment.PaymentId, booking.BookingId);
                message = "The queue had already closed, so your payment will be refunded.";
            }
        }
        else if (!isQueue)
        {
            // UC005 Alt flow 2: a declined or failed payment ends the hold at once
            await _holds.ReleaseHoldAsync(booking.BookingId,
                "Your payment did not go through, so your seat hold has ended.");
            message = "Payment " + outcome + ". Your seat hold has ended.";
        }
        else
        {
            // UC006 Alt flow 2: nothing changes, the participant can try again
            message = "Payment " + outcome + ". Your queue payment is not finished yet.";
        }

        TempData[outcome == "success" && !message.Contains("refunded") ? "SuccessMessage" : "ErrorMessage"] = message;
        return RedirectToAction("Details", "Registration", new { id = booking.BookingId });
    }

    private async Task RefundLateAsync(int paymentId, int bookingId)
    {
        await _db.Payments.Where(p => p.PaymentId == paymentId)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.Status, "Refunded"));
        await _refunds.RefundBookingAsync(bookingId, "LatePayment");
    }
}
