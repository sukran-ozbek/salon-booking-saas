using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SalonSaas.Api.Billing;

/// <summary>
/// Stripe's webhook signature scheme: header "t=timestamp,v1=hex(HMAC-SHA256(secret, "{t}.{payload}"))".
/// Both providers use it: Stripe signs real test-mode events, and the demo provider signs its own events the same way,
/// so the webhook endpoint has one code path.
/// </summary>
public static class StripeWebhookSignature
{
    public static readonly TimeSpan DefaultTolerance = TimeSpan.FromMinutes(5);

    public static string Sign(string payload, string secret, DateTimeOffset timestamp)
    {
        var t = timestamp.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        return $"t={t},v1={Compute(t, payload, secret)}";
    }

    public static bool IsValid(string payload, string? header, string secret, DateTimeOffset now, TimeSpan? tolerance = null)
    {
        if (string.IsNullOrWhiteSpace(header) || string.IsNullOrEmpty(secret)) return false;

        string? timestamp = null;
        var signatures = new List<string>();
        foreach (var part in header.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = part.Split('=', 2);
            if (kv.Length != 2) continue;
            if (kv[0] == "t") timestamp = kv[1];
            else if (kv[0] == "v1") signatures.Add(kv[1]);
        }

        if (timestamp is null || signatures.Count == 0 || !long.TryParse(timestamp, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds))
        {
            return false;
        }

        // Old signatures are refused so a captured request can't be replayed later.
        var age = now - DateTimeOffset.FromUnixTimeSeconds(seconds);
        if (age.Duration() > (tolerance ?? DefaultTolerance)) return false;

        var expected = Encoding.ASCII.GetBytes(Compute(timestamp, payload, secret));
        return signatures.Any(s => CryptographicOperations.FixedTimeEquals(expected, Encoding.ASCII.GetBytes(s)));
    }

    private static string Compute(string timestamp, string payload, string secret)
    {
        var hash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{timestamp}.{payload}"));
        return Convert.ToHexStringLower(hash);
    }
}

/// <summary>The parts of a provider event the app acts on, whatever event type carried them.</summary>
public sealed record BillingEvent(
    string Id,
    string Type,
    DateTime CreatedUtc,
    Guid? TenantId,
    string? CustomerId,
    string? SubscriptionId,
    string? PlanCode,
    string? PriceId,
    string? Status,
    DateTime? CurrentPeriodEndUtc,
    bool? CancelAtPeriodEnd,
    string? CheckoutId);

/// <summary>Reads Stripe event JSON. Unknown fields are ignored, and both the older and newer API shapes are accepted.</summary>
public static class StripeEventParser
{
    public static readonly IReadOnlySet<string> HandledTypes = new HashSet<string>
    {
        "checkout.session.completed",
        "customer.subscription.created",
        "customer.subscription.updated",
        "customer.subscription.deleted",
        "invoice.payment_failed",
        "invoice.paid",
    };

    public static BillingEvent Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var id = Str(root, "id") ?? throw new FormatException("The event has no id.");
        var type = Str(root, "type") ?? throw new FormatException("The event has no type.");
        var created = root.TryGetProperty("created", out var c) && c.TryGetInt64(out var unix)
            ? DateTimeOffset.FromUnixTimeSeconds(unix).UtcDateTime
            : DateTime.UtcNow;

        if (!root.TryGetProperty("data", out var data) || !data.TryGetProperty("object", out var obj))
        {
            throw new FormatException("The event has no data.object.");
        }

        var metadata = obj.TryGetProperty("metadata", out var m) && m.ValueKind == JsonValueKind.Object ? m : default;
        Guid? tenantId = Guid.TryParse(Str(metadata, "tenant_id"), out var tid) ? tid : null;
        var planCode = Str(metadata, "plan_code");

        switch (type)
        {
            case "checkout.session.completed":
                if (tenantId is null && Guid.TryParse(Str(obj, "client_reference_id"), out var refId)) tenantId = refId;
                return new BillingEvent(id, type, created, tenantId, Str(obj, "customer"), Str(obj, "subscription"), planCode,
                    null, Str(obj, "payment_status"), null, null, Str(obj, "id"));

            case "customer.subscription.created" or "customer.subscription.updated" or "customer.subscription.deleted":
            {
                var item = FirstItem(obj);
                var priceId = item is { } i && i.TryGetProperty("price", out var price) ? Str(price, "id") : null;
                // API versions from 2025 moved current_period_end onto the subscription item.
                var periodEnd = Unix(obj, "current_period_end") ?? (item is { } it ? Unix(it, "current_period_end") : null);
                var cancelAtEnd = obj.TryGetProperty("cancel_at_period_end", out var cape) && cape.ValueKind is JsonValueKind.True or JsonValueKind.False
                    ? cape.GetBoolean()
                    : (bool?)null;
                var status = type == "customer.subscription.deleted" ? "canceled" : Str(obj, "status");
                return new BillingEvent(id, type, created, tenantId, Str(obj, "customer"), Str(obj, "id"), planCode,
                    priceId, status, periodEnd, cancelAtEnd, null);
            }

            case "invoice.payment_failed" or "invoice.paid":
            {
                // Older API versions put the subscription on the invoice; newer ones under parent.subscription_details.
                var subscription = Str(obj, "subscription");
                if (subscription is null && obj.TryGetProperty("parent", out var parent) && parent.ValueKind == JsonValueKind.Object
                    && parent.TryGetProperty("subscription_details", out var details) && details.ValueKind == JsonValueKind.Object)
                {
                    subscription = Str(details, "subscription");
                    if (tenantId is null && details.TryGetProperty("metadata", out var dm) && dm.ValueKind == JsonValueKind.Object
                        && Guid.TryParse(Str(dm, "tenant_id"), out var dt))
                    {
                        tenantId = dt;
                    }
                }
                return new BillingEvent(id, type, created, tenantId, Str(obj, "customer"), subscription, planCode,
                    null, type == "invoice.paid" ? "paid" : "payment_failed", null, null, null);
            }

            default:
                return new BillingEvent(id, type, created, tenantId, Str(obj, "customer"), null, planCode, null, null, null, null, null);
        }
    }

    private static JsonElement? FirstItem(JsonElement sub)
    {
        if (sub.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Object
            && items.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array && data.GetArrayLength() > 0)
        {
            return data[0];
        }
        return null;
    }

    private static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static DateTime? Unix(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.TryGetInt64(out var s)
            ? DateTimeOffset.FromUnixTimeSeconds(s).UtcDateTime
            : null;
}
