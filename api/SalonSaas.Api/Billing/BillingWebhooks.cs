using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SalonSaas.Api.Data;
using SalonSaas.Api.Domain;
using SalonSaas.Api.Infrastructure;

namespace SalonSaas.Api.Billing;

public enum WebhookOutcome
{
    Applied,
    Duplicate,
    Ignored,
    BadSignature,
    Malformed,
}

/// <summary>The webhook secret in use. In demo mode a random one is made at startup if none is configured.</summary>
public sealed class WebhookSecret(string value)
{
    public string Value { get; } = value;
}

/// <summary>
/// Entry point for provider events: checks the signature, reads the event and applies it.
/// Used by the public webhook endpoint and, in demo mode, by the demo provider, so both take the same path.
/// </summary>
public sealed class BillingWebhookIngress(
    WebhookSecret secret,
    BillingEventProcessor processor,
    IClock clock,
    ILogger<BillingWebhookIngress> logger)
{
    public async Task<WebhookOutcome> HandleAsync(string payload, string? signatureHeader, CancellationToken ct)
    {
        if (!StripeWebhookSignature.IsValid(payload, signatureHeader, secret.Value, new DateTimeOffset(clock.UtcNow, TimeSpan.Zero)))
        {
            logger.LogWarning("Webhook refused: missing or invalid signature");
            return WebhookOutcome.BadSignature;
        }

        BillingEvent evt;
        try
        {
            evt = StripeEventParser.Parse(payload);
        }
        catch (Exception ex) when (ex is FormatException or System.Text.Json.JsonException)
        {
            logger.LogWarning(ex, "Webhook refused: unreadable event");
            return WebhookOutcome.Malformed;
        }

        return await processor.ApplyAsync(evt, ct);
    }
}

