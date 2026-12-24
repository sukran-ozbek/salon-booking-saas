using SalonSaas.Api.Billing;
using SalonSaas.Api.Domain;

namespace SalonSaas.Tests.Unit;

public class SubscriptionPolicyTests
{
    private static readonly DateTime Now = new(2027, 3, 1, 12, 0, 0, DateTimeKind.Utc);
    private const int Grace = 7;

    private static Subscription Sub(SubscriptionStatus status, Action<Subscription>? change = null)
    {
        var s = new Subscription { PlanCode = Plans.Studio, Status = status };
        change?.Invoke(s);
        return s;
    }

    [Fact]
    public void A_running_trial_takes_bookings_and_counts_the_days_left()
    {
        var result = SubscriptionPolicy.Evaluate(Sub(SubscriptionStatus.Trialing, s => s.TrialEndsAtUtc = Now.AddDays(3).AddHours(2)), Now, Grace);

        Assert.True(result.CanTakeBookings);
        Assert.Equal("trialing", result.State);
        Assert.Equal(4, result.DaysLeft);
    }

    [Fact]
    public void An_ended_trial_pauses_booking()
    {
        var result = SubscriptionPolicy.Evaluate(Sub(SubscriptionStatus.Trialing, s => s.TrialEndsAtUtc = Now.AddMinutes(-1)), Now, Grace);

        Assert.False(result.CanTakeBookings);
        Assert.Equal("trial_ended", result.State);
    }

    [Fact]
    public void An_active_plan_takes_bookings()
    {
        Assert.True(SubscriptionPolicy.Evaluate(Sub(SubscriptionStatus.Active), Now, Grace).CanTakeBookings);
    }

    [Fact]
    public void A_cancelled_plan_keeps_working_until_the_paid_period_ends()
    {
        var before = SubscriptionPolicy.Evaluate(Sub(SubscriptionStatus.Active, s =>
        {
            s.CancelAtPeriodEnd = true;
            s.CurrentPeriodEndUtc = Now.AddDays(10);
        }), Now, Grace);
        var after = SubscriptionPolicy.Evaluate(Sub(SubscriptionStatus.Active, s =>
        {
            s.CancelAtPeriodEnd = true;
            s.CurrentPeriodEndUtc = Now.AddDays(-1);
        }), Now, Grace);

        Assert.True(before.CanTakeBookings);
        Assert.Equal("canceling", before.State);
        Assert.Equal(10, before.DaysLeft);
        Assert.False(after.CanTakeBookings);
        Assert.Equal("canceled", after.State);
    }

    [Theory]
    [InlineData(-2, true, "past_due")]
    [InlineData(-6, true, "past_due")]
    [InlineData(-7, false, "past_due_locked")]
    [InlineData(-20, false, "past_due_locked")]
    public void A_failed_payment_has_a_grace_period(int daysSinceFailure, bool open, string state)
    {
        var result = SubscriptionPolicy.Evaluate(
            Sub(SubscriptionStatus.PastDue, s => s.PastDueSinceUtc = Now.AddDays(daysSinceFailure)), Now, Grace);

        Assert.Equal(open, result.CanTakeBookings);
        Assert.Equal(state, result.State);
    }

    [Fact]
    public void A_deleted_subscription_closes_booking_once_its_period_is_over()
    {
        Assert.True(SubscriptionPolicy.Evaluate(Sub(SubscriptionStatus.Canceled, s => s.CurrentPeriodEndUtc = Now.AddDays(1)), Now, Grace).CanTakeBookings);
        Assert.False(SubscriptionPolicy.Evaluate(Sub(SubscriptionStatus.Canceled), Now, Grace).CanTakeBookings);
    }

    [Fact]
    public void An_incomplete_first_payment_takes_no_bookings()
    {
        Assert.False(SubscriptionPolicy.Evaluate(Sub(SubscriptionStatus.Incomplete), Now, Grace).CanTakeBookings);
    }

    [Fact]
    public void Staff_limits_follow_the_plan()
    {
        var starter = Plans.Get(Plans.Starter);
        var studio = Plans.Get(Plans.Studio);

        Assert.True(SubscriptionPolicy.CanAddStaff(starter, 0));
        Assert.False(SubscriptionPolicy.CanAddStaff(starter, 1));
        Assert.True(SubscriptionPolicy.CanAddStaff(studio, 4));
        Assert.False(SubscriptionPolicy.CanAddStaff(studio, 5));
    }

    [Fact]
    public void Only_starter_caps_monthly_bookings()
    {
        Assert.True(SubscriptionPolicy.CanTakeAnotherBooking(Plans.Get(Plans.Starter), 149));
        Assert.False(SubscriptionPolicy.CanTakeAnotherBooking(Plans.Get(Plans.Starter), 150));
        Assert.True(SubscriptionPolicy.CanTakeAnotherBooking(Plans.Get(Plans.Pro), 10_000));
    }

    [Fact]
    public void A_downgrade_must_fit_the_active_staff()
    {
        Assert.Null(SubscriptionPolicy.WhyNotSwitchTo(Plans.Get(Plans.Starter), 1));
        var reason = SubscriptionPolicy.WhyNotSwitchTo(Plans.Get(Plans.Starter), 3);
        Assert.Contains("allows 1 staff calendar,", reason);
        Assert.Contains("you have 3 active", reason);
    }
}
