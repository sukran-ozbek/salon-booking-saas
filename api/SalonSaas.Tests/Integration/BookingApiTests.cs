using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using SalonSaas.Api.Domain;
using SalonSaas.Api.Features.Availability;
using SalonSaas.Api.Features.Bookings;
using SalonSaas.Api.Features.Catalog;
using SalonSaas.Api.Notifications;
using static SalonSaas.Tests.Integration.SalonApiFactory;

namespace SalonSaas.Tests.Integration;

public class BookingApiTests
{
    // Wednesday 3 March 2027: Maya and Leo both work.
    private static readonly DateOnly Wednesday = new(2027, 3, 3);

    private static async Task<(ServiceDto Service, SlotDto Slot)> FirstFreeSlot(HttpClient client, string serviceName, DateOnly date)
    {
        var services = await client.GetFromJsonAsync<List<ServiceDto>>("/api/t/lumen/services", Json);
        var service = services!.Single(s => s.Name == serviceName);
        var availability = await client.GetFromJsonAsync<AvailabilityResponse>(
            $"/api/t/lumen/availability?serviceId={service.Id}&date={date:yyyy-MM-dd}", Json);
        Assert.NotEmpty(availability!.Slots);
        return (service, availability.Slots[0]);
    }

    private static object BookingBody(Guid serviceId, Guid? staffId, DateTime start, string email = "new.customer@example.com") => new
    {
        serviceId,
        staffId,
        start,
        customer = new { name = "New Customer", email, phone = "+44 7700 900500" },
        reminderChannel = "Email",
    };

    [Fact]
    public async Task Booking_a_free_slot_confirms_it_and_schedules_the_messages()
    {
        await using var app = await CreateSeededAsync();
        var client = app.CreateClient();
        var (service, slot) = await FirstFreeSlot(client, "Men's cut", Wednesday);

        var response = await client.PostAsJsonAsync("/api/t/lumen/bookings", BookingBody(service.Id, null, slot.StartUtc), Json);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<CreateBookingResponse>(Json);
        Assert.Equal("Confirmed", created!.Booking.Status);
        Assert.Equal(slot.StaffIds[0], created.Booking.StaffId);
        Assert.Equal(28m, created.Booking.Price);
        Assert.True(created.ManageToken.Length >= 40);

        Assert.Contains((created.Booking.Id, NotificationKind.Confirmation), app.Jobs.Enqueued);
        var reminder = Assert.Single(app.Jobs.Scheduled);
        Assert.Equal(slot.StartUtc.AddHours(-24), reminder.RunAtUtc);
    }

    [Fact]
    public async Task The_same_chair_cannot_be_booked_twice()
    {
        await using var app = await CreateSeededAsync();
        var client = app.CreateClient();
        var (service, slot) = await FirstFreeSlot(client, "Men's cut", Wednesday);
        var staffId = slot.StaffIds[0];

        var first = await client.PostAsJsonAsync("/api/t/lumen/bookings", BookingBody(service.Id, staffId, slot.StartUtc), Json);
        var second = await client.PostAsJsonAsync("/api/t/lumen/bookings", BookingBody(service.Id, staffId, slot.StartUtc, "someone.else@example.com"), Json);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        var problem = await second.Content.ReadFromJsonAsync<ProblemDetails>(Json);
        Assert.Equal("slot_unavailable", problem!.Type);
    }

