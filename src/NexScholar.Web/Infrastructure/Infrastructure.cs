using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Mvc.Filters;
using NexScholar.Web.Services;

namespace NexScholar.Web.Infrastructure;

/// <summary>Values from appsettings.json > NexScholar (SRS 2.5.2 Maintainability).</summary>
public class NexScholarOptions
{
    public int HoldMinutes { get; set; } = 10;
    public int QueueRefreshSeconds { get; set; } = 5;
    public int HoldPageRefreshSeconds { get; set; } = 15;
    public int ReminderHoursBefore { get; set; } = 24;
    public string Currency { get; set; } = "MYR";
    public string WebhookSecret { get; set; } = "";
}

/// <summary>All times in the prototype are Malaysia time (UTC+8).</summary>
public static class Clock
{
    private static readonly TimeZoneInfo Myt = FindZone();
    public static DateTime Now => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Myt);
    public static DateOnly Today => DateOnly.FromDateTime(Now);

    private static TimeZoneInfo FindZone()
    {
        foreach (var id in new[] { "Asia/Kuala_Lumpur", "Singapore Standard Time" })
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); } catch { }
        }
        return TimeZoneInfo.CreateCustomTimeZone("MYT", TimeSpan.FromHours(8), "MYT", "MYT");
    }
}

public static class Codes
{
    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    /// <summary>Random, hard-to-guess code such as 8F3K-Q2LM.</summary>
    public static string Random(int groups = 2, int groupLength = 4)
    {
        var parts = new string[groups];
        for (int g = 0; g < groups; g++)
        {
            var chars = new char[groupLength];
            for (int i = 0; i < groupLength; i++) chars[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
            parts[g] = new string(chars);
        }
        return string.Join("-", parts);
    }
}

public static class ClaimsExtensions
{
    public static int UserId(this ClaimsPrincipal user) =>
        int.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;
}

public static class Format
{
    public static string Money(decimal amount, string currency = "MYR") =>
        currency == "MYR" ? $"RM{amount:N2}" : $"{currency} {amount:N2}";
    public static string Fee(decimal fee) => fee == 0 ? "Free" : Money(fee);
    public static string DateTime(DateTime t) => t.ToString("d MMM yyyy, h:mm tt");
    public static string Time(DateTime t) => t.ToString("h:mm tt");
}

/// <summary>
/// Stands in for the 30-second background worker: before each MVC action it releases
/// expired holds, closes registration at the deadline and creates event reminders.
/// </summary>
public class SweepFilter(SweepService sweep) : IActionFilter
{
    public void OnActionExecuting(ActionExecutingContext context) => sweep.Run();
    public void OnActionExecuted(ActionExecutedContext context) { }
}
