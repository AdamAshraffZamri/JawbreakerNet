using Microsoft.EntityFrameworkCore;
using NexScholar.Web.Data;
using NexScholar.Web.Services;

namespace NexScholar.Web.Jobs;

// SDD 3.2.3 QueueAdvanceJob (UC006)
// Every 30 seconds, gives free seats to the paid queue. This catches seats freed outside M3,
// for example when the organiser makes the workshop bigger.
public class QueueAdvanceJob : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<QueueAdvanceJob> _log;
    private readonly int _intervalSeconds;

    public QueueAdvanceJob(IServiceScopeFactory scopes, ILogger<QueueAdvanceJob> log, IConfiguration config)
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
                _log.LogError(ex, "QueueAdvanceJob failed");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public async Task RunOnceAsync()
    {
        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var queue = scope.ServiceProvider.GetRequiredService<QueueService>();

        // Open workshops that have at least one person who paid to queue
        var now = DateTime.UtcNow;
        var eventIds = await db.Bookings
            .Where(b => b.Status == "Queued" && b.QueuedAt != null
                && b.Event!.Status == "Published" && b.Event.RegistrationDeadline > now)
            .Select(b => b.EventId)
            .Distinct()
            .ToListAsync();

        var promoted = 0;
        foreach (var eventId in eventIds)
        {
            promoted += await queue.PromoteAsync(eventId); // does nothing if no seat is free
        }

        if (promoted > 0)
            _log.LogInformation("QueueAdvanceJob confirmed {Count} queued booking(s)", promoted);
    }
}
