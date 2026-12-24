using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SalonSaas.Api.Data;
using SalonSaas.Api.Domain;
using SalonSaas.Api.Features.Admin;
using SalonSaas.Api.Features.Availability;
using SalonSaas.Api.Features.Bookings;
using SalonSaas.Api.Features.Catalog;
using SalonSaas.Api.Infrastructure;
using static SalonSaas.Tests.Integration.SalonApiFactory;

namespace SalonSaas.Tests.Integration;

/// <summary>Two demo businesses share one database. None of these requests may see the other business's data.</summary>
public class TenantIsolationTests
{
    private const string LumenOwner = "owner@lumen.example";
    private const string NorthsideOwner = "owner@northside.example";
    private static readonly DateOnly Wednesday = new(2027, 3, 3);

    [Fact]
    public async Task Each_booking_page_lists_only_its_own_services_and_staff()
    {
        await using var app = await CreateSeededAsync();
        var client = app.CreateClient();

        var lumen = await client.GetFromJsonAsync<List<ServiceDto>>("/api/t/lumen/services", Json);
        var northside = await client.GetFromJsonAsync<List<ServiceDto>>("/api/t/northside/services", Json);
        var northsideStaff = await client.GetFromJsonAsync<List<StaffDto>>("/api/t/northside/staff", Json);

        Assert.Equal(7, lumen!.Count);
        Assert.Equal(["Classic cut", "Skin fade", "Beard trim"], northside!.Select(s => s.Name));
        Assert.Equal("Jonas Webb", Assert.Single(northsideStaff!).Name);
    }

