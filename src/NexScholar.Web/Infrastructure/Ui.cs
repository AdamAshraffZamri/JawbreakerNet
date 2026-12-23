using Microsoft.AspNetCore.Mvc;
using NexScholar.Web.Models;
using NexScholar.Web.Services;

namespace NexScholar.Web.Infrastructure;

/// <summary>Maps statuses to Bootstrap classes and plain-word labels for the views.</summary>
public static class Ui
{
    public static string Badge(BookingStatus s) => s switch
    {
        BookingStatus.Confirmed => "text-bg-success",
        BookingStatus.Held => "text-bg-warning",
        BookingStatus.Queued => "text-bg-info",
        BookingStatus.Expired => "text-bg-secondary",
        BookingStatus.Cancelled => "text-bg-dark",
        BookingStatus.LeftQueue => "text-bg-secondary",
        BookingStatus.Unplaced => "text-bg-secondary",
        _ => "text-bg-light",
    };

    public static string Label(BookingStatus s) => s switch
    {
        BookingStatus.Held => "Seat held",
        BookingStatus.Queued => "In queue",
        BookingStatus.LeftQueue => "Left queue",
        _ => s.ToString(),
    };

    public static string Badge(EventStatus s) => s switch
    {
        EventStatus.Draft => "text-bg-secondary",
        EventStatus.Published => "text-bg-success",
        EventStatus.Closed => "text-bg-warning",
        EventStatus.Cancelled => "text-bg-danger",
        EventStatus.Completed => "text-bg-primary",
        _ => "text-bg-light",
    };

    public static string Label(EventStatus s) => s switch
    {
        EventStatus.Published => "Open",
        EventStatus.Closed => "Registration closed",
        _ => s.ToString(),
    };

    public static string Badge(PaymentStatus s) => s switch
    {
        PaymentStatus.Succeeded => "text-bg-success",
        PaymentStatus.Pending => "text-bg-warning",
        PaymentStatus.Refunded => "text-bg-info",
        PaymentStatus.Declined or PaymentStatus.Failed => "text-bg-danger",
        _ => "text-bg-secondary",
    };

    public static string Badge(RefundStatus s) => s switch
    {
        RefundStatus.Completed => "text-bg-success",
        RefundStatus.Pending => "text-bg-warning",
        _ => "text-bg-danger",
    };

    public static string Badge(WebhookOutcome s) => s switch
    {
        WebhookOutcome.Accepted => "text-bg-success",
        WebhookOutcome.Duplicate => "text-bg-warning",
        _ => "text-bg-danger",
    };

    public static string Reason(RefundReason r) => WebhookService.Describe(r);

    public static string Percent(int part, int whole) =>
        whole <= 0 ? "0" : Math.Min(100, part * 100.0 / whole).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);

    public static string Stars(double? rating) => rating == null ? "No ratings" : $"{rating:0.0} / 5";

    public static string Where(Event e) => e.DeliveryMode switch
    {
        DeliveryMode.Online => "Online",
        DeliveryMode.Hybrid => $"{e.Venue} + online",
        _ => e.Venue ?? "",
    };
}

/// <summary>Base controller: one-line flash messages shown by the layout.</summary>
public abstract class AppController : Controller
{
    protected void Success(string message) => TempData["Success"] = message;
    protected void Error(string message) => TempData["Error"] = message;
    protected void Info(string message) => TempData["Info"] = message;
    protected int CurrentUserId => User.UserId();
}
