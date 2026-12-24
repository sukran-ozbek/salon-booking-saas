using System.Security.Claims;
using SalonSaas.Api.Features.Auth;
using SalonSaas.Api.Infrastructure;

namespace SalonSaas.Api.Billing;

public static class BillingEndpoints
{
    public static void MapBillingEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/plans", () => TypedResults.Ok(Plans.All.Select(BillingService.ToDto).ToList()))
            .WithTags("Platform")
            .WithSummary("Subscription plans and their limits.");

        // The provider calls this. No auth header: the signature proves who sent it.
        app.MapPost("/api/billing/webhook", async (HttpRequest request, BillingWebhookIngress ingress, CancellationToken ct) =>
            {
                using var reader = new StreamReader(request.Body);
                var payload = await reader.ReadToEndAsync(ct);
                var outcome = await ingress.HandleAsync(payload, request.Headers["Stripe-Signature"], ct);
                return outcome switch
                {
                    WebhookOutcome.BadSignature => Results.Problem(title: "Invalid signature.", statusCode: 400, type: "bad_signature"),
                    WebhookOutcome.Malformed => Results.Problem(title: "Unreadable event.", statusCode: 400, type: "bad_event"),
                    // Duplicates and unused types still get 200, or the provider keeps retrying.
                    _ => Results.Ok(new { received = true, outcome = outcome.ToString() }),
                };
            })
            .WithTags("Billing")
            .WithSummary("Payment provider webhook (Stripe format, signed with the webhook secret).")
            .ExcludeFromDescription();

        var owner = app.MapGroup("/api/admin/billing").WithTags("Billing (owner)").RequireAuthorization(Policies.Owner);

        owner.MapGet("/", (BillingService billing, CancellationToken ct) => billing.GetOverviewAsync(ct))
            .WithSummary("Current plan, trial or renewal date, usage against the plan's limits, and the plans to switch to.");

        owner.MapPost("/checkout", async (PlanChoice choice, ClaimsPrincipal user, BillingService billing, CancellationToken ct) =>
                TypedResults.Ok(await billing.StartCheckoutAsync(choice.PlanCode, user.Email(), ct)))
            .Validate<PlanChoice>()
            .WithSummary("Start the first payment. Returns the provider's checkout address.");

        owner.MapPost("/change-plan", (PlanChoice choice, BillingService billing, CancellationToken ct) => billing.ChangePlanAsync(choice.PlanCode, ct))
            .Validate<PlanChoice>()
            .WithSummary("Move a paid subscription to another plan.");

        owner.MapPost("/cancel", (BillingService billing, CancellationToken ct) => billing.SetCancelAtPeriodEndAsync(true, ct))
            .WithSummary("Cancel at the end of the paid period.");

        owner.MapPost("/resume", (BillingService billing, CancellationToken ct) => billing.SetCancelAtPeriodEndAsync(false, ct))
            .WithSummary("Undo a cancellation before the period ends.");

        var demo = app.MapGroup("/api/admin/billing/demo").WithTags("Billing (demo mode)").RequireAuthorization(Policies.Owner);

        demo.MapGet("/checkout/{sessionId}", (string sessionId, ClaimsPrincipal user, BillingService billing, CancellationToken ct) =>
                billing.GetDemoCheckoutAsync(sessionId, user.Email(), ct))
            .WithSummary("Demo mode: what the demo checkout page shows.");

        demo.MapPost("/checkout/{sessionId}/pay", (string sessionId, BillingService billing, CancellationToken ct) =>
                billing.PayDemoCheckoutAsync(sessionId, ct))
            .WithSummary("Demo mode: accept the test card. Sends signed checkout and subscription events to the webhook handler.");

        demo.MapPost("/renewal-failed", (BillingService billing, CancellationToken ct) => billing.SimulateRenewalAsync(false, ct))
            .WithSummary("Demo mode: pretend the monthly payment failed.");

        demo.MapPost("/renewal-paid", (BillingService billing, CancellationToken ct) => billing.SimulateRenewalAsync(true, ct))
            .WithSummary("Demo mode: pretend the retried payment went through.");
    }
}
