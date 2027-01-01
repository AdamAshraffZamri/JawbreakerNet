using Microsoft.EntityFrameworkCore;
using NexScholar.Web.Data;
using NexScholar.Web.Services;

namespace NexScholar.Web.Jobs;

// SDD 3.2.3 RegistrationCloseJob (M3-F10, UC006 Alt flow 4)
// Every 30 seconds, closes workshops whose registration deadline has passed.
// Everyone still in the queue did not get a seat, so they become Unplaced and are refunded.
public class RegistrationCloseJob : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<RegistrationCloseJob> _log;
    private readonly int _intervalSeconds;

    public RegistrationCloseJob(IServiceScopeFactory scopes, ILogger<RegistrationCloseJob> log, IConfiguration config)
    {
        _scopes = scopes;
        _log = log;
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
                _log.LogError(ex, "RegistrationCloseJob failed");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public async Task RunOnceAsync()
    {
        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var queue = scope.ServiceProvider.GetRequiredService<QueueService>();

        // 1. Close Published workshops whose deadline has passed
        var now = DateTime.UtcNow;
        var closed = await db.Events
            .Where(e => e.Status == "Published" && e.RegistrationDeadline <= now)
            .ExecuteUpdateAsync(s => s.SetProperty(e => e.Status, "Closed"));

        // 2. Empty the queue of every Closed workshop that still has one.
        //    This also finishes a workshop the job closed last time if the app stopped halfway.
        var eventIds = await db.Bookings
            .Where(b => b.Status == "Queued" && b.Event!.Status == "Closed")
            .Select(b => b.EventId)
            .Distinct()
            .ToListAsync();

        var unplaced = 0;
        foreach (var eventId in eventIds)
        {
            unplaced += await queue.CloseQueueForEventAsync(eventId);
        }

        if (closed > 0 || unplaced > 0)
            _log.LogInformation("RegistrationCloseJob closed {Closed} workshop(s), {Unplaced} booking(s) unplaced", closed, unplaced);
    }
}
