using SalonBooking.Api.Domain;
using SalonBooking.Api.Features.Admin;
using SalonBooking.Api.Features.Bookings;

namespace SalonBooking.Tests.Unit;

public class ValidatorTests
{
    private static CreateBookingRequest Valid(ReminderChannel channel = ReminderChannel.Email, string? phone = null) =>
        new(Guid.NewGuid(), null, DateTimeOffset.UtcNow.AddDays(1), new CustomerInput("Ava Fletcher", "ava@example.com", phone), channel);

    [Fact]
    public void A_complete_booking_request_is_valid() =>
        Assert.True(new CreateBookingRequestValidator().Validate(Valid()).IsValid);

    [Fact]
    public void Sms_reminders_need_a_phone_number()
    {
        var result = new CreateBookingRequestValidator().Validate(Valid(ReminderChannel.Sms));

        Assert.Contains(result.Errors, e => e.PropertyName == "Customer.Phone");
    }

    [Theory]
    [InlineData("+44 7700 900123", true)]
    [InlineData("0532 123 45 67", true)]
    [InlineData("call me", false)]
    public void Phone_numbers_are_checked_loosely(string phone, bool valid) =>
        Assert.Equal(valid, new CreateBookingRequestValidator().Validate(Valid(phone: phone)).IsValid);

    [Fact]
    public void Staff_cannot_set_a_booking_back_to_confirmed() =>
        Assert.False(new UpdateStatusRequestValidator().Validate(new UpdateStatusRequest(BookingStatus.Confirmed)).IsValid);

    [Fact]
    public void Time_off_must_end_after_it_starts()
    {
        var now = DateTimeOffset.UtcNow;
        Assert.False(new TimeOffRequestValidator().Validate(new TimeOffRequest(Guid.NewGuid(), now, now.AddHours(-1), null)).IsValid);
    }
}