/// <summary>Updates a business's subscription from a provider event. Safe to call twice with the same event.</summary>
public sealed class BillingEventProcessor(
    AppDbContext db,
    IOptions<BillingOptions> options,
    ILogger<BillingEventProcessor> logger)
{
    public async Task<WebhookOutcome> ApplyAsync(BillingEvent evt, CancellationToken ct)
    {
        if (await db.BillingEvents.AnyAsync(e => e.Id == evt.Id, ct))
        {
            return WebhookOutcome.Duplicate;
        }

        if (!StripeEventParser.HandledTypes.Contains(evt.Type))
        {
            return await LogAsync(evt, null, "ignored: type not used", WebhookOutcome.Ignored, ct);
        }

        var subscription = await FindAsync(evt, ct);
        if (subscription is null)
        {
            logger.LogWarning("Billing event {EventId} ({Type}) matches no business", evt.Id, evt.Type);
            return await LogAsync(evt, null, "ignored: no matching business", WebhookOutcome.Ignored, ct);
        }

        // Providers don't promise delivery order. An older subscription snapshot must not undo a newer one.
        if (evt.Type.StartsWith("customer.subscription.", StringComparison.Ordinal)
            && subscription.LastEventAtUtc is { } last && evt.CreatedUtc < last)
        {
            return await LogAsync(evt, subscription.TenantId, "ignored: older than the last event applied", WebhookOutcome.Ignored, ct);
        }

        Apply(subscription, evt);
        if (subscription.LastEventAtUtc is null || evt.CreatedUtc > subscription.LastEventAtUtc)
        {
            subscription.LastEventAtUtc = evt.CreatedUtc;
        }
        subscription.UpdatedAtUtc = DateTime.UtcNow;

        return await LogAsync(evt, subscription.TenantId, $"applied: {subscription.PlanCode} {subscription.Status}", WebhookOutcome.Applied, ct);
    }

    private void Apply(Subscription s, BillingEvent evt)
    {
        s.ProviderCustomerId = evt.CustomerId ?? s.ProviderCustomerId;
        s.ProviderSubscriptionId = evt.SubscriptionId ?? s.ProviderSubscriptionId;

        switch (evt.Type)
        {
            case "checkout.session.completed":
                s.PlanCode = PlanFrom(evt) ?? s.PendingPlanCode ?? s.PlanCode;
                if (evt.Status is "paid" or "no_payment_required")
                {
                    s.Status = SubscriptionStatus.Active;
                    s.TrialEndsAtUtc = null;
                    s.CancelAtPeriodEnd = false;
                    s.PastDueSinceUtc = null;
                }
                s.PendingCheckoutId = null;
                s.PendingPlanCode = null;
                break;

            case "customer.subscription.created" or "customer.subscription.updated" or "customer.subscription.deleted":
                s.PlanCode = PlanFrom(evt) ?? s.PlanCode;
                s.Status = evt.Status switch
                {
                    "active" => SubscriptionStatus.Active,
                    "trialing" => SubscriptionStatus.Trialing,
                    "past_due" or "unpaid" => SubscriptionStatus.PastDue,
                    "canceled" => SubscriptionStatus.Canceled,
                    "incomplete" or "incomplete_expired" => SubscriptionStatus.Incomplete,
                    _ => s.Status,
                };
                if (s.Status == SubscriptionStatus.PastDue) s.PastDueSinceUtc ??= evt.CreatedUtc;
                else s.PastDueSinceUtc = null;
                if (s.Status == SubscriptionStatus.Active) s.TrialEndsAtUtc = null;
                s.CurrentPeriodEndUtc = evt.CurrentPeriodEndUtc ?? s.CurrentPeriodEndUtc;
                s.CancelAtPeriodEnd = evt.CancelAtPeriodEnd ?? s.CancelAtPeriodEnd;
                break;

            case "invoice.payment_failed":
                if (s.Status is SubscriptionStatus.Active or SubscriptionStatus.PastDue)
                {
                    s.Status = SubscriptionStatus.PastDue;
                    s.PastDueSinceUtc ??= evt.CreatedUtc;
                }
                break;

            case "invoice.paid":
                if (s.Status == SubscriptionStatus.PastDue)
                {
                    s.Status = SubscriptionStatus.Active;
                    s.PastDueSinceUtc = null;
                }
                break;
        }
    }

    /// <summary>The plan from the event's metadata, or from the Stripe price id when metadata is missing.</summary>
    private string? PlanFrom(BillingEvent evt)
    {
        if (Plans.Find(evt.PlanCode) is { } byCode) return byCode.Code;
        if (evt.PriceId is { } price)
        {
            var match = options.Value.Stripe.Prices.FirstOrDefault(p => p.Value == price);
            if (Plans.Find(match.Key) is { } byPrice) return byPrice.Code;
        }
        return null;
    }

    private async Task<Subscription?> FindAsync(BillingEvent evt, CancellationToken ct)
    {
        if (evt.TenantId is { } tenantId)
        {
            var byTenant = await db.Subscriptions.FirstOrDefaultAsync(s => s.TenantId == tenantId, ct);
            if (byTenant is not null) return byTenant;
        }
        if (evt.SubscriptionId is { } subId)
        {
            var bySub = await db.Subscriptions.FirstOrDefaultAsync(s => s.ProviderSubscriptionId == subId, ct);
            if (bySub is not null) return bySub;
        }
        if (evt.CheckoutId is { } checkoutId)
        {
            var byCheckout = await db.Subscriptions.FirstOrDefaultAsync(s => s.PendingCheckoutId == checkoutId, ct);
            if (byCheckout is not null) return byCheckout;
        }
        if (evt.CustomerId is { } customerId)
        {
            return await db.Subscriptions.FirstOrDefaultAsync(s => s.ProviderCustomerId == customerId, ct);
        }
        return null;
    }

    private async Task<WebhookOutcome> LogAsync(BillingEvent evt, Guid? tenantId, string outcome, WebhookOutcome result, CancellationToken ct)
    {
        db.BillingEvents.Add(new BillingEventLog { Id = evt.Id, Type = evt.Type, TenantId = tenantId, Outcome = outcome, ReceivedAtUtc = DateTime.UtcNow });
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // The same event was delivered twice at the same moment and the other delivery saved first.
            db.ChangeTracker.Clear();
            return WebhookOutcome.Duplicate;
        }

        logger.LogInformation("Billing event {EventId} ({Type}): {Outcome}", evt.Id, evt.Type, outcome);
        return result;
    }
}
