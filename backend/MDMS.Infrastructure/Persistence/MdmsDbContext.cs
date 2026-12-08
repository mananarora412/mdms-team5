using MDMS.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Persistence;

public partial class MdmsDbContext : IdentityDbContext<User, IdentityRole<int>, int>
{
    public MdmsDbContext(DbContextOptions<MdmsDbContext> options)
        : base(options)
    {
    }

    public virtual DbSet<Alert> Alerts { get; set; }

    public virtual DbSet<AuditLog> AuditLogs { get; set; }

    public virtual DbSet<Bill> Bills { get; set; }

    public virtual DbSet<BillDay> BillDays { get; set; }

    public virtual DbSet<EnterpriseSetting> EnterpriseSettings { get; set; }

    public virtual DbSet<Meter> Meters { get; set; }

    public virtual DbSet<MeterReading> MeterReadings { get; set; }

    public virtual DbSet<Notification> Notifications { get; set; }

    public virtual DbSet<UserNotificationPreference> UserNotificationPreferences { get; set; }

    public virtual DbSet<UserStatusHistory> UserStatusHistories { get; set; }

    public virtual DbSet<Zone> Zones { get; set; }

    public virtual DbSet<ZoneSetting> ZoneSettings { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<IdentityUserRole<int>>(entity =>
        {
            entity.HasIndex(ur => ur.UserId)
                .IsUnique()
                .HasDatabaseName("UQ_AspNetUserRoles_UserId");
        });

        modelBuilder.Entity<Alert>(entity =>
        {
            entity.ToTable("Alerts", t =>
            {
                t.HasCheckConstraint("CK_Alerts_Severity", "\"Severity\" IN ('Critical', 'Warning', 'Info')");
                t.HasCheckConstraint("CK_Alerts_Status", "\"Status\" IN ('Open', 'Acknowledged', 'Resolved')");
            });

            entity.HasKey(e => e.AlertId).HasName("PK__Alerts__EBB16A8DDE7441B7");

            entity.Property(e => e.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP");
            entity.Property(e => e.Description).HasMaxLength(500);
            entity.Property(e => e.Severity)
                .HasMaxLength(20)
                .IsUnicode(false);
            entity.Property(e => e.Status)
                .HasMaxLength(20)
                .IsUnicode(false)
                .HasDefaultValue("Open");
            entity.Property(e => e.Title).HasMaxLength(200);

            entity.HasOne(d => d.Meter).WithMany(p => p.Alerts)
                .HasForeignKey(d => d.MeterId)
                .HasConstraintName("FK__Alerts__MeterId__5FB337D6");

            entity.HasOne(d => d.Zone).WithMany(p => p.Alerts)
                .HasForeignKey(d => d.ZoneId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK__Alerts__ZoneId__5EBF139D");
        });

        modelBuilder.Entity<AuditLog>(entity =>
        {
            entity.HasKey(e => e.LogId).HasName("PK__AuditLog__5E54864883500933");

            entity.Property(e => e.Action).HasMaxLength(150);
            entity.Property(e => e.Details).HasMaxLength(500);
            entity.Property(e => e.Resource).HasMaxLength(150);
            entity.Property(e => e.Status)
                .HasMaxLength(30)
                .IsUnicode(false);
            entity.Property(e => e.Timestamp).HasDefaultValueSql("CURRENT_TIMESTAMP");

            entity.HasOne(d => d.User).WithMany(p => p.AuditLogs)
                .HasForeignKey(d => d.UserId)
                .HasConstraintName("FK__AuditLogs__UserI__68487DD7");
        });

        modelBuilder.Entity<Bill>(entity =>
        {
            entity.ToTable("Bills", t =>
            {
                t.HasCheckConstraint("CK_Bills_Status", "\"Status\" IN ('Paid', 'Pending', 'Overdue')");
            });

            entity.HasKey(e => e.BillId).HasName("PK__Bills__11F2FC6A824E4F36");

            entity.HasIndex(e => new { e.UserId, e.BillingMonth }, "UQ_Bills_User_Month").IsUnique();

            entity.Property(e => e.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP");
            entity.Property(e => e.Status)
                .HasMaxLength(20)
                .IsUnicode(false);
            entity.Property(e => e.TotalAmount).HasColumnType("decimal(12, 2)");

            entity.HasOne(d => d.User).WithMany(p => p.Bills)
                .HasForeignKey(d => d.UserId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Bills_Users");
        });

        modelBuilder.Entity<BillDay>(entity =>
        {
            entity.HasKey(e => e.BillDayId).HasName("PK__BillDays__DD6F4916C333C557");

            entity.HasIndex(e => new { e.BillId, e.ReadingDate }, "UQ_BillDays_Date").IsUnique();

            entity.Property(e => e.Consumption).HasColumnType("decimal(12, 2)");
            entity.Property(e => e.Cost).HasColumnType("decimal(12, 2)");
            entity.Property(e => e.MeterReading).HasColumnType("decimal(12, 2)");

            entity.HasOne(d => d.Bill).WithMany(p => p.BillDays)
                .HasForeignKey(d => d.BillId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_BillDays_Bills");
        });

        modelBuilder.Entity<EnterpriseSetting>(entity =>
        {
            entity.HasKey(e => e.SettingId).HasName("PK__Enterpri__54372B1DA79F2616");

            entity.Property(e => e.Currency)
                .HasMaxLength(10)
                .IsUnicode(false)
                .HasDefaultValue("INR");
            entity.Property(e => e.DefaultLanguage).HasMaxLength(50);
            entity.Property(e => e.EmailNotifications).HasDefaultValue(true);
            entity.Property(e => e.Smsnotifications)
                .HasDefaultValue(false)
                .HasColumnName("SMSNotifications");
            entity.Property(e => e.TimeZone).HasMaxLength(100);
        });

        modelBuilder.Entity<Meter>(entity =>
        {
            entity.ToTable("Meters", t =>
            {
                t.HasCheckConstraint("CK_Meters_Status", "\"Status\" IN ('Active', 'Deactivated', 'Pending')");
                t.HasCheckConstraint("CK_Meters_Latitude", "\"Latitude\" IS NULL OR (\"Latitude\" >= -90 AND \"Latitude\" <= 90)");
                t.HasCheckConstraint("CK_Meters_Longitude", "\"Longitude\" IS NULL OR (\"Longitude\" >= -180 AND \"Longitude\" <= 180)");
            });

            entity.HasKey(e => e.MeterId).HasName("PK__Meters__59223BAC9DDB08D1");

            entity.HasIndex(e => e.MeterNumber, "UQ__Meters__999CDEB35953FCA8").IsUnique();

            entity.Property(e => e.Address).HasMaxLength(300);
            entity.Property(e => e.Latitude).HasColumnType("decimal(9, 6)");
            entity.Property(e => e.Longitude).HasColumnType("decimal(9, 6)");
            entity.Property(e => e.LastReading)
                .HasDefaultValue(0m)
                .HasColumnType("decimal(12, 2)");
            entity.Property(e => e.MeterNumber)
                .HasMaxLength(50)
                .IsUnicode(false);
            entity.Property(e => e.Status)
                .HasMaxLength(20)
                .IsUnicode(false)
                .HasDefaultValue("Active");
            entity.Property(e => e.TariffCategory)
                .HasMaxLength(50)
                .IsUnicode(false);

            entity.HasOne(d => d.User).WithMany(p => p.Meters)
                .HasForeignKey(d => d.OwnerUserId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Meters_Users");
        });

        modelBuilder.Entity<MeterReading>(entity =>
        {
            entity.HasKey(e => e.ReadingId).HasName("PK__MeterRea__C80F9C4EB66739D7");

            entity.HasIndex(e => new { e.MeterId, e.ReadingTime }, "UQ_MeterReadings_Time").IsUnique();

            entity.Property(e => e.Consumption).HasColumnType("decimal(12, 2)");
            entity.Property(e => e.Notes).HasMaxLength(300);
            entity.Property(e => e.ReadingValue).HasColumnType("decimal(12, 2)");
            entity.Property(e => e.Source)
                .HasMaxLength(50)
                .IsUnicode(false)
                .HasDefaultValue("SmartMeter");

            entity.HasOne(d => d.Meter).WithMany(p => p.MeterReadings)
                .HasForeignKey(d => d.MeterId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_MeterReadings_Meters");
        });

        modelBuilder.Entity<Notification>(entity =>
        {
            entity.HasKey(e => e.NotificationId).HasName("PK__Notifica__20CF2E12BDD24C8D");

            entity.Property(e => e.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP");
            entity.Property(e => e.Message).HasMaxLength(500);
            entity.Property(e => e.Title).HasMaxLength(200);
            entity.Property(e => e.Type)
                .HasMaxLength(50)
                .IsUnicode(false);

            entity.HasOne(d => d.User).WithMany(p => p.Notifications)
                .HasForeignKey(d => d.UserId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK__Notificat__UserI__6477ECF3");
        });

        modelBuilder.Entity<User>(entity =>
        {
            entity.ToTable("Users", t =>
            {
                t.HasCheckConstraint("CK_Users_Status", "\"Status\" IN ('Active', 'Deactivated', 'Pending')");
            });

            entity.HasKey(e => e.Id).HasName("PK__Users__1788CC4CE10D61B5");
            entity.Property(e => e.Id).HasColumnName("UserId");

            entity.HasIndex(e => new { e.Id, e.ZoneId }, "UQ_Users_UserId_ZoneId").IsUnique();

            entity.HasIndex(e => e.Email, "UQ__Users__A9D105342CEC4967").IsUnique();

            entity.HasIndex(e => e.NormalizedEmail, "UQ_Users_NormalizedEmail").IsUnique();

            entity.Property(e => e.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP");
            entity.Property(e => e.Email).HasMaxLength(150).IsRequired();
            entity.Property(e => e.NormalizedEmail).HasMaxLength(256);
            entity.Property(e => e.UserName).HasMaxLength(150);
            entity.Property(e => e.NormalizedUserName).HasMaxLength(256);
            entity.Property(e => e.FullName).HasMaxLength(150);
            entity.Property(e => e.PhoneNumber)
                .HasColumnName("Phone")
                .HasMaxLength(15)
                .IsUnicode(false);
            entity.Property(e => e.Status)
                .HasMaxLength(20)
                .IsUnicode(false)
                .HasDefaultValue("Active");
            entity.Property(e => e.DeactivationReason).HasMaxLength(300);

            entity.HasOne(d => d.Zone).WithMany(p => p.Users)
                .HasForeignKey(d => d.ZoneId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Users_Zones");

            entity.HasOne(d => d.DeactivatedByUser).WithMany()
                .HasForeignKey(d => d.DeactivatedByUserId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Users_DeactivatedByUser");
        });

        modelBuilder.Entity<UserNotificationPreference>(entity =>
        {
            entity.HasKey(e => e.PreferenceId).HasName("PK_UserNotificationPreferences");

            entity.HasIndex(e => e.UserId, "UQ_UserNotificationPreferences_UserId").IsUnique();

            entity.Property(e => e.EmailNotifications).HasDefaultValue(true);
            entity.Property(e => e.Smsnotifications)
                .HasDefaultValue(false)
                .HasColumnName("SMSNotifications");
            entity.Property(e => e.PreferredTheme).HasMaxLength(20);
            entity.Property(e => e.PreferredLanguage).HasMaxLength(10);
            entity.Property(e => e.UpdatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP");

            entity.HasOne(d => d.User).WithOne(p => p.NotificationPreference)
                .HasForeignKey<UserNotificationPreference>(d => d.UserId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_UserNotificationPreferences_Users");
        });

        modelBuilder.Entity<UserStatusHistory>(entity =>
        {
            entity.ToTable("UserStatusHistories", t =>
            {
                t.HasCheckConstraint("CK_UserStatusHistories_Status", "\"Status\" IN ('Active', 'Deactivated', 'Pending')");
                t.HasCheckConstraint("CK_UserStatusHistories_EffectiveRange", "\"EffectiveTo\" IS NULL OR \"EffectiveTo\" >= \"EffectiveFrom\"");
            });

            entity.HasKey(e => e.HistoryId).HasName("PK_UserStatusHistories");

            entity.HasIndex(e => new { e.UserId, e.EffectiveFrom }, "IX_UserStatusHistories_UserId_EffectiveFrom");
            entity.HasIndex(e => new { e.EffectiveFrom, e.EffectiveTo }, "IX_UserStatusHistories_EffectiveRange");

            entity.Property(e => e.Notes).HasMaxLength(300);
            entity.Property(e => e.Status)
                .HasMaxLength(20)
                .IsUnicode(false);

            entity.HasOne(d => d.User).WithMany(p => p.StatusHistories)
                .HasForeignKey(d => d.UserId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_UserStatusHistories_Users");

            entity.HasOne(d => d.ChangedByUser).WithMany()
                .HasForeignKey(d => d.ChangedByUserId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_UserStatusHistories_ChangedByUser");
        });

        modelBuilder.Entity<Zone>(entity =>
        {
            entity.ToTable("Zones", t =>
            {
                t.HasCheckConstraint("CK_Zones_Status", "\"Status\" IN ('Active', 'Deactivated')");
                t.HasCheckConstraint("CK_Zones_Latitude", "\"Latitude\" IS NULL OR (\"Latitude\" >= -90 AND \"Latitude\" <= 90)");
                t.HasCheckConstraint("CK_Zones_Longitude", "\"Longitude\" IS NULL OR (\"Longitude\" >= -180 AND \"Longitude\" <= 180)");
            });

            entity.HasKey(e => e.ZoneId).HasName("PK__Zones__601667B50E9B1EC4");

            entity.Property(e => e.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP");
            entity.Property(e => e.Description).HasMaxLength(500);
            entity.Property(e => e.Latitude).HasColumnType("decimal(9, 6)");
            entity.Property(e => e.Longitude).HasColumnType("decimal(9, 6)");
            entity.Property(e => e.Location).HasMaxLength(200);
            entity.Property(e => e.Pincode)
                .HasMaxLength(10)
                .IsUnicode(false);
            entity.Property(e => e.Status)
                .HasMaxLength(20)
                .IsUnicode(false)
                .HasDefaultValue("Active");
            entity.Property(e => e.ZoneName).HasMaxLength(100);

            entity.HasOne(d => d.AdminUser).WithMany(p => p.Zones)
                .HasForeignKey(d => d.AdminUserId)
                .HasConstraintName("FK_Zones_Admin");
        });

        modelBuilder.Entity<ZoneSetting>(entity =>
        {
            entity.HasKey(e => e.SettingId).HasName("PK__ZoneSett__54372B1DE6686400");

            entity.HasIndex(e => e.ZoneId, "UQ__ZoneSett__601667B4CF411816").IsUnique();

            entity.Property(e => e.EmailNotifications).HasDefaultValue(true);
            entity.Property(e => e.HighConsumptionThreshold).HasColumnType("decimal(12, 2)");
            entity.Property(e => e.LowConsumptionThreshold).HasColumnType("decimal(12, 2)");
            entity.Property(e => e.Smsnotifications)
                .HasDefaultValue(false)
                .HasColumnName("SMSNotifications");

            entity.HasOne(d => d.Zone).WithOne(p => p.ZoneSetting)
                .HasForeignKey<ZoneSetting>(d => d.ZoneId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK__ZoneSetti__ZoneI__6E01572D");
        });

        OnModelCreatingPartial(modelBuilder);
    }

    partial void OnModelCreatingPartial(ModelBuilder modelBuilder);
}
