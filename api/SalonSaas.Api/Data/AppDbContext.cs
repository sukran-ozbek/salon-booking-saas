using Microsoft.EntityFrameworkCore;
using SalonSaas.Api.Domain;
using SalonSaas.Api.Infrastructure;

namespace SalonSaas.Api.Data;

/// <summary>
/// One database for every business (shared schema). Isolation comes from two rules applied here, so no feature
/// code can forget them:
/// 1. Every query on a tenant-owned table is filtered to the current business (global query filter).
/// 2. Every new tenant-owned row is stamped with the current business, and a row for another business is refused.
/// </summary>
public class AppDbContext(DbContextOptions<AppDbContext> options, ITenantContext tenants) : DbContext(options)
{
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<Subscription> Subscriptions => Set<Subscription>();
    public DbSet<BillingEventLog> BillingEvents => Set<BillingEventLog>();

    public DbSet<Service> Services => Set<Service>();
    public DbSet<StaffMember> Staff => Set<StaffMember>();
    public DbSet<StaffService> StaffServices => Set<StaffService>();
    public DbSet<WorkingHours> WorkingHours => Set<WorkingHours>();
    public DbSet<TimeOff> TimeOff => Set<TimeOff>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Booking> Bookings => Set<Booking>();
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<NotificationLog> Notifications => Set<NotificationLog>();

