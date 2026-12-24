using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SalonSaas.Api.Billing;
using SalonSaas.Api.Domain;
using SalonSaas.Api.Features.Availability;
using SalonSaas.Api.Features.Bookings;
using SalonSaas.Api.Infrastructure;

namespace SalonSaas.Api.Data;

public class DemoOptions
{
    public const string Section = "Demo";

    /// <summary>Fill an empty database with two fictional businesses, their logins and ten weeks of bookings.</summary>
    public bool Seed { get; set; } = true;

    public string OwnerEmail { get; set; } = "owner@lumen.example";
    public string StaffEmail { get; set; } = "maya@lumen.example";
    public string SecondOwnerEmail { get; set; } = "owner@northside.example";
    public string Password { get; set; } = "demo1234";
}

/// <summary>
/// Creates the demo data: two made-up businesses on the same platform, so tenant isolation can be seen in action.
/// "Lumen Hair & Beauty" is on a paid Studio plan with three staff and past bookings with realistic no-shows;
/// "Northside Barbers" is on a Starter trial. Dates are relative to today, so the demo always looks current.
/// Every name and email is fictional.
/// </summary>
public sealed class DemoDataSeeder(
    IServiceScopeFactory scopes,
    IPasswordHasher<AppUser> hasher,
    IOptions<DemoOptions> demo,
    IOptions<BillingOptions> billing,
    IClock clock,
    ILogger<DemoDataSeeder> logger)
{
    public async Task SeedAsync(CancellationToken ct = default)
    {
        using (var check = scopes.CreateScope())
        {
            if (await check.ServiceProvider.GetRequiredService<AppDbContext>().Tenants.AnyAsync(ct)) return;
        }

        await SeedLumenAsync(ct);
        await SeedNorthsideAsync(ct);
    }

    private async Task SeedLumenAsync(CancellationToken ct)
    {
        var now = clock.UtcNow;
        var tenant = new Tenant
        {
            Slug = "lumen",
            Name = "Lumen Hair & Beauty",
            Tagline = "Hair, nails and skin care in the heart of town",
            Address = "12 Example Street, Springfield",
            Phone = "+44 20 0000 0000",
            Currency = "GBP",
            TimeZone = "Europe/London",
            CreatedAtUtc = now.AddDays(-120),
        };
        tenant.Subscription = new Subscription
        {
            TenantId = tenant.Id,
            PlanCode = Plans.Studio,
            Status = SubscriptionStatus.Active,
            CurrentPeriodEndUtc = now.AddDays(18),
            ProviderCustomerId = "cus_demo_lumen",
            ProviderSubscriptionId = "sub_demo_lumen",
            LastEventAtUtc = now.AddDays(-12),
            UpdatedAtUtc = now.AddDays(-12),
        };

        await SeedBusinessAsync(tenant, (services, staffFor) =>
        {
            services.AddRange(
            [
                Svc("Women's cut & blow-dry", "Hair", 60, 15, 55m, 1, "Consultation, wash, cut and finish."),
                Svc("Men's cut", "Hair", 30, 10, 28m, 2, "Scissor or clipper cut with a hot towel finish."),
                Svc("Full colour", "Colour", 120, 15, 95m, 3, "Root-to-tip colour, includes a gloss."),
                Svc("Balayage", "Colour", 180, 15, 140m, 4, "Hand-painted highlights for a natural, sun-kissed look."),
                Svc("Gel manicure", "Nails", 45, 10, 32m, 5, "Shape, cuticle care and long-lasting gel colour."),
                Svc("Classic facial", "Skin", 60, 10, 60m, 6, "Cleanse, exfoliate, mask and massage."),
                Svc("Brow shape & tint", "Brows", 30, 5, 22m, 7, "Wax, tidy and tint for defined brows."),
            ]);

            var maya = staffFor("Maya Collins", "Senior stylist", "#db2777", 1, [0, 2, 3]);
            var leo = staffFor("Leo Martins", "Stylist", "#2563eb", 2, [0, 1, 2]);
            var aisha = staffFor("Aisha Rahman", "Beauty therapist", "#059669", 3, [4, 5, 6]);

            // Maya: Tue-Sat with a lunch break, late on Thursdays.
            foreach (var d in new[] { DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Friday, DayOfWeek.Saturday })
            {
                Hours(maya, d, "09:00", "13:00");
                Hours(maya, d, "14:00", "18:00");
            }
            Hours(maya, DayOfWeek.Thursday, "11:00", "15:00");
            Hours(maya, DayOfWeek.Thursday, "16:00", "20:00");

            // Leo: Mon-Fri, starts later.
            foreach (var d in new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday })
            {
                Hours(leo, d, "10:00", "14:00");
                Hours(leo, d, "14:30", "19:00");
            }

            // Aisha: Mon and Wed-Sat.
            foreach (var d in new[] { DayOfWeek.Monday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday })
            {
                Hours(aisha, d, "09:30", "13:00");
                Hours(aisha, d, "13:30", "17:30");
            }

            return
            [
                User(demo.Value.OwnerEmail, "Sam Owner (demo)", UserRole.Owner, null),
                User(demo.Value.StaffEmail, "Maya Collins", UserRole.Staff, maya.Id),
            ];
        }, LumenCustomers, seed: 42, ct);
    }

    private async Task SeedNorthsideAsync(CancellationToken ct)
    {
        var now = clock.UtcNow;
        var tenant = new Tenant
        {
            Slug = "northside",
            Name = "Northside Barbers",
            Tagline = "Walk-in feel, booked in advance",
            Address = "3 Sample Road, Springfield",
            Phone = "+44 20 0000 0001",
            Currency = "GBP",
            TimeZone = "Europe/London",
            CreatedAtUtc = now.AddDays(-5),
        };
        tenant.Subscription = new Subscription
        {
            TenantId = tenant.Id,
            PlanCode = Plans.Starter,
            Status = SubscriptionStatus.Trialing,
            TrialEndsAtUtc = now.AddDays(billing.Value.TrialDays - 5),
            UpdatedAtUtc = now.AddDays(-5),
        };

        await SeedBusinessAsync(tenant, (services, staffFor) =>
        {
            services.AddRange(
            [
                Svc("Classic cut", "Hair", 30, 5, 24m, 1, "Clipper and scissor cut, washed and styled."),
                Svc("Skin fade", "Hair", 45, 5, 30m, 2, "Sharp fade with a line-up."),
                Svc("Beard trim", "Beard", 20, 5, 15m, 3, "Shape and tidy with a hot towel."),
            ]);

            var jonas = staffFor("Jonas Webb", "Barber", "#ea580c", 1, [0, 1, 2]);
            foreach (var d in new[] { DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday })
            {
                Hours(jonas, d, "09:00", "17:00");
            }

            return [User(demo.Value.SecondOwnerEmail, "Jonas Webb (demo)", UserRole.Owner, null)];
        }, NorthsideCustomers, seed: 7, ct);
    }

    private delegate StaffMember StaffFactory(string name, string title, string color, int order, int[] serviceIndexes);

    /// <summary>Adds one business with its own scope, so the tenant context stamps every row with this business only.</summary>
    private async Task SeedBusinessAsync(
        Tenant tenant,
        Func<List<Service>, StaffFactory, List<AppUser>> build,
        string[] customerNames,
        int seed,
        CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().Set(tenant);
        db.Tenants.Add(tenant);

        var rng = new Random(seed);
        var tz = tenant.GetTimeZone();
        var services = new List<Service>();
        var staff = new List<StaffMember>();
        var users = build(services, (name, title, color, order, indexes) =>
        {
            var member = Staff(name, title, color, order, indexes.Select(i => services[i]).ToArray());
            staff.Add(member);
            return member;
        });

        db.Services.AddRange(services);
        db.Staff.AddRange(staff);
        db.Users.AddRange(users);

        var domain = tenant.Slug + "-customer.example";
        var customers = customerNames
            .Select((n, i) => new Customer
            {
                Name = n,
                Email = $"{n.ToLowerInvariant().Replace(' ', '.')}@{domain}",
                Phone = $"+44 7700 900{i:000}",
                CreatedAtUtc = tenant.CreatedAtUtc,
            })
            .ToList();
        db.Customers.AddRange(customers);

        var now = clock.UtcNow;
        var today = DateOnly.FromDateTime(AvailabilityCalculator.ToLocal(now, tz));
        var firstDay = DateOnly.FromDateTime(AvailabilityCalculator.ToLocal(tenant.CreatedAtUtc, tz));
        if (firstDay < today.AddDays(-70)) firstDay = today.AddDays(-70);
        var bookings = new List<Booking>();

        for (var date = firstDay; date <= today.AddDays(14); date = date.AddDays(1))
        {
            var future = date > today;
            foreach (var person in staff)
            {
                foreach (var block in person.WorkingHours.Where(w => w.DayOfWeek == date.DayOfWeek))
                {
                    var cursor = date.ToDateTime(block.Start);
                    var end = date.ToDateTime(block.End);
                    while (cursor < end)
                    {
                        var fill = future ? 0.12 : 0.72;
                        if (rng.NextDouble() > fill)
                        {
                            cursor = cursor.AddMinutes(30);
                            continue;
                        }

                        var options = person.StaffServices.Select(ss => ss.Service).ToList();
                        var service = options[rng.Next(options.Count)];
                        if (cursor.AddMinutes(service.DurationMinutes) > end)
                        {
                            cursor = cursor.AddMinutes(30);
                            continue;
                        }

                        var startUtc = AvailabilityCalculator.ToUtc(cursor, tz);
                        if (startUtc is not null && (!future || startUtc > now.AddHours(2)))
                        {
                            bookings.Add(MakeBooking(person, service, customers[rng.Next(customers.Count)], startUtc.Value, now, tenant.CreatedAtUtc, rng));
                        }

                        cursor = cursor.AddMinutes(service.DurationMinutes + service.BufferMinutes);
                        // Round up to the next 15 minutes so starts look like real bookings.
                        var extra = (15 - cursor.Minute % 15) % 15;
                        cursor = cursor.AddMinutes(extra);
                    }
                }
            }
        }

        db.Bookings.AddRange(bookings);
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Seeded demo business {Slug} with {Count} bookings", tenant.Slug, bookings.Count);
    }

    private static Booking MakeBooking(StaffMember staff, Service service, Customer customer, DateTime startUtc, DateTime now, DateTime earliest, Random rng)
    {
        var booking = new Booking
        {
            StaffMemberId = staff.Id,
            ServiceId = service.Id,
            Customer = customer,
            StartUtc = startUtc,
            EndUtc = startUtc.AddMinutes(service.DurationMinutes),
            BlockedUntilUtc = startUtc.AddMinutes(service.DurationMinutes + service.BufferMinutes),
            Price = service.Price,
            ManageToken = BookingService.NewToken(),
            CreatedAtUtc = startUtc.AddDays(-rng.Next(1, 21)),
        };
        if (booking.CreatedAtUtc > now) booking.CreatedAtUtc = now.AddDays(-1);
        if (booking.CreatedAtUtc < earliest) booking.CreatedAtUtc = earliest;

        if (startUtc > now) return booking;

        // Realistic-looking pattern: Monday mornings and short services are missed more often.
        var noShowChance = 0.07;
        if (startUtc.DayOfWeek == DayOfWeek.Monday) noShowChance += 0.06;
        if (service.DurationMinutes <= 30) noShowChance += 0.05;

        var roll = rng.NextDouble();
        if (roll < noShowChance)
        {
            booking.Status = BookingStatus.NoShow;
            booking.StatusChangedAtUtc = booking.EndUtc.AddMinutes(10);
        }
        else if (roll < noShowChance + 0.07)
        {
            booking.Status = BookingStatus.Cancelled;
            // About a third cancel at the last minute.
            booking.StatusChangedAtUtc = rng.NextDouble() < 0.35 ? startUtc.AddMinutes(-45) : startUtc.AddDays(-2);
        }
        else
        {
            booking.Status = BookingStatus.Completed;
            booking.StatusChangedAtUtc = booking.EndUtc;
        }

        return booking;
    }

    private static Service Svc(string name, string category, int minutes, int buffer, decimal price, int order, string description) =>
        new() { Name = name, Category = category, DurationMinutes = minutes, BufferMinutes = buffer, Price = price, SortOrder = order, Description = description };

    private static StaffMember Staff(string name, string title, string color, int order, params Service[] services)
    {
        var s = new StaffMember { Name = name, Title = title, Color = color, SortOrder = order };
        s.StaffServices.AddRange(services.Select(x => new StaffService { StaffMember = s, Service = x, ServiceId = x.Id, StaffMemberId = s.Id }));
        return s;
    }

    private static void Hours(StaffMember s, DayOfWeek day, string start, string end) =>
        s.WorkingHours.Add(new WorkingHours { StaffMemberId = s.Id, DayOfWeek = day, Start = TimeOnly.Parse(start), End = TimeOnly.Parse(end) });

    private AppUser User(string email, string name, UserRole role, Guid? staffId)
    {
        var u = new AppUser { Email = email.ToLowerInvariant(), DisplayName = name, Role = role, StaffMemberId = staffId };
        u.PasswordHash = hasher.HashPassword(u, demo.Value.Password);
        return u;
    }

    private static readonly string[] LumenCustomers =
    [
        "Olivia Bennett", "Noah Clarke", "Amelia Hughes", "Jack Turner", "Isla Morgan", "Harry Walsh",
        "Ava Fletcher", "Oscar Reid", "Mia Patel", "George Ellis", "Grace Kim", "Leo Sullivan",
        "Sophie Grant", "Arthur Shaw", "Lily Brooks", "Freddie Cole", "Ella Murray", "Theo Price",
        "Chloe Webb", "Henry Doyle", "Zara Ahmed", "Max Fischer", "Ruby Lane", "Elif Demir",
    ];

    private static readonly string[] NorthsideCustomers =
    [
        "Callum Price", "Dev Shah", "Owen Hart", "Luca Romano", "Kofi Mensah", "Ryan Doyle", "Ben Carter", "Emre Kaya",
    ];
}
