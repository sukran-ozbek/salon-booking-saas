using System.Text.Json;
using Microsoft.Extensions.Options;
using SalonSaas.Api.Domain;
using SalonSaas.Api.Infrastructure;

namespace SalonSaas.Api.Billing;

/// <summary>
/// A stand-in for Stripe that needs no account and moves no money. Its checkout page lives in the web app
/// (/billing/demo-checkout/...). When the owner "pays" there, it builds the same events Stripe would send,
/// signs them with the webhook secret and hands them to the webhook ingress, so the app reacts exactly as it would
/// to Stripe test mode.
/// </summary>
public sealed class DemoBillingProvider(
    BillingWebhookIngress ingress,
    WebhookSecret secret,
    IOptions<PlatformOptions> platform,
    IClock clock) : IBillingProvider
{
    public string Mode => "demo";

    public Task<CheckoutSession> CreateCheckoutAsync(CheckoutRequest request, CancellationToken ct)
    {
        var id = StripeTime.Id("cs_test");
        var url = $"{platform.Value.PublicSiteUrl.TrimEnd('/')}/billing/demo-checkout/{id}";
        return Task.FromResult(new CheckoutSession(id, url));
    }

    public Task SetCancelAtPeriodEndAsync(Subscription subscription, bool cancel, CancellationToken ct) =>
        SendAsync("customer.subscription.updated", SubscriptionObject(subscription, subscription.PlanCode, "active", cancel), ct);

    public Task ChangePlanAsync(Subscription subscription, Plan plan, CancellationToken ct) =>
        SendAsync("customer.subscription.updated", SubscriptionObject(subscription, plan.Code, "active", subscription.CancelAtPeriodEnd), ct);

    /// <summary>The test card was accepted on the demo checkout page.</summary>
    public async Task CompleteCheckoutAsync(Subscription subscription, string checkoutId, Plan plan, CancellationToken ct)
    {
        var customerId = subscription.ProviderCustomerId ?? StripeTime.Id("cus");
        var subscriptionId = StripeTime.Id("sub");

        await SendAsync("checkout.session.completed", new
        {
            id = checkoutId,
            @object = "checkout.session",
            mode = "subscription",
            payment_status = "paid",
            client_reference_id = subscription.TenantId.ToString(),
            customer = customerId,
            subscription = subscriptionId,
            metadata = new { tenant_id = subscription.TenantId.ToString(), plan_code = plan.Code },
        }, ct);

        var started = new Subscription
        {
            TenantId = subscription.TenantId,
            PlanCode = plan.Code,
            ProviderCustomerId = customerId,
            ProviderSubscriptionId = subscriptionId,
            CurrentPeriodEndUtc = clock.UtcNow.AddMonths(1),
        };
        await SendAsync("customer.subscription.created", SubscriptionObject(started, plan.Code, "active", false), ct);
    }

    /// <summary>Demo of a failed renewal: the provider retries, and the app keeps booking open for the grace period.</summary>
    public Task SimulatePaymentFailedAsync(Subscription subscription, CancellationToken ct) =>
        SendAsync("invoice.payment_failed", Invoice(subscription, "open"), ct);

    public Task SimulatePaymentRecoveredAsync(Subscription subscription, CancellationToken ct) =>
        SendAsync("invoice.paid", Invoice(subscription, "paid"), ct);

    private object SubscriptionObject(Subscription s, string planCode, string status, bool cancelAtPeriodEnd)
    {
        var periodEnd = s.CurrentPeriodEndUtc ?? clock.UtcNow.AddMonths(1);
        return new
        {
            id = s.ProviderSubscriptionId,
            @object = "subscription",
            customer = s.ProviderCustomerId,
            status,
            cancel_at_period_end = cancelAtPeriodEnd,
            metadata = new { tenant_id = s.TenantId.ToString(), plan_code = planCode },
            items = new
            {
                @object = "list",
                data = new[]
                {
                    new
                    {
                        id = "si_demo_" + s.TenantId.ToString("N")[..12],
                        current_period_end = StripeTime.Unix(periodEnd),
                        price = new { id = "price_demo_" + planCode },
                    },
                },
            },
        };
    }

    private static object Invoice(Subscription s, string status) => new
    {
        id = StripeTime.Id("in"),
        @object = "invoice",
        customer = s.ProviderCustomerId,
        status,
        parent = new
        {
            type = "subscription_details",
            subscription_details = new { subscription = s.ProviderSubscriptionId, metadata = new { tenant_id = s.TenantId.ToString() } },
        },
    };

    private async Task SendAsync(string type, object dataObject, CancellationToken ct)
    {
        var payload = JsonSerializer.Serialize(new
        {
            id = StripeTime.Id("evt"),
            @object = "event",
            type,
            created = StripeTime.Unix(clock.UtcNow),
            livemode = false,
            data = new { @object = dataObject },
        });
        var signature = StripeWebhookSignature.Sign(payload, secret.Value, new DateTimeOffset(clock.UtcNow, TimeSpan.Zero));
        var outcome = await ingress.HandleAsync(payload, signature, ct);
        if (outcome is not (WebhookOutcome.Applied or WebhookOutcome.Duplicate))
        {
            throw new InvalidOperationException($"The demo billing event {type} was not applied ({outcome}).");
        }
    }
}
