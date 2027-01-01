namespace NexScholar.Web.Services;

// M3 asks M5 for refunds through this interface (SDD 3.2.5 refundBooking).
// Reasons used by M3: LeftQueue, Unplaced
public interface IRefundService
{
    Task RefundBookingAsync(int bookingId, string reason);
}

// Stand-in until M5 is merged. It only writes to the log, no money moves.
public class RefundServiceStub : IRefundService
{
    private readonly ILogger<RefundServiceStub> _log;

    public RefundServiceStub(ILogger<RefundServiceStub> log) => _log = log;

    public Task RefundBookingAsync(int bookingId, string reason)
    {
        _log.LogInformation("Refund requested for booking {BookingId}, reason {Reason} (M5 not connected yet)", bookingId, reason);
        return Task.CompletedTask;
    }
}
