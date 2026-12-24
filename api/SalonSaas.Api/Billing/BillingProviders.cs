using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Options;
using SalonSaas.Api.Domain;

namespace SalonSaas.Api.Billing;

public class BillingOptions
{
    public const string Section = "Billing";

    /// <summary>"Demo" (default): built-in test checkout, no external service. "Stripe": Stripe in test mode.</summary>
    public string Provider { get; set; } = "Demo";

    /// <summary>Secret that webhook signatures are checked against. With Stripe, the endpoint's whsec_... value.</summary>
    public string WebhookSecret { get; set; } = "";

    public int TrialDays { get; set; } = 14;
    public int PastDueGraceDays { get; set; } = 7;

    public StripeOptions Stripe { get; set; } = new();

    public bool IsStripe => string.Equals(Provider, "Stripe", StringComparison.OrdinalIgnoreCase);
}

public class StripeOptions
{
    /// <summary>A test-mode secret key (sk_test_...). Live keys are refused on purpose: this project is a demo.</summary>
    public string SecretKey { get; set; } = "";

    /// <summary>Stripe price id for each plan code, for example "studio": "price_123".</summary>
    public Dictionary<string, string> Prices { get; set; } = [];

    public string ApiBase { get; set; } = "https://api.stripe.com";
}

public sealed record CheckoutRequest(Tenant Tenant, Plan Plan, string CustomerEmail, string? ExistingCustomerId, string SuccessUrl, string CancelUrl);

public sealed record CheckoutSession(string Id, string Url);

/// <summary>
/// The payment provider, seen from the app. Changes to a subscription are only requested here; the app updates
/// its own records when the provider confirms them through a signed webhook, so the two can't drift apart.
/// </summary>
public interface IBillingProvider
{
    /// <summary>"demo" or "stripe_test", shown in the admin panel so nobody mistakes a test checkout for a real one.</summary>
    string Mode { get; }

    Task<CheckoutSession> CreateCheckoutAsync(CheckoutRequest request, CancellationToken ct);
    Task SetCancelAtPeriodEndAsync(Subscription subscription, bool cancel, CancellationToken ct);
    Task ChangePlanAsync(Subscription subscription, Plan plan, CancellationToken ct);
}

/// <summary>
/// Stripe in test mode, over its REST API (no SDK needed). Checkout uses Stripe's hosted page; plan changes and
/// cancellations go through the subscription API. Not exercised against Stripe from this repository: see the README
/// for the steps to connect a test account.
/// </summary>
public sealed class StripeBillingProvider : IBillingProvider
{
    private readonly HttpClient _http;
    private readonly StripeOptions _options;

    public StripeBillingProvider(HttpClient http, IOptions<BillingOptions> options)
    {
        _options = options.Value.Stripe;
        if (!_options.SecretKey.StartsWith("sk_test_", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Billing:Stripe:SecretKey must be a test-mode key (sk_test_...). This project never charges real cards.");
        }

        _http = http;
        _http.BaseAddress = new Uri(_options.ApiBase.TrimEnd('/') + "/");
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _options.SecretKey);
    }

    public string Mode => "stripe_test";

    public async Task<CheckoutSession> CreateCheckoutAsync(CheckoutRequest request, CancellationToken ct)
    {
        var form = new List<KeyValuePair<string, string>>
        {
            new("mode", "subscription"),
            new("line_items[0][price]", PriceFor(request.Plan)),
            new("line_items[0][quantity]", "1"),
            new("success_url", request.SuccessUrl),
            new("cancel_url", request.CancelUrl),
            new("client_reference_id", request.Tenant.Id.ToString()),
            new("metadata[tenant_id]", request.Tenant.Id.ToString()),
            new("metadata[plan_code]", request.Plan.Code),
            new("subscription_data[metadata][tenant_id]", request.Tenant.Id.ToString()),
            new("subscription_data[metadata][plan_code]", request.Plan.Code),
        };
        form.Add(request.ExistingCustomerId is { } customer
            ? new("customer", customer)
            : new("customer_email", request.CustomerEmail));

        using var json = await PostAsync("v1/checkout/sessions", form, ct);
        var root = json.RootElement;
        return new CheckoutSession(root.GetProperty("id").GetString()!, root.GetProperty("url").GetString()!);
    }

    public async Task SetCancelAtPeriodEndAsync(Subscription subscription, bool cancel, CancellationToken ct)
    {
        var id = subscription.ProviderSubscriptionId ?? throw new InvalidOperationException("No Stripe subscription to change.");
        using var _ = await PostAsync($"v1/subscriptions/{Uri.EscapeDataString(id)}",
            [new("cancel_at_period_end", cancel ? "true" : "false")], ct);
    }

    public async Task ChangePlanAsync(Subscription subscription, Plan plan, CancellationToken ct)
    {
        var id = subscription.ProviderSubscriptionId ?? throw new InvalidOperationException("No Stripe subscription to change.");

        // Swap the price on the existing item, so Stripe prorates instead of starting a second subscription.
        using var current = await GetAsync($"v1/subscriptions/{Uri.EscapeDataString(id)}", ct);
        var itemId = current.RootElement.GetProperty("items").GetProperty("data")[0].GetProperty("id").GetString()!;

        using var _ = await PostAsync($"v1/subscriptions/{Uri.EscapeDataString(id)}",
        [
            new("items[0][id]", itemId),
            new("items[0][price]", PriceFor(plan)),
            new("proration_behavior", "create_prorations"),
            new("metadata[plan_code]", plan.Code),
        ], ct);
    }

    private string PriceFor(Plan plan) =>
        _options.Prices.TryGetValue(plan.Code, out var price) && !string.IsNullOrWhiteSpace(price)
            ? price
            : throw new InvalidOperationException($"Billing:Stripe:Prices:{plan.Code} is missing. Create the price in the Stripe dashboard and paste its id.");

    private async Task<JsonDocument> PostAsync(string path, List<KeyValuePair<string, string>> form, CancellationToken ct)
    {
        using var response = await _http.PostAsync(path, new FormUrlEncodedContent(form), ct);
        return await ReadAsync(response, ct);
    }

    private async Task<JsonDocument> GetAsync(string path, CancellationToken ct)
    {
        using var response = await _http.GetAsync(path, ct);
        return await ReadAsync(response, ct);
    }

    private static async Task<JsonDocument> ReadAsync(HttpResponseMessage response, CancellationToken ct)
    {
        var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
        {
            var message = "The payment provider refused the request.";
            try
            {
                using var error = JsonDocument.Parse(body);
                if (error.RootElement.TryGetProperty("error", out var e) && e.TryGetProperty("message", out var m))
                {
                    message = m.GetString() ?? message;
                }
            }
            catch (JsonException)
            {
                // Not JSON; keep the general message.
            }
            throw new BillingProviderException((int)response.StatusCode, message);
        }

        return JsonDocument.Parse(body);
    }
}

public sealed class BillingProviderException(int statusCode, string message) : Exception(message)
{
    public int ProviderStatusCode { get; } = statusCode;
}

/// <summary>Formats dates as Stripe sends them, for the demo provider's events.</summary>
internal static class StripeTime
{
    public static long Unix(DateTime utc) => new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)).ToUnixTimeSeconds();

    public static string Id(string prefix) =>
        $"{prefix}_demo_{Guid.NewGuid().ToString("N")[..20]}".ToString(CultureInfo.InvariantCulture);
}
