using Microsoft.EntityFrameworkCore;
using NexScholar.Web.Data;
using NexScholar.Web.Services;

namespace NexScholar.Web.Jobs;

// SDD 3.2.3 SeatHoldExpiryJob (UC005 Alt flow 3)
// Every 30 seconds, ends the holds whose 10 minutes are over, so the seat goes to the queue.
public class SeatHoldExpiryJob : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<SeatHoldExpiryJob> _log;
    private readonly int _intervalSeconds;

    public SeatHoldExpiryJob(IServiceScopeFactory scopes, ILogger<SeatHoldExpiryJob> log, IConfiguration config)
    {
        _scopes = scopes;
        _log = log;
        // How often the job runs, from appsettings.json "M3:JobIntervalSeconds". 30 if it is missing.
        _intervalSeconds = config.GetValue("M3:JobIntervalSeconds", 30);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(_intervalSeconds));
        do
        {
            try
            {
                await RunOnceAsync();
            }
            catch (Exception ex)
            {
                // Log and keep going, so one bad record does not stop the job forever
                _log.LogError(ex, "SeatHoldExpiryJob failed");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken)); // runs once at start, then every interval
    }

    // Public so a test can run one round without waiting
    public async Task RunOnceAsync()
    {
        // A background job has no web request, so it makes its own scope to get the DbContext and services
        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var holds = scope.ServiceProvider.GetRequiredService<SeatHoldService>();

        var now = DateTime.UtcNow;
        var bookingIds = await db.SeatHolds
            .Where(h => h.Status == "Active" && h.ExpiresAt <= now)
            .OrderBy(h => h.ExpiresAt) // the oldest hold first
            .Select(h => h.BookingId)
            .ToListAsync();

        foreach (var bookingId in bookingIds)
        {
            await holds.ReleaseHoldAsync(bookingId,
                "Your seat hold has ended because no payment was received.");
        }

        if (bookingIds.Count > 0)
            _log.LogInformation("SeatHoldExpiryJob released {Count} hold(s)", bookingIds.Count);
    }
}