    [Fact]
    public async Task A_start_time_that_was_never_offered_is_rejected()
    {
        await using var app = await CreateSeededAsync();
        var client = app.CreateClient();
        var (service, slot) = await FirstFreeSlot(client, "Men's cut", Wednesday);

        var response = await client.PostAsJsonAsync("/api/t/lumen/bookings", BookingBody(service.Id, null, slot.StartUtc.AddMinutes(7)), Json);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Invalid_details_come_back_as_field_errors()
    {
        await using var app = await CreateSeededAsync();
        var client = app.CreateClient();
        var (service, slot) = await FirstFreeSlot(client, "Men's cut", Wednesday);

        var response = await client.PostAsJsonAsync("/api/t/lumen/bookings", new
        {
            serviceId = service.Id,
            start = slot.StartUtc,
            customer = new { name = "", email = "not-an-email" },
        }, Json);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(Json);
        Assert.Contains("Customer.Email", problem!.Errors.Keys);
        Assert.Contains("Customer.Name", problem.Errors.Keys);
    }

    [Fact]
    public async Task Customer_can_cancel_in_time_and_the_reminder_is_removed()
    {
        await using var app = await CreateSeededAsync();
        var client = app.CreateClient();
        var (service, slot) = await FirstFreeSlot(client, "Gel manicure", Wednesday);
        var created = await (await client.PostAsJsonAsync("/api/t/lumen/bookings", BookingBody(service.Id, null, slot.StartUtc), Json))
            .Content.ReadFromJsonAsync<CreateBookingResponse>(Json);

        var response = await client.PostAsync($"/api/t/lumen/bookings/manage/{created!.ManageToken}/cancel", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var booking = await response.Content.ReadFromJsonAsync<BookingDto>(Json);
        Assert.Equal("Cancelled", booking!.Status);
        Assert.Contains(app.Jobs.Scheduled[0].JobId, app.Jobs.Deleted);
        Assert.Contains((created.Booking.Id, NotificationKind.Cancellation), app.Jobs.Enqueued);

        // The slot is free again.
        var again = await client.PostAsJsonAsync("/api/t/lumen/bookings", BookingBody(service.Id, created.Booking.StaffId, slot.StartUtc, "other@example.com"), Json);
        Assert.Equal(HttpStatusCode.Created, again.StatusCode);
    }

    [Fact]
    public async Task Online_cancellation_closes_shortly_before_the_appointment()
    {
        await using var app = await CreateSeededAsync();
        var client = app.CreateClient();
        var (service, slot) = await FirstFreeSlot(client, "Men's cut", Wednesday);
        var created = await (await client.PostAsJsonAsync("/api/t/lumen/bookings", BookingBody(service.Id, null, slot.StartUtc), Json))
            .Content.ReadFromJsonAsync<CreateBookingResponse>(Json);

        app.Clock.UtcNow = slot.StartUtc.AddMinutes(-60);
        var response = await client.PostAsync($"/api/t/lumen/bookings/manage/{created!.ManageToken}/cancel", null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(Json);
        Assert.Equal("too_late_to_cancel", problem!.Type);
    }

    [Fact]
    public async Task Unknown_manage_link_returns_not_found()
    {
        await using var app = await CreateSeededAsync();

        var response = await app.CreateClient().GetAsync("/api/t/lumen/bookings/manage/does-not-exist");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Sunday_has_no_slots_because_nobody_works()
    {
        await using var app = await CreateSeededAsync();
        var client = app.CreateClient();
        var services = await client.GetFromJsonAsync<List<ServiceDto>>("/api/t/lumen/services", Json);

        var availability = await client.GetFromJsonAsync<AvailabilityResponse>(
            $"/api/t/lumen/availability?serviceId={services![0].Id}&date=2027-03-07", Json);

        Assert.Empty(availability!.Slots);
    }

    [Fact]
    public async Task Reminder_is_sent_only_once_even_if_the_job_runs_twice()
    {
        await using var app = await CreateSeededAsync();
        var client = app.CreateClient();
        var (service, slot) = await FirstFreeSlot(client, "Men's cut", Wednesday);
        var created = await (await client.PostAsJsonAsync("/api/t/lumen/bookings", BookingBody(service.Id, null, slot.StartUtc), Json))
            .Content.ReadFromJsonAsync<CreateBookingResponse>(Json);

        using (var scope = app.Services.CreateScope())
        {
            // The Hangfire job carries the business id; it selects the business before reading the booking.
            var job = scope.ServiceProvider.GetRequiredService<SalonSaas.Api.Jobs.NotificationJob>();
            var tenantId = app.Jobs.TenantIds[0];
            await job.RunAsync(tenantId, created!.Booking.Id, NotificationKind.Reminder, CancellationToken.None);
            await job.RunAsync(tenantId, created.Booking.Id, NotificationKind.Reminder, CancellationToken.None);
        }

        var reminders = app.WithDb(db => db.Notifications.Count(n => n.BookingId == created!.Booking.Id && n.Kind == NotificationKind.Reminder));
        Assert.Equal(1, reminders);
        Assert.True(app.WithDb(db => db.Notifications.First(n => n.BookingId == created!.Booking.Id).Simulated));
    }
}
