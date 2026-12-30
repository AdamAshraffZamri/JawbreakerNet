namespace NexScholar.Web.Services;

// Hook for Module 5 refund service so closing or cancelling paid events can trigger refunds once M5 is integrated
public interface IEventRefundHook
{
    Task<RefundHookResult> RefundQueuedBookingsAsync(int eventId, IReadOnlyList<int> bookingIds);
    Task<RefundHookResult> RefundCancelledEventAsync(int eventId, IReadOnlyList<int> bookingIds);
}

public record RefundHookResult(bool GatewayReachable, int RefundedCount, string? ErrorMessage = null);

// Default no-op implementation used until Module 5 registers its real RefundService
public class NullEventRefundHook : IEventRefundHook
{
    public Task<RefundHookResult> RefundQueuedBookingsAsync(int eventId, IReadOnlyList<int> bookingIds) =>
        Task.FromResult(new RefundHookResult(true, 0));

    public Task<RefundHookResult> RefundCancelledEventAsync(int eventId, IReadOnlyList<int> bookingIds) =>
        Task.FromResult(new RefundHookResult(true, 0));
}
