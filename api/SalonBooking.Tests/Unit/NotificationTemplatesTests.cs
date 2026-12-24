using SalonBooking.Api.Domain;
using SalonBooking.Api.Notifications;

namespace SalonBooking.Tests.Unit;

public class NotificationTemplatesTests
{
    private static readonly BookingMessageData Data = new(
        "Lumen Hair & Beauty", "+44 20 0000 0000", "Olivia Bennett", "Men's cut", "Leo Martins",
        new DateTime(2027, 1, 12, 14, 30, 0), 28m, "GBP", "https://salon.example/manage/abc", 2);

    [Fact]
    public void Confirmation_has_the_details_and_the_manage_link()
    {
        var text = NotificationTemplates.Build(NotificationKind.Confirmation, Data);

        Assert.Contains("Tuesday 12 January at 14:30", text.Subject);
        Assert.Contains("Hi Olivia,", text.EmailBody);
        Assert.Contains("£28.00", text.EmailBody);
        Assert.Contains("https://salon.example/manage/abc", text.EmailBody);
        Assert.Contains("https://salon.example/manage/abc", text.SmsBody);
    }

    [Fact]
    public void Sms_texts_stay_short()
    {
        foreach (var kind in Enum.GetValues<NotificationKind>())
        {
            Assert.True(NotificationTemplates.Build(kind, Data).SmsBody.Length <= 160 * 2, $"{kind} SMS is too long");
        }
    }

    [Theory]
    [InlineData("EUR", "€10.50")]
    [InlineData("USD", "$10.50")]
    [InlineData("CHF", "CHF 10.50")]
    public void Formats_prices_by_currency(string currency, string expected) =>
        Assert.Equal(expected, NotificationTemplates.FormatPrice(10.5m, currency));
}