    /// <summary>Read by the query filters. With no business selected nothing matches, so a missing tenant leaks nothing.</summary>
    private Guid CurrentTenantId => tenants.TenantId ?? Guid.Empty;

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        StampTenant();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        StampTenant();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void StampTenant()
    {
        foreach (var entry in ChangeTracker.Entries<ITenantOwned>())
        {
            if (entry.State == EntityState.Added && entry.Entity.TenantId == Guid.Empty)
            {
                entry.Entity.TenantId = tenants.TenantId
                    ?? throw new InvalidOperationException($"Can't save a new {entry.Entity.GetType().Name} without a business selected.");
            }

            if (entry.State is EntityState.Added or EntityState.Modified && tenants.TenantId is { } current && entry.Entity.TenantId != current)
            {
                throw new InvalidOperationException($"Refused to save a {entry.Entity.GetType().Name} that belongs to another business.");
            }
        }
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        // Needed for the exclusion constraint that stops double bookings (see the InitialCreate migration).
        b.HasPostgresExtension("btree_gist");

        b.Entity<Tenant>(e =>
        {
            e.Property(x => x.Slug).HasMaxLength(40);
            e.Property(x => x.Name).HasMaxLength(120);
            e.Property(x => x.Tagline).HasMaxLength(200);
            e.Property(x => x.Address).HasMaxLength(200);
            e.Property(x => x.Phone).HasMaxLength(32);
            e.Property(x => x.Currency).HasMaxLength(3);
            e.Property(x => x.TimeZone).HasMaxLength(64);
            e.HasIndex(x => x.Slug).IsUnique();
            e.HasOne(x => x.Subscription).WithOne(s => s.Tenant).HasForeignKey<Subscription>(s => s.TenantId);
        });

        b.Entity<Subscription>(e =>
        {
            e.Property(x => x.PlanCode).HasMaxLength(32);
            e.Property(x => x.PendingPlanCode).HasMaxLength(32);
            e.Property(x => x.ProviderCustomerId).HasMaxLength(255);
            e.Property(x => x.ProviderSubscriptionId).HasMaxLength(255);
            e.Property(x => x.PendingCheckoutId).HasMaxLength(255);
            e.HasIndex(x => x.TenantId).IsUnique();
            e.HasIndex(x => x.ProviderSubscriptionId);
            e.HasIndex(x => x.ProviderCustomerId);
            e.HasIndex(x => x.PendingCheckoutId);
        });

        b.Entity<BillingEventLog>(e =>
        {
            e.Property(x => x.Id).HasMaxLength(255);
            e.Property(x => x.Type).HasMaxLength(100);
            e.Property(x => x.Outcome).HasMaxLength(200);
        });

        b.Entity<Service>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(120);
            e.Property(x => x.Category).HasMaxLength(60);
            e.Property(x => x.Description).HasMaxLength(500);
            e.Property(x => x.Price).HasPrecision(10, 2);
            e.HasIndex(x => x.TenantId);
        });

        b.Entity<StaffMember>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(120);
            e.Property(x => x.Title).HasMaxLength(120);
            e.Property(x => x.Color).HasMaxLength(9);
            e.HasIndex(x => x.TenantId);
        });

        b.Entity<StaffService>(e =>
        {
            e.HasKey(x => new { x.StaffMemberId, x.ServiceId });
            e.HasOne(x => x.StaffMember).WithMany(s => s.StaffServices).HasForeignKey(x => x.StaffMemberId);
            e.HasOne(x => x.Service).WithMany(s => s.StaffServices).HasForeignKey(x => x.ServiceId);
        });

        b.Entity<WorkingHours>(e => e.HasIndex(x => new { x.StaffMemberId, x.DayOfWeek }));

        b.Entity<TimeOff>(e =>
        {
            e.Property(x => x.Reason).HasMaxLength(200);
            e.HasIndex(x => new { x.StaffMemberId, x.StartUtc });
        });

        b.Entity<Customer>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(120);
            e.Property(x => x.Email).HasMaxLength(254);
            e.Property(x => x.Phone).HasMaxLength(32);
            // The same person can be a customer of two businesses; each business has its own record.
            e.HasIndex(x => new { x.TenantId, x.Email }).IsUnique();
        });

        b.Entity<Booking>(e =>
        {
            e.Property(x => x.Price).HasPrecision(10, 2);
            e.Property(x => x.Notes).HasMaxLength(500);
            e.Property(x => x.ManageToken).HasMaxLength(64);
            e.Property(x => x.ReminderJobId).HasMaxLength(64);
            e.HasIndex(x => x.ManageToken).IsUnique();
            e.HasIndex(x => new { x.StaffMemberId, x.StartUtc });
            e.HasIndex(x => new { x.TenantId, x.StartUtc });
            e.HasOne(x => x.Service).WithMany().HasForeignKey(x => x.ServiceId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.StaffMember).WithMany().HasForeignKey(x => x.StaffMemberId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Customer).WithMany(c => c.Bookings).HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
            e.Ignore(x => x.OccupiesChair);
        });

        b.Entity<AppUser>(e =>
        {
            e.Property(x => x.Email).HasMaxLength(254);
            e.Property(x => x.DisplayName).HasMaxLength(120);
            // One login belongs to one business, so sign-in needs only an email.
            e.HasIndex(x => x.Email).IsUnique();
        });

        b.Entity<NotificationLog>(e =>
        {
            e.Property(x => x.Channel).HasMaxLength(16);
            e.Property(x => x.Recipient).HasMaxLength(254);
            e.Property(x => x.Subject).HasMaxLength(200);
            e.Property(x => x.Body).HasMaxLength(4000);
            e.Property(x => x.Error).HasMaxLength(500);
            e.HasIndex(x => new { x.TenantId, x.CreatedAtUtc });
        });

        // Rule 1: the filter on every tenant-owned table, plus a foreign key to Tenants so orphan rows can't exist.
        foreach (var type in b.Model.GetEntityTypes().Where(t => typeof(ITenantOwned).IsAssignableFrom(t.ClrType)).ToList())
        {
            b.Entity(type.ClrType).HasOne(typeof(Tenant)).WithMany().HasForeignKey(nameof(ITenantOwned.TenantId)).OnDelete(DeleteBehavior.Cascade);
        }

        b.Entity<Service>().HasQueryFilter(x => x.TenantId == CurrentTenantId);
        b.Entity<StaffMember>().HasQueryFilter(x => x.TenantId == CurrentTenantId);
        b.Entity<StaffService>().HasQueryFilter(x => x.TenantId == CurrentTenantId);
        b.Entity<WorkingHours>().HasQueryFilter(x => x.TenantId == CurrentTenantId);
        b.Entity<TimeOff>().HasQueryFilter(x => x.TenantId == CurrentTenantId);
        b.Entity<Customer>().HasQueryFilter(x => x.TenantId == CurrentTenantId);
        b.Entity<Booking>().HasQueryFilter(x => x.TenantId == CurrentTenantId);
        b.Entity<AppUser>().HasQueryFilter(x => x.TenantId == CurrentTenantId);
        b.Entity<NotificationLog>().HasQueryFilter(x => x.TenantId == CurrentTenantId);
    }
}