    [Fact]
    public async Task An_unknown_business_address_is_404()
    {
        await using var app = await CreateSeededAsync();
        var response = await app.CreateClient().GetAsync("/api/t/no-such-business/services");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task One_businesss_service_cannot_be_booked_through_anothers_page()
    {
        await using var app = await CreateSeededAsync();
        var client = app.CreateClient();
        var mensCut = (await client.GetFromJsonAsync<List<ServiceDto>>("/api/t/lumen/services", Json))!.Single(s => s.Name == "Men's cut");

        var availability = await client.GetAsync($"/api/t/northside/availability?serviceId={mensCut.Id}&date={Wednesday:yyyy-MM-dd}");

        Assert.Equal(HttpStatusCode.NotFound, availability.StatusCode);
    }

    [Fact]
    public async Task A_manage_link_works_only_under_its_own_business()
    {
        await using var app = await CreateSeededAsync();
        var client = app.CreateClient();
        var services = await client.GetFromJsonAsync<List<ServiceDto>>("/api/t/lumen/services", Json);
        var service = services!.Single(s => s.Name == "Men's cut");
        var slot = (await client.GetFromJsonAsync<AvailabilityResponse>(
            $"/api/t/lumen/availability?serviceId={service.Id}&date={Wednesday:yyyy-MM-dd}", Json))!.Slots[0];
        var created = await (await client.PostAsJsonAsync("/api/t/lumen/bookings", new
        {
            serviceId = service.Id,
            start = slot.StartUtc,
            customer = new { name = "Ada Test", email = "ada@example.com" },
        }, Json)).Content.ReadFromJsonAsync<CreateBookingResponse>(Json);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/t/lumen/bookings/manage/{created!.ManageToken}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/t/northside/bookings/manage/{created.ManageToken}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync($"/api/t/northside/bookings/manage/{created.ManageToken}/cancel", null)).StatusCode);
    }

    [Fact]
    public async Task An_owner_sees_only_their_own_calendar_and_cannot_touch_the_other_businesss_bookings()
    {
        await using var app = await CreateSeededAsync();
        var northside = await app.SignedInClientAsync(NorthsideOwner);
        var lumenBooking = app.WithDb(db => db.Bookings.First(b => b.StartUtc < Now && b.Status == BookingStatus.Completed).Id);

        var calendar = await northside.GetFromJsonAsync<CalendarResponse>("/api/admin/calendar?date=2027-03-03", Json);
        var patch = await northside.PatchAsJsonAsync($"/api/admin/bookings/{lumenBooking}/status", new { status = "NoShow" }, Json);

        Assert.Equal("Jonas Webb", Assert.Single(calendar!.Columns).StaffName);
        Assert.Equal(HttpStatusCode.NotFound, patch.StatusCode);
        Assert.Equal(BookingStatus.Completed, app.WithDb(db => db.Bookings.First(b => b.Id == lumenBooking).Status));
    }

    [Fact]
    public async Task An_owner_cannot_edit_or_link_another_businesss_services()
    {
        await using var app = await CreateSeededAsync();
        var northside = await app.SignedInClientAsync(NorthsideOwner);
        var lumenService = app.WithDb(db => db.Services.First().Id);
        var jonas = app.WithDb(db => db.Staff.Single(), "northside");

        var edit = await northside.PutAsJsonAsync($"/api/admin/services/{lumenService}", new
        {
            name = "Hijacked", category = "Hair", durationMinutes = 30, bufferMinutes = 0, price = 1,
        }, Json);
        var link = await northside.PutAsJsonAsync($"/api/admin/staff/{jonas.Id}", new
        {
            name = jonas.Name, title = jonas.Title, color = jonas.Color, isActive = true, sortOrder = 1,
            serviceIds = new[] { lumenService },
            workingHours = Array.Empty<object>(),
        }, Json);

        Assert.Equal(HttpStatusCode.NotFound, edit.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, link.StatusCode);
        Assert.NotEqual("Hijacked", app.WithDb(db => db.Services.First(s => s.Id == lumenService).Name));
    }

    [Fact]
    public async Task The_messages_page_shows_only_the_owners_own_customers()
    {
        await using var app = await CreateSeededAsync();
        var lumen = await app.SignedInClientAsync(LumenOwner);
        var northside = await app.SignedInClientAsync(NorthsideOwner);
        using (var scope = app.Services.CreateScope())
        {
            var job = scope.ServiceProvider.GetRequiredService<SalonSaas.Api.Jobs.NotificationJob>();
            var (tenantId, bookingId) = app.WithDb(db => (db.Tenants.Single(t => t.Slug == "lumen").Id, db.Bookings.First(b => b.StartUtc > Now).Id));
            await job.RunAsync(tenantId, bookingId, NotificationKind.Confirmation, CancellationToken.None);
        }

        var lumenMessages = await lumen.GetFromJsonAsync<List<NotificationDto>>("/api/admin/notifications", Json);
        var northsideMessages = await northside.GetFromJsonAsync<List<NotificationDto>>("/api/admin/notifications", Json);

        Assert.NotEmpty(lumenMessages!);
        Assert.Empty(northsideMessages!);
    }

    [Fact]
    public async Task The_same_customer_email_is_a_separate_customer_at_each_business()
    {
        await using var app = await CreateSeededAsync();
        var client = app.CreateClient();
        foreach (var slug in new[] { "lumen", "northside" })
        {
            var service = (await client.GetFromJsonAsync<List<ServiceDto>>($"/api/t/{slug}/services", Json))![0];
            var slot = (await client.GetFromJsonAsync<AvailabilityResponse>(
                $"/api/t/{slug}/availability?serviceId={service.Id}&date={Wednesday:yyyy-MM-dd}", Json))!.Slots[0];
            var response = await client.PostAsJsonAsync($"/api/t/{slug}/bookings", new
            {
                serviceId = service.Id,
                start = slot.StartUtc,
                customer = new { name = "Sam Shared", email = "sam.shared@example.com" },
            }, Json);
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        }

        Assert.Equal(1, app.WithDb(db => db.Customers.Count(c => c.Email == "sam.shared@example.com")));
        Assert.Equal(1, app.WithDb(db => db.Customers.Count(c => c.Email == "sam.shared@example.com"), "northside"));
        Assert.Equal(2, app.WithDb(db => db.Customers.IgnoreQueryFilters().Count(c => c.Email == "sam.shared@example.com")));
    }

    [Fact]
    public async Task With_no_business_selected_the_database_returns_nothing()
    {
        await using var app = await CreateSeededAsync();
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        Assert.Equal(0, await db.Bookings.CountAsync());
        Assert.Equal(0, await db.Users.CountAsync());
        Assert.True(await db.Bookings.IgnoreQueryFilters().AnyAsync());
    }

    [Fact]
    public async Task Saving_a_row_for_another_business_is_refused()
    {
        await using var app = await CreateSeededAsync();
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var lumen = await db.Tenants.SingleAsync(t => t.Slug == "lumen");
        var northside = await db.Tenants.SingleAsync(t => t.Slug == "northside");
        scope.ServiceProvider.GetRequiredService<ITenantContext>().Set(lumen);

        db.Services.Add(new Service { TenantId = northside.Id, Name = "Sneaky", Category = "Hair", DurationMinutes = 30 });

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        Assert.Contains("another business", error.Message);
    }

    [Fact]
    public async Task Background_jobs_carry_the_business_they_were_queued_for()
    {
        await using var app = await CreateSeededAsync();
        var client = app.CreateClient();
        var service = (await client.GetFromJsonAsync<List<ServiceDto>>("/api/t/northside/services", Json))![0];
        var slot = (await client.GetFromJsonAsync<AvailabilityResponse>(
            $"/api/t/northside/availability?serviceId={service.Id}&date={Wednesday:yyyy-MM-dd}", Json))!.Slots[0];

        await client.PostAsJsonAsync("/api/t/northside/bookings", new
        {
            serviceId = service.Id,
            start = slot.StartUtc,
            customer = new { name = "Job Test", email = "job@example.com" },
        }, Json);

        var northsideId = app.WithDb(db => db.Tenants.Single(t => t.Slug == "northside").Id);
        Assert.NotEmpty(app.Jobs.TenantIds);
        Assert.All(app.Jobs.TenantIds, id => Assert.Equal(northsideId, id));
    }
}
