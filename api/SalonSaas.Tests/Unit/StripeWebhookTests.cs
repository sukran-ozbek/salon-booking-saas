using SalonSaas.Api.Billing;

namespace SalonSaas.Tests.Unit;

public class StripeWebhookSignatureTests
{
    private const string Secret = "whsec_unit_test";
    private const string Payload = """{"id":"evt_1","type":"invoice.paid"}""";
    private static readonly DateTimeOffset Now = new(2027, 3, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_signature_made_with_the_secret_is_valid()
    {
        var header = StripeWebhookSignature.Sign(Payload, Secret, Now);

        Assert.StartsWith("t=", header);
        Assert.True(StripeWebhookSignature.IsValid(Payload, header, Secret, Now));
    }

    [Fact]
    public void A_changed_payload_is_refused()
    {
        var header = StripeWebhookSignature.Sign(Payload, Secret, Now);

        Assert.False(StripeWebhookSignature.IsValid(Payload.Replace("paid", "payment_failed"), header, Secret, Now));
    }

    [Fact]
    public void Another_secret_is_refused()
    {
        var header = StripeWebhookSignature.Sign(Payload, "whsec_someone_else", Now);

        Assert.False(StripeWebhookSignature.IsValid(Payload, header, Secret, Now));
    }

    [Fact]
    public void An_old_signature_is_refused_so_requests_cannot_be_replayed()
    {
        var header = StripeWebhookSignature.Sign(Payload, Secret, Now.AddMinutes(-6));

        Assert.False(StripeWebhookSignature.IsValid(Payload, header, Secret, Now));
        Assert.True(StripeWebhookSignature.IsValid(Payload, header, Secret, Now, TimeSpan.FromMinutes(10)));
    }

    [Fact]
    public void Any_one_valid_v1_signature_is_enough()
    {
        // Stripe sends several v1 values while a secret is being rolled.
        var good = StripeWebhookSignature.Sign(Payload, Secret, Now);
        var header = good.Replace("v1=", "v1=deadbeef,v1=");

        Assert.True(StripeWebhookSignature.IsValid(Payload, header, Secret, Now));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("v1=abc")]
    [InlineData("t=notanumber,v1=abc")]
    [InlineData("t=1798761600")]
    public void Malformed_headers_are_refused(string? header)
    {
        Assert.False(StripeWebhookSignature.IsValid(Payload, header, Secret, Now));
    }
}

public class StripeEventParserTests
{
    private static readonly Guid Tenant = Guid.Parse("8a2f3c90-1d1e-4bd6-9a0e-3b54a0c1e001");

    [Fact]
    public void Checkout_completed_gives_the_business_customer_and_subscription()
    {
        var evt = StripeEventParser.Parse($$"""
            {"id":"evt_1","type":"checkout.session.completed","created":1798761600,
             "data":{"object":{"id":"cs_test_1","client_reference_id":"{{Tenant}}","customer":"cus_1","subscription":"sub_1",
                               "payment_status":"paid","metadata":{"plan_code":"pro"} } } }
            """);

        Assert.Equal(Tenant, evt.TenantId);
        Assert.Equal("cus_1", evt.CustomerId);
        Assert.Equal("sub_1", evt.SubscriptionId);
        Assert.Equal("pro", evt.PlanCode);
        Assert.Equal("paid", evt.Status);
        Assert.Equal("cs_test_1", evt.CheckoutId);
        Assert.Equal(new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc), evt.CreatedUtc);
    }

    [Fact]
    public void Subscription_events_read_the_period_end_from_the_older_api_shape()
    {
        var evt = StripeEventParser.Parse("""
            {"id":"evt_2","type":"customer.subscription.updated","created":1798761600,
             "data":{"object":{"id":"sub_1","customer":"cus_1","status":"past_due","cancel_at_period_end":true,
                               "current_period_end":1801440000,
                               "items":{"data":[{"id":"si_1","price":{"id":"price_studio"}}]}}}}
            """);

        Assert.Equal("past_due", evt.Status);
        Assert.Equal("price_studio", evt.PriceId);
        Assert.True(evt.CancelAtPeriodEnd);
        Assert.Equal(new DateTime(2027, 2, 1, 0, 0, 0, DateTimeKind.Utc), evt.CurrentPeriodEndUtc);
    }

    [Fact]
    public void Subscription_events_read_the_period_end_from_the_item_in_newer_api_versions()
    {
        var evt = StripeEventParser.Parse("""
            {"id":"evt_3","type":"customer.subscription.created","created":1798761600,
             "data":{"object":{"id":"sub_1","customer":"cus_1","status":"active",
                               "items":{"data":[{"id":"si_1","current_period_end":1801440000,"price":{"id":"price_pro"}}]}}}}
            """);

        Assert.Equal(new DateTime(2027, 2, 1, 0, 0, 0, DateTimeKind.Utc), evt.CurrentPeriodEndUtc);
        Assert.Null(evt.CancelAtPeriodEnd);
    }

    [Fact]
    public void A_deleted_subscription_reads_as_canceled()
    {
        var evt = StripeEventParser.Parse("""
            {"id":"evt_4","type":"customer.subscription.deleted","created":1798761600,
             "data":{"object":{"id":"sub_1","customer":"cus_1","status":"active"}}}
            """);

        Assert.Equal("canceled", evt.Status);
    }

    [Fact]
    public void Invoices_find_their_subscription_in_both_api_shapes()
    {
        var older = StripeEventParser.Parse("""
            {"id":"evt_5","type":"invoice.payment_failed","created":1,"data":{"object":{"id":"in_1","customer":"cus_1","subscription":"sub_1"}}}
            """);
        var newer = StripeEventParser.Parse($$"""
            {"id":"evt_6","type":"invoice.payment_failed","created":1,"data":{"object":{"id":"in_2","customer":"cus_1",
             "parent":{"type":"subscription_details","subscription_details":{"subscription":"sub_2","metadata":{"tenant_id":"{{Tenant}}"} } } } } }
            """);

        Assert.Equal("sub_1", older.SubscriptionId);
        Assert.Equal("sub_2", newer.SubscriptionId);
        Assert.Equal(Tenant, newer.TenantId);
        Assert.Equal("payment_failed", newer.Status);
    }

    [Fact]
    public void An_event_without_an_id_is_refused()
    {
        Assert.Throws<FormatException>(() => StripeEventParser.Parse("""{"type":"invoice.paid","data":{"object":{}}}"""));
    }
}
