using SalonSaas.Api.Features.Admin;
using SalonSaas.Api.Features.Platform;

namespace SalonSaas.Tests.Unit;

public class SignupAndSetupValidatorTests
{
    [Theory]
    [InlineData("lumen")]
    [InlineData("fern-nails")]
    [InlineData("studio-42")]
    public void Good_booking_addresses_pass(string slug) => Assert.Null(SlugRules.Problem(slug));

    [Theory]
    [InlineData("ab")]
    [InlineData("-lumen")]
    [InlineData("lumen-")]
    [InlineData("Lumen")]
    [InlineData("lumen hair")]
    [InlineData("lu--men")]
    [InlineData("admin")]
    [InlineData("signup")]
    public void Bad_or_reserved_addresses_are_refused(string slug) => Assert.NotNull(SlugRules.Problem(slug));

    [Fact]
    public void An_address_is_suggested_from_the_business_name()
    {
        Assert.Equal("lumen-hair-beauty", SlugRules.Suggest("Lumen Hair & Beauty"));
        Assert.Equal("north-side-barbers", SlugRules.Suggest("  North-Side Barbers!! "));
    }

    [Fact]
    public void Signup_needs_a_real_time_zone_a_supported_currency_and_a_longer_password()
    {
        var validator = new SignupRequestValidator();

        Assert.True(validator.Validate(new SignupRequest("Fern Nails", "fern-nails", "Ida", "ida@fern.example", "longenough", "Europe/Istanbul", "TRY")).IsValid);

        var bad = validator.Validate(new SignupRequest("Fern Nails", "fern-nails", "Ida", "ida@fern.example", "short", "Mars/Olympus", "BTC"));
        Assert.Contains(bad.Errors, e => e.PropertyName == "Password");
        Assert.Contains(bad.Errors, e => e.PropertyName == "TimeZone");
        Assert.Contains(bad.Errors, e => e.PropertyName == "Currency");
    }

    private static StaffRequest Staff(params HoursBlock[] hours) =>
        new("Deniz Ak", "Nail artist", "#7c3aed", true, 1, [], hours);

    [Fact]
    public void Working_hours_can_have_a_lunch_break()
    {
        var result = new StaffRequestValidator().Validate(Staff(
            new HoursBlock(DayOfWeek.Monday, "09:00", "13:00"),
            new HoursBlock(DayOfWeek.Monday, "14:00", "18:00")));

        Assert.True(result.IsValid);
    }

    [Fact]
    public void Overlapping_or_backwards_working_hours_are_refused()
    {
        var validator = new StaffRequestValidator();

        Assert.False(validator.Validate(Staff(
            new HoursBlock(DayOfWeek.Monday, "09:00", "13:00"),
            new HoursBlock(DayOfWeek.Monday, "12:00", "18:00"))).IsValid);
        Assert.False(validator.Validate(Staff(new HoursBlock(DayOfWeek.Monday, "18:00", "09:00"))).IsValid);
        Assert.False(validator.Validate(Staff(new HoursBlock(DayOfWeek.Monday, "9am", "5pm"))).IsValid);
    }

    [Fact]
    public void Staff_colour_must_be_a_hex_value()
    {
        Assert.False(new StaffRequestValidator().Validate(Staff() with { Color = "purple" }).IsValid);
    }
}
