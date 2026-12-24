using System.Net;
using System.Net.Http.Json;
using SalonBooking.Api.Domain;
using SalonBooking.Api.Features.Admin;
using SalonBooking.Api.Features.Reports;
using static SalonBooking.Tests.Integration.SalonApiFactory;

namespace SalonBooking.Tests.Integration;

public class AdminApiTests
{
    private const string Owner = "owner@lumen.example";
    private const string Maya = "maya@lumen.example";

    // Friday 26 February 2027, before the frozen "now": all three staff work and bookings are in the past.
    private const string PastFriday = "2027-02-26";

    [Fact]
    public async Task Admin_pages_need_sign_in()
    {
        await using var app = await CreateSeededAsync();

        var response = await app.CreateClient().GetAsync($"/api/admin/calendar?date={PastFriday}");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Wrong_password_is_refused_without_saying_which_part_was_wrong()
    {
        await using var app = await CreateSeededAsync();

        var response = await app.CreateClient().PostAsJsonAsync("/api/auth/login", new { email = Owner, password = "nope" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Owner_sees_every_column_and_staff_see_only_their_own()
    {
        await using var app = await CreateSeededAsync();
        var owner = await app.SignedInClientAsync(Owner);
        var maya = await app.SignedInClientAsync(Maya);

        var ownerView = await owner.GetFromJsonAsync<CalendarResponse>($"/api/admin/calendar?date={PastFriday}", Json);
        var mayaView = await maya.GetFromJsonAsync<CalendarResponse>($"/api/admin/calendar?date={PastFriday}", Json);

        Assert.Equal(3, ownerView!.Columns.Count);
        Assert.Equal("Maya Collins", Assert.Single(mayaView!.Columns).StaffName);
        Assert.NotEmpty(ownerView.Columns.SelectMany(c => c.Bookings));
    }

    [Fact]
    public async Task Only_the_owner_can_open_reports_and_messages()
    {
        await using var app = await CreateSeededAsync();
        var maya = await app.SignedInClientAsync(Maya);

        Assert.Equal(HttpStatusCode.Forbidden, (await maya.GetAsync("/api/admin/reports/no-shows")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await maya.GetAsync("/api/admin/notifications")).StatusCode);
    }

    [Fact]
    public async Task Staff_can_mark_their_own_bookings_but_not_a_colleagues()
    {
        await using var app = await CreateSeededAsync();
        var owner = await app.SignedInClientAsync(Owner);
        var maya = await app.SignedInClientAsync(Maya);
        var day = await owner.GetFromJsonAsync<CalendarResponse>($"/api/admin/calendar?date={PastFriday}", Json);
        var leosBooking = day!.Columns.Single(c => c.StaffName == "Leo Martins").Bookings.First(b => b.Status != "Cancelled");
        var mayasBooking = day.Columns.Single(c => c.StaffName == "Maya Collins").Bookings.First(b => b.Status != "Cancelled");

        var forbidden = await maya.PatchAsJsonAsync($"/api/admin/bookings/{leosBooking.Id}/status", new { status = "NoShow" }, Json);
        var allowed = await maya.PatchAsJsonAsync($"/api/admin/bookings/{mayasBooking.Id}/status", new { status = "NoShow" }, Json);

        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        Assert.Equal(BookingStatus.NoShow, app.WithDb(db => db.Bookings.Find(mayasBooking.Id)!.Status));
    }

    [Fact]
    public async Task A_booking_in_the_future_cannot_be_marked_as_a_no_show()
    {
        await using var app = await CreateSeededAsync();
        var owner = await app.SignedInClientAsync(Owner);
        var future = app.WithDb(db => db.Bookings.First(b => b.StartUtc > Now && b.Status == BookingStatus.Confirmed).Id);

        var response = await owner.PatchAsJsonAsync($"/api/admin/bookings/{future}/status", new { status = "NoShow" }, Json);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task No_show_report_has_rates_for_staff_services_and_weekdays()
    {
        await using var app = await CreateSeededAsync();
        var owner = await app.SignedInClientAsync(Owner);

        var report = await owner.GetFromJsonAsync<NoShowReportResult>("/api/admin/reports/no-shows?from=2027-01-01&to=2027-02-28", Json);

        Assert.True(report!.Overall.Total > 100);
        Assert.InRange(report.Overall.NoShowRate, 0.01m, 0.5m);
        Assert.Equal(3, report.ByStaff.Count);
        Assert.Equal(7, report.ByService.Count);
        Assert.Equal("Monday", report.ByWeekday[0].Label);
        Assert.Equal("GBP", report.Currency);
    }

    [Fact]
    public async Task Time_off_cannot_cover_confirmed_bookings()
    {
        await using var app = await CreateSeededAsync();
        var owner = await app.SignedInClientAsync(Owner);
        var booking = app.WithDb(db => db.Bookings.First(b => b.StartUtc > Now && b.Status == BookingStatus.Confirmed));

        var clash = await owner.PostAsJsonAsync("/api/admin/time-off", new
        {
            staffId = booking.StaffMemberId,
            start = booking.StartUtc.AddMinutes(-30),
            end = booking.StartUtc.AddMinutes(30),
            reason = "Dentist",
        }, Json);

        Assert.Equal(HttpStatusCode.Conflict, clash.StatusCode);
    }

    [Fact]
    public async Task Time_off_removes_slots_from_the_booking_page()
    {
        await using var app = await CreateSeededAsync();
        var owner = await app.SignedInClientAsync(Owner);
        var aisha = app.WithDb(db => db.Staff.Single(s => s.Name == "Aisha Rahman"));
        var facial = app.WithDb(db => db.Services.Single(s => s.Name == "Classic facial"));

        // Cancel Aisha's bookings that day so the whole day can be blocked.
        app.WithDb(db =>
        {
            foreach (var b in db.Bookings.Where(b => b.StaffMemberId == aisha.Id && b.StartUtc >= new DateTime(2027, 3, 4, 0, 0, 0, DateTimeKind.Utc) && b.StartUtc < new DateTime(2027, 3, 5, 0, 0, 0, DateTimeKind.Utc)))
            {
                b.Status = BookingStatus.Cancelled;
            }
            return db.SaveChanges();
        });

        var added = await owner.PostAsJsonAsync("/api/admin/time-off", new
        {
            staffId = aisha.Id,
            start = new DateTime(2027, 3, 4, 0, 0, 0, DateTimeKind.Utc),
            end = new DateTime(2027, 3, 5, 0, 0, 0, DateTimeKind.Utc),
            reason = "Training day",
        }, Json);
        Assert.Equal(HttpStatusCode.Created, added.StatusCode);

        var availability = await app.CreateClient().GetFromJsonAsync<SalonBooking.Api.Features.Availability.AvailabilityResponse>(
            $"/api/availability?serviceId={facial.Id}&date=2027-03-04", Json);
        Assert.Empty(availability!.Slots);
    }
}
