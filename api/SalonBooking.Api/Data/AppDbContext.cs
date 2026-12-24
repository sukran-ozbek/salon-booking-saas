using Microsoft.EntityFrameworkCore;
using SalonBooking.Api.Domain;

namespace SalonBooking.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Service> Services => Set<Service>();
    public DbSet<StaffMember> Staff => Set<StaffMember>();
    public DbSet<StaffService> StaffServices => Set<StaffService>();
    public DbSet<WorkingHours> WorkingHours => Set<WorkingHours>();
    public DbSet<TimeOff> TimeOff => Set<TimeOff>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Booking> Bookings => Set<Booking>();
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<NotificationLog> Notifications => Set<NotificationLog>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        // Needed for the exclusion constraint that stops double bookings (see the InitialCreate migration).
        b.HasPostgresExtension("btree_gist");

        b.Entity<Service>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(120);
            e.Property(x => x.Category).HasMaxLength(60);
            e.Property(x => x.Description).HasMaxLength(500);
            e.Property(x => x.Price).HasPrecision(10, 2);
        });

        b.Entity<StaffMember>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(120);
            e.Property(x => x.Title).HasMaxLength(120);
            e.Property(x => x.Color).HasMaxLength(9);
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
            e.HasIndex(x => x.Email).IsUnique();
        });

        b.Entity<Booking>(e =>
        {
            e.Property(x => x.Price).HasPrecision(10, 2);
            e.Property(x => x.Notes).HasMaxLength(500);
            e.Property(x => x.ManageToken).HasMaxLength(64);
            e.Property(x => x.ReminderJobId).HasMaxLength(64);
            e.HasIndex(x => x.ManageToken).IsUnique();
            e.HasIndex(x => new { x.StaffMemberId, x.StartUtc });
            e.HasIndex(x => x.StartUtc);
            e.HasOne(x => x.Service).WithMany().HasForeignKey(x => x.ServiceId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.StaffMember).WithMany().HasForeignKey(x => x.StaffMemberId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Customer).WithMany(c => c.Bookings).HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
            e.Ignore(x => x.OccupiesChair);
        });

        b.Entity<AppUser>(e =>
        {
            e.Property(x => x.Email).HasMaxLength(254);
            e.Property(x => x.DisplayName).HasMaxLength(120);
            e.HasIndex(x => x.Email).IsUnique();
        });

        b.Entity<NotificationLog>(e =>
        {
            e.Property(x => x.Channel).HasMaxLength(16);
            e.Property(x => x.Recipient).HasMaxLength(254);
            e.Property(x => x.Subject).HasMaxLength(200);
            e.Property(x => x.Body).HasMaxLength(4000);
            e.Property(x => x.Error).HasMaxLength(500);
            e.HasIndex(x => x.CreatedAtUtc);
        });
    }
}
