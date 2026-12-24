using System.Net;
using Microsoft.Extensions.Options;
using SalonSaas.Api.Billing;
using SalonSaas.Api.Domain;

namespace SalonSaas.Tests.Unit;

/// <summary>Checks what the Stripe provider would send, against a fake HTTP handler. Nothing reaches Stripe.</summary>
public class StripeBillingProviderTests
{
    private sealed class RecordingHandler(params (HttpStatusCode Status, string Body)[] responses) : HttpMessageHandler
    {
        private int _next;
        public List<(HttpMethod Method, string Path, string? Authorization, Dictionary<string, string> Form)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var form = new Dictionary<string, string>();
            if (request.Content is not null)
            {
                foreach (var pair in (await request.Content.ReadAsStringAsync(ct)).Split('&', StringSplitOptions.RemoveEmptyEntries))
                {
                    var kv = pair.Split('=', 2);
                    form[WebUtility.UrlDecode(kv[0])] = WebUtility.UrlDecode(kv[1]);
                }
            }
            Requests.Add((request.Method, request.RequestUri!.AbsolutePath, request.Headers.Authorization?.ToString(), form));
            var (status, body) = responses[Math.Min(_next++, responses.Length - 1)];
            return new HttpResponseMessage(status) { Content = new StringContent(body) };
        }
    }

    private static IOptions<BillingOptions> Options(string key = "sk_test_123") => Microsoft.Extensions.Options.Options.Create(new BillingOptions
    {
        Provider = "Stripe",
        WebhookSecret = "whsec_x",
        Stripe = new StripeOptions
        {
            SecretKey = key,
            Prices = new() { [Plans.Starter] = "price_starter", [Plans.Studio] = "price_studio", [Plans.Pro] = "price_pro" },
        },
    });

    private static readonly Tenant Business = new() { Slug = "lumen", Name = "Lumen" };

    [Theory]
    [InlineData("sk_live_123")]
    [InlineData("")]
    [InlineData("rk_test_123")]
    public void Anything_but_a_test_mode_key_is_refused(string key)
    {
        var error = Assert.Throws<InvalidOperationException>(() => new StripeBillingProvider(new HttpClient(), Options(key)));
        Assert.Contains("test-mode key", error.Message);
    }

    [Fact]
    public async Task Checkout_asks_for_a_subscription_with_the_plan_price_and_the_business_in_metadata()
    {
        var handler = new RecordingHandler((HttpStatusCode.OK, """{"id":"cs_test_1","url":"https://checkout.stripe.com/c/pay/cs_test_1"}"""));
        var provider = new StripeBillingProvider(new HttpClient(handler), Options());

        var session = await provider.CreateCheckoutAsync(
            new CheckoutRequest(Business, Plans.Get(Plans.Studio), "owner@lumen.example", null, "https://app.example/ok", "https://app.example/back"),
            CancellationToken.None);

        Assert.Equal("cs_test_1", session.Id);
        Assert.Equal("https://checkout.stripe.com/c/pay/cs_test_1", session.Url);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("/v1/checkout/sessions", request.Path);
        Assert.Equal("Bearer sk_test_123", request.Authorization);
        Assert.Equal("subscription", request.Form["mode"]);
        Assert.Equal("price_studio", request.Form["line_items[0][price]"]);
        Assert.Equal(Business.Id.ToString(), request.Form["client_reference_id"]);
        Assert.Equal(Business.Id.ToString(), request.Form["subscription_data[metadata][tenant_id]"]);
        Assert.Equal("studio", request.Form["subscription_data[metadata][plan_code]"]);
        Assert.Equal("owner@lumen.example", request.Form["customer_email"]);
        Assert.False(request.Form.ContainsKey("customer"));
    }

    [Fact]
    public async Task A_returning_customer_is_reused_instead_of_creating_a_new_one()
    {
        var handler = new RecordingHandler((HttpStatusCode.OK, """{"id":"cs_test_2","url":"https://checkout.stripe.com/x"}"""));
        var provider = new StripeBillingProvider(new HttpClient(handler), Options());

        await provider.CreateCheckoutAsync(
            new CheckoutRequest(Business, Plans.Get(Plans.Pro), "owner@lumen.example", "cus_existing", "https://a/ok", "https://a/back"),
            CancellationToken.None);

        Assert.Equal("cus_existing", handler.Requests[0].Form["customer"]);
        Assert.False(handler.Requests[0].Form.ContainsKey("customer_email"));
    }

    [Fact]
    public async Task Changing_plan_swaps_the_price_on_the_existing_item_with_proration()
    {
        var handler = new RecordingHandler(
            (HttpStatusCode.OK, """{"id":"sub_1","items":{"data":[{"id":"si_42"}]}}"""),
            (HttpStatusCode.OK, """{"id":"sub_1"}"""));
        var provider = new StripeBillingProvider(new HttpClient(handler), Options());
        var subscription = new Subscription { PlanCode = Plans.Studio, ProviderSubscriptionId = "sub_1" };

        await provider.ChangePlanAsync(subscription, Plans.Get(Plans.Pro), CancellationToken.None);

        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal(HttpMethod.Get, handler.Requests[0].Method);
        Assert.Equal("/v1/subscriptions/sub_1", handler.Requests[1].Path);
        Assert.Equal("si_42", handler.Requests[1].Form["items[0][id]"]);
        Assert.Equal("price_pro", handler.Requests[1].Form["items[0][price]"]);
        Assert.Equal("create_prorations", handler.Requests[1].Form["proration_behavior"]);
    }

    [Fact]
    public async Task Cancelling_sets_cancel_at_period_end()
    {
        var handler = new RecordingHandler((HttpStatusCode.OK, """{"id":"sub_1"}"""));
        var provider = new StripeBillingProvider(new HttpClient(handler), Options());

        await provider.SetCancelAtPeriodEndAsync(new Subscription { PlanCode = Plans.Pro, ProviderSubscriptionId = "sub_1" }, true, CancellationToken.None);

        Assert.Equal("true", handler.Requests[0].Form["cancel_at_period_end"]);
    }

    [Fact]
    public async Task Stripe_errors_come_back_with_stripes_message()
    {
        var handler = new RecordingHandler((HttpStatusCode.BadRequest, """{"error":{"message":"No such price: 'price_studio'"}}"""));
        var provider = new StripeBillingProvider(new HttpClient(handler), Options());

        var error = await Assert.ThrowsAsync<BillingProviderException>(() => provider.CreateCheckoutAsync(
            new CheckoutRequest(Business, Plans.Get(Plans.Studio), "o@x.example", null, "https://a/ok", "https://a/back"), CancellationToken.None));

        Assert.Equal(400, error.ProviderStatusCode);
        Assert.Contains("No such price", error.Message);
    }
}
