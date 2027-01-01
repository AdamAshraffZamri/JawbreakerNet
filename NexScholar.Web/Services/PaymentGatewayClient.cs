namespace NexScholar.Web.Services;

// M3 only talks to this interface, so the fake can be swapped for the real gateway (M4) later
public interface IPaymentGatewayClient
{
    Task<CheckoutSessionResult> CreateCheckoutSessionAsync(string bookingRef, decimal amount, string currency);
}

public record CheckoutSessionResult(bool Success, string? SessionId, string? CheckoutUrl, string? Error);

// The real client. It calls NexScholar.PaymentGateway over HTTP (SDD 2.3).
public class PaymentGatewayClient : IPaymentGatewayClient
{
    private readonly HttpClient _http;
    private readonly IConfiguration _config;

    public PaymentGatewayClient(HttpClient http, IConfiguration config)
    {
        _http = http;
        _config = config;
    }

    public async Task<CheckoutSessionResult> CreateCheckoutSessionAsync(string bookingRef, decimal amount, string currency)
    {
        try
        {
            var request = new
            {
                bookingRef,
                amount,
                currency,
                callbackUrl = _config["PaymentGateway:CallbackUrl"]
            };
            var response = await _http.PostAsJsonAsync("/api/payments/sessions", request);
            if (!response.IsSuccessStatusCode)
                return new CheckoutSessionResult(false, null, null, $"Gateway answered {(int)response.StatusCode}");

            var body = await response.Content.ReadFromJsonAsync<SessionResponse>();
            if (body == null || string.IsNullOrEmpty(body.CheckoutUrl))
                return new CheckoutSessionResult(false, null, null, "Gateway sent an empty answer");

            return new CheckoutSessionResult(true, body.SessionId, body.CheckoutUrl, null);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            // Gateway is down, too slow, or sent something that is not JSON
            return new CheckoutSessionResult(false, null, null, ex.Message);
        }
    }

    private class SessionResponse
    {
        public string? SessionId { get; set; }
        public string? CheckoutUrl { get; set; }
    }
}

// Stand-in used until M4 is ready. It sends the participant to our own test page (Step 4d).
public class FakePaymentGatewayClient : IPaymentGatewayClient
{
    public Task<CheckoutSessionResult> CreateCheckoutSessionAsync(string bookingRef, decimal amount, string currency)
    {
        var url = $"/DevPayment/Pay?bookingRef={Uri.EscapeDataString(bookingRef)}";
        return Task.FromResult(new CheckoutSessionResult(true, "FAKE-" + bookingRef, url, null));
    }
}
