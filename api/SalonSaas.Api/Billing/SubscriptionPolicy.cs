using SalonSaas.Api.Domain;

namespace SalonSaas.Api.Billing;

/// <summary>What a business can do right now, given its subscription.</summary>
public sealed record AccessDecision(bool CanTakeBookings, string State, string Message, int? DaysLeft);

/// <summary>
/// The business rules of the subscription, kept free of the database and HTTP so they're easy to test:
/// when online booking stays open, and what each plan allows.
/// </summary>
public static class SubscriptionPolicy
{
    public static AccessDecision Evaluate(Subscription s, DateTime nowUtc, int pastDueGraceDays)
    {
        switch (s.Status)
        {
            case SubscriptionStatus.Trialing when s.TrialEndsAtUtc is { } end && nowUtc < end:
                return new(true, "trialing", "Free trial.", DaysUntil(end, nowUtc));

            case SubscriptionStatus.Trialing:
                return new(false, "trial_ended", "The free trial has ended. Choose a plan to reopen online booking.", 0);

            case SubscriptionStatus.Active when s.CancelAtPeriodEnd && s.CurrentPeriodEndUtc is { } end:
                return nowUtc < end
                    ? new(true, "canceling", "The plan is cancelled and stays active until the end of the paid period.", DaysUntil(end, nowUtc))
                    : new(false, "canceled", "The plan has ended. Choose a plan to reopen online booking.", 0);

            case SubscriptionStatus.Active:
                return new(true, "active", "Active.", null);

            case SubscriptionStatus.PastDue:
            {
                var since = s.PastDueSinceUtc ?? nowUtc;
                var graceEnd = since.AddDays(pastDueGraceDays);
                return nowUtc < graceEnd
                    ? new(true, "past_due", "The last payment failed. Update the card to keep online booking open.", DaysUntil(graceEnd, nowUtc))
                    : new(false, "past_due_locked", "Online booking is paused because the payment failed. Update the card to reopen it.", 0);
            }

            case SubscriptionStatus.Canceled when s.CurrentPeriodEndUtc is { } end && nowUtc < end:
                return new(true, "canceling", "The plan is cancelled and stays active until the end of the paid period.", DaysUntil(end, nowUtc));

            case SubscriptionStatus.Canceled:
                return new(false, "canceled", "The plan has ended. Choose a plan to reopen online booking.", 0);

            default:
                return new(false, "incomplete", "The first payment didn't go through. Try the checkout again.", null);
        }
    }

    /// <summary>A new staff calendar is allowed while the business is under its plan's limit.</summary>
    public static bool CanAddStaff(Plan plan, int activeStaff) => activeStaff < plan.MaxStaff;

    /// <summary>Starter has a monthly booking cap; the other plans don't.</summary>
    public static bool CanTakeAnotherBooking(Plan plan, int bookingsThisMonth) =>
        plan.MaxBookingsPerMonth is not { } max || bookingsThisMonth < max;

    /// <summary>
    /// Why a business can't move to a plan, or null if it can. Downgrades must fit: a salon with four stylists
    /// can't move to a one-calendar plan until it deactivates three.
    /// </summary>
    public static string? WhyNotSwitchTo(Plan target, int activeStaff) =>
        activeStaff > target.MaxStaff
            ? $"{target.Name} allows {target.MaxStaff} staff calendar{(target.MaxStaff == 1 ? "" : "s")}, and you have {activeStaff} active. Deactivate some staff first."
            : null;

    private static int DaysUntil(DateTime end, DateTime now) => Math.Max(0, (int)Math.Ceiling((end - now).TotalDays));
}
