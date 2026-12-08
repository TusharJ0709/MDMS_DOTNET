using MDMS.Domain.Entities;
using MDMS.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Persistence;

public sealed class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
    : IdentityDbContext<ApplicationUser>(options)
{
    public DbSet<Zone> Zones => Set<Zone>();
    public DbSet<AppUser> AppUsers => Set<AppUser>();
    public DbSet<Meter> Meters => Set<Meter>();
    public DbSet<Bill> Bills => Set<Bill>();
    public DbSet<BillDay> BillDays => Set<BillDay>();
    public DbSet<PaymentTransaction> PaymentTransactions => Set<PaymentTransaction>();
    public DbSet<BulkCommandRequest> BulkCommandRequests => Set<BulkCommandRequest>();
    public DbSet<MeterCommand> MeterCommands => Set<MeterCommand>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<ChartSeries> ChartSeries => Set<ChartSeries>();
    public DbSet<MeterReading> Readings => Set<MeterReading>();
    public DbSet<HourlyReading> HourlyReadings => Set<HourlyReading>();
    public DbSet<Alert> Alerts => Set<Alert>();
    public DbSet<AppNotification> Notifications => Set<AppNotification>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<ZoneSettings> ZoneSettings => Set<ZoneSettings>();
    public DbSet<EnterpriseSettings> EnterpriseSettings => Set<EnterpriseSettings>();
    public DbSet<UserNotificationPreference> UserNotificationPreferences => Set<UserNotificationPreference>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        b.Entity<AppUser>().ToTable("Users");
        b.Entity<ApplicationUser>().ToTable("AspNetUsers");

        b.Entity<AppUser>().HasOne<Zone>().WithMany().HasForeignKey(u => u.ZoneId);

        b.Entity<Meter>().HasOne<AppUser>().WithMany().HasForeignKey(m => m.OwnerId);
        b.Entity<Meter>().HasOne<Zone>().WithMany().HasForeignKey(m => m.ZoneId);

        b.Entity<Bill>().HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId);
        b.Entity<Bill>().HasOne<Meter>().WithMany().HasForeignKey(x => x.MeterId);

        b.Entity<BillDay>().HasOne<Bill>().WithMany().HasForeignKey(x => x.BillId);
        b.Entity<MeterReading>().HasOne<Meter>().WithMany().HasForeignKey(x => x.MeterId);
        b.Entity<HourlyReading>().HasOne<Meter>().WithMany().HasForeignKey(x => x.MeterId);

        b.Entity<Alert>().HasOne<Zone>().WithMany().HasForeignKey(x => x.ZoneId);
        b.Entity<Alert>().HasOne<Meter>().WithMany().HasForeignKey(x => x.MeterId);

        b.Entity<Bill>().Property(x => x.Amount).HasPrecision(12, 2);
        b.Entity<Bill>().Property(x => x.TariffRate).HasPrecision(10, 2);
        b.Entity<BillDay>().Property(x => x.Cost).HasPrecision(12, 2);
        b.Entity<PaymentTransaction>().Property(x => x.Amount).HasPrecision(12, 2);
        b.Entity<PaymentTransaction>().HasOne<Bill>().WithMany().HasForeignKey(x => x.BillId);
        b.Entity<PaymentTransaction>().HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId);
        b.Entity<PaymentTransaction>().HasOne<Meter>().WithMany().HasForeignKey(x => x.MeterId);

        b.Entity<MeterCommand>()
            .HasOne<BulkCommandRequest>()
            .WithMany()
            .HasForeignKey(x => x.BulkCommandRequestId);
        b.Entity<MeterCommand>()
            .HasOne<Meter>()
            .WithMany()
            .HasForeignKey(x => x.MeterId);

        b.Entity<RefreshToken>().HasIndex(x => x.UserId);
        b.Entity<RefreshToken>().HasIndex(x => x.TokenHash);

        b.Entity<AppNotification>().HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId);
        b.Entity<ZoneSettings>().HasOne<Zone>().WithMany().HasForeignKey(x => x.ZoneId);
        b.Entity<UserNotificationPreference>().HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId);
    }
}