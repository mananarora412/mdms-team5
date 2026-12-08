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

    public virtual DbSet<BulkCommandRequest> BulkCommandRequests { get; set; }

    public virtual DbSet<BusinessEvent> BusinessEvents { get; set; }

    public virtual DbSet<EnterpriseSetting> EnterpriseSettings { get; set; }

    public virtual DbSet<Meter> Meters { get; set; }

    public virtual DbSet<MeterCommand> MeterCommands { get; set; }

    public virtual DbSet<MeterReading> MeterReadings { get; set; }

    public virtual DbSet<Notification> Notifications { get; set; }

    public virtual DbSet<NotificationDelivery> NotificationDeliveries { get; set; }

    public virtual DbSet<PaymentTransaction> PaymentTransactions { get; set; }

    public virtual DbSet<RolePermission> RolePermissions { get; set; }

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
                t.HasCheckConstraint("CK_Alerts_RuleType", "\"RuleType\" IN ('HighConsumption', 'LowConsumption', 'AbnormalFrequency', 'InactiveMeter', 'Manual')");
            });

            entity.HasKey(e => e.AlertId).HasName("PK__Alerts__EBB16A8DDE7441B7");

            entity.HasIndex(e => new { e.MeterId, e.RuleType }, "UQ_Alerts_Unresolved_Meter_Rule")
                .IsUnique()
                .HasFilter("\"MeterId\" IS NOT NULL AND \"Status\" IN ('Open', 'Acknowledged')");

            entity.HasIndex(e => new { e.ZoneId, e.Status, e.Severity }, "IX_Alerts_ZoneId_Status_Severity");

            entity.Property(e => e.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP");
            entity.Property(e => e.Description).HasMaxLength(500);
            entity.Property(e => e.ObservedValue).HasColumnType("decimal(16, 6)");
            entity.Property(e => e.ThresholdValue).HasColumnType("decimal(16, 6)");
            entity.Property(e => e.ResolutionNote).HasMaxLength(500);
            entity.Property(e => e.RuleType)
                .HasMaxLength(50)
                .IsUnicode(false)
                .HasDefaultValue("Manual");
            entity.Property(e => e.Severity)
                .HasMaxLength(20)
                .IsUnicode(false);
            entity.Property(e => e.Status)
                .HasMaxLength(20)
                .IsUnicode(false)
                .HasDefaultValue("Open");
            entity.Property(e => e.Title).HasMaxLength(200);

            entity.HasOne(d => d.AcknowledgedByUser).WithMany()
                .HasForeignKey(d => d.AcknowledgedByUserId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Alerts_AcknowledgedByUser");

            entity.HasOne(d => d.Meter).WithMany(p => p.Alerts)
                .HasForeignKey(d => d.MeterId)
                .HasConstraintName("FK__Alerts__MeterId__5FB337D6");

            entity.HasOne(d => d.ResolvedByUser).WithMany()
                .HasForeignKey(d => d.ResolvedByUserId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Alerts_ResolvedByUser");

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
                t.HasCheckConstraint("CK_Bills_TariffMode", "\"TariffMode\" IN ('Slab', 'Fixed')");
                t.HasCheckConstraint("CK_Bills_PeriodOrder", "\"BillingPeriodEnd\" >= \"BillingPeriodStart\"");
                t.HasCheckConstraint("CK_Bills_NonNegativeAmounts",
                    "\"TotalConsumption\" >= 0 AND \"EnergyCharge\" >= 0 AND \"FixedCharge\" >= 0 AND \"TaxAmount\" >= 0 AND \"LateFee\" >= 0 AND \"TotalAmount\" >= 0");
            });

            entity.HasKey(e => e.BillId).HasName("PK__Bills__11F2FC6A824E4F36");

            entity.HasIndex(e => new { e.MeterId, e.BillingMonth }, "UQ_Bills_Meter_Month").IsUnique();
            entity.HasIndex(e => new { e.Status, e.DueDate }, "IX_Bills_Status_DueDate");
            entity.HasIndex(e => new { e.UserId, e.BillingMonth }, "IX_Bills_UserId_BillingMonth");

            entity.Property(e => e.ConcurrencyStamp).IsConcurrencyToken();

            entity.Property(e => e.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP");
            entity.Property(e => e.Currency)
                .HasMaxLength(10)
                .IsUnicode(false)
                .HasDefaultValue("INR");
            entity.Property(e => e.EnergyCharge).HasColumnType("decimal(12, 2)");
            entity.Property(e => e.FixedCharge).HasColumnType("decimal(12, 2)");
            entity.Property(e => e.GeneratedAtUtc).HasDefaultValueSql("CURRENT_TIMESTAMP");
            entity.Property(e => e.LateFee).HasColumnType("decimal(12, 2)");
            entity.Property(e => e.Status)
                .HasMaxLength(20)
                .IsUnicode(false);
            entity.Property(e => e.TariffMode)
                .HasMaxLength(20)
                .IsUnicode(false)
                .HasDefaultValue("Slab");
            entity.Property(e => e.TariffSnapshotJson)
                .HasColumnType("jsonb")
                .HasDefaultValue("{}");
            entity.Property(e => e.TaxAmount).HasColumnType("decimal(12, 2)");
            entity.Property(e => e.TotalAmount).HasColumnType("decimal(12, 2)");
            entity.Property(e => e.TotalConsumption).HasColumnType("decimal(16, 6)");

            entity.HasOne(d => d.Meter).WithMany(p => p.Bills)
                .HasForeignKey(d => d.MeterId)
                .OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_Bills_Meters");

            entity.HasOne(d => d.User).WithMany(p => p.Bills)
                .HasForeignKey(d => d.UserId)
                .OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_Bills_Users");
        });

        modelBuilder.Entity<BillDay>(entity =>
        {
            entity.HasKey(e => e.BillDayId).HasName("PK__BillDays__DD6F4916C333C557");

            entity.HasIndex(e => new { e.BillId, e.ReadingDate }, "UQ_BillDays_Date").IsUnique();

            entity.Property(e => e.Consumption).HasColumnType("decimal(16, 6)");
            entity.Property(e => e.Cost).HasColumnType("decimal(12, 2)");
            entity.Property(e => e.MeterReading).HasColumnType("decimal(16, 6)");

            entity.HasOne(d => d.Bill).WithMany(p => p.BillDays)
                .HasForeignKey(d => d.BillId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_BillDays_Bills");
        });

        modelBuilder.Entity<BulkCommandRequest>(entity =>
        {
            entity.ToTable("BulkCommandRequests", t =>
            {
                t.HasCheckConstraint("CK_BulkCommandRequests_CommandType", "\"CommandType\" IN ('PingMeter', 'RequestLatestReading')");
                t.HasCheckConstraint("CK_BulkCommandRequests_Status", "\"Status\" IN ('Pending', 'InProgress', 'Completed', 'CompletedWithErrors', 'Failed')");
                t.HasCheckConstraint("CK_BulkCommandRequests_TotalCount", "\"TotalCount\" > 0");
            });

            entity.HasKey(e => e.RequestId).HasName("PK_BulkCommandRequests");

            entity.HasIndex(e => e.CorrelationId, "UQ_BulkCommandRequests_CorrelationId").IsUnique();
            entity.HasIndex(e => new { e.RequestedByUserId, e.IdempotencyKey }, "UQ_BulkCommandRequests_User_IdempotencyKey")
                .IsUnique()
                .HasFilter("\"IdempotencyKey\" IS NOT NULL");
            entity.HasIndex(e => new { e.RequestedByUserId, e.CreatedAtUtc }, "IX_BulkCommandRequests_RequestedBy_CreatedAt");

            entity.Property(e => e.CommandType).HasMaxLength(40).IsUnicode(false);
            entity.Property(e => e.CreatedAtUtc).HasDefaultValueSql("CURRENT_TIMESTAMP");
            entity.Property(e => e.IdempotencyKey).HasMaxLength(100).IsUnicode(false);
            entity.Property(e => e.RequestedByRole).HasMaxLength(30).IsUnicode(false);
            entity.Property(e => e.Status).HasMaxLength(30).IsUnicode(false).HasDefaultValue("Pending");

            entity.HasOne(d => d.RequestedByUser).WithMany()
                .HasForeignKey(d => d.RequestedByUserId)
                .OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_BulkCommandRequests_Users");
        });

        modelBuilder.Entity<BusinessEvent>(entity =>
        {
            entity.ToTable("BusinessEvents", t =>
            {
                t.HasCheckConstraint("CK_BusinessEvents_Status", "\"Status\" IN ('Pending', 'Processing', 'Completed', 'Failed')");
            });

            entity.HasKey(e => e.EventId).HasName("PK_BusinessEvents");

            entity.HasIndex(e => new { e.Status, e.NextAttemptAtUtc }, "IX_BusinessEvents_Status_NextAttemptAtUtc");

            entity.Property(e => e.EventId).HasMaxLength(100).IsUnicode(false);
            entity.Property(e => e.EventType).HasMaxLength(80).IsUnicode(false);
            entity.Property(e => e.LastError).HasMaxLength(500);
            entity.Property(e => e.PayloadJson).HasColumnType("jsonb");
            entity.Property(e => e.SchemaVersion).HasDefaultValue(1);
            entity.Property(e => e.Status).HasMaxLength(30).IsUnicode(false).HasDefaultValue("Pending");
        });

        modelBuilder.Entity<EnterpriseSetting>(entity =>
        {
            entity.ToTable("EnterpriseSettings", t =>
            {
                t.HasCheckConstraint("CK_EnterpriseSettings_TariffMode", "\"TariffMode\" IN ('Slab', 'Fixed')");
                t.HasCheckConstraint("CK_EnterpriseSettings_FixedTariffRate", "\"FixedTariffRate\" > 0");
            });

            entity.HasKey(e => e.SettingId).HasName("PK__Enterpri__54372B1DA79F2616");

            entity.Property(e => e.Currency)
                .HasMaxLength(10)
                .IsUnicode(false)
                .HasDefaultValue("INR");
            entity.Property(e => e.DateFormat)
                .HasMaxLength(30)
                .IsUnicode(false)
                .HasDefaultValue("dd/MM/yyyy");
            entity.Property(e => e.DefaultLanguage).HasMaxLength(50);
            entity.Property(e => e.EmailNotifications).HasDefaultValue(true);
            entity.Property(e => e.FixedTariffRate)
                .HasColumnType("decimal(10, 2)")
                .HasDefaultValue(5.00m);
            entity.Property(e => e.LastRetentionSummary).HasMaxLength(500);
            entity.Property(e => e.Smsnotifications)
                .HasDefaultValue(false)
                .HasColumnName("SMSNotifications");
            entity.Property(e => e.TariffMode)
                .HasMaxLength(20)
                .IsUnicode(false)
                .HasDefaultValue("Slab");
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
            entity.HasIndex(e => new { e.ZoneId, e.Status }, "IX_Meters_ZoneId_Status");

            entity.Property(e => e.Address).HasMaxLength(300);
            entity.Property(e => e.Latitude).HasColumnType("decimal(9, 6)");
            entity.Property(e => e.Longitude).HasColumnType("decimal(9, 6)");
            entity.Property(e => e.LastReading)
                .HasDefaultValue(0m)
                .HasColumnType("decimal(16, 6)");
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

        modelBuilder.Entity<MeterCommand>(entity =>
        {
            entity.ToTable("MeterCommands", t =>
            {
                t.HasCheckConstraint("CK_MeterCommands_CommandType", "\"CommandType\" IN ('PingMeter', 'RequestLatestReading')");
                t.HasCheckConstraint("CK_MeterCommands_Status", "\"Status\" IN ('Pending', 'Queued', 'Processing', 'Succeeded', 'Failed')");
            });

            entity.HasKey(e => e.CommandId).HasName("PK_MeterCommands");

            entity.HasIndex(e => new { e.RequestId, e.MeterId }, "UQ_MeterCommands_Request_Meter").IsUnique();
            entity.HasIndex(e => new { e.Status, e.ClaimedAtUtc }, "IX_MeterCommands_Status_ClaimedAtUtc");

            entity.Property(e => e.CommandType).HasMaxLength(40).IsUnicode(false);
            entity.Property(e => e.ErrorMessage).HasMaxLength(500);
            entity.Property(e => e.MessageId).HasMaxLength(100).IsUnicode(false);
            entity.Property(e => e.ResultPayloadJson).HasColumnType("jsonb");
            entity.Property(e => e.ResultSummary).HasMaxLength(500);
            entity.Property(e => e.Status).HasMaxLength(30).IsUnicode(false).HasDefaultValue("Pending");

            entity.HasOne(d => d.Meter).WithMany(p => p.MeterCommands)
                .HasForeignKey(d => d.MeterId)
                .OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_MeterCommands_Meters");

            entity.HasOne(d => d.Request).WithMany(p => p.MeterCommands)
                .HasForeignKey(d => d.RequestId)
                .OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_MeterCommands_BulkCommandRequests");
        });

        modelBuilder.Entity<MeterReading>(entity =>
        {
            entity.HasKey(e => e.ReadingId).HasName("PK__MeterRea__C80F9C4EB66739D7");

            entity.HasIndex(e => new { e.MeterId, e.ReadingTime }, "UQ_MeterReadings_Time").IsUnique();

            entity.Property(e => e.Consumption).HasColumnType("decimal(16, 6)");
            entity.Property(e => e.Notes).HasMaxLength(300);
            entity.Property(e => e.ReadingValue).HasColumnType("decimal(16, 6)");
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

            entity.HasIndex(e => new { e.EventId, e.UserId }, "UQ_Notifications_Event_User")
                .IsUnique()
                .HasFilter("\"EventId\" IS NOT NULL");

            entity.Property(e => e.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP");
            entity.Property(e => e.EventId).HasMaxLength(100).IsUnicode(false);
            entity.Property(e => e.Message).HasMaxLength(500);
            entity.Property(e => e.RelatedEntityType).HasMaxLength(50).IsUnicode(false);
            entity.Property(e => e.Title).HasMaxLength(200);
            entity.Property(e => e.Type)
                .HasMaxLength(50)
                .IsUnicode(false);

            entity.HasOne(d => d.User).WithMany(p => p.Notifications)
                .HasForeignKey(d => d.UserId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK__Notificat__UserI__6477ECF3");
        });

        modelBuilder.Entity<NotificationDelivery>(entity =>
        {
            entity.ToTable("NotificationDeliveries", t =>
            {
                t.HasCheckConstraint("CK_NotificationDeliveries_Channel", "\"Channel\" IN ('InApp', 'Email', 'Sms')");
                t.HasCheckConstraint("CK_NotificationDeliveries_Status",
                    "\"Status\" IN ('Pending', 'Processing', 'ProviderAccepted', 'ConfirmedDelivered', 'RetryableFailed', 'TerminalFailed', 'Simulated', 'SuppressedByPreference')");
            });

            entity.HasKey(e => e.DeliveryId).HasName("PK_NotificationDeliveries");

            entity.HasIndex(e => new { e.EventId, e.RecipientUserId, e.Channel }, "UQ_NotificationDeliveries_Event_User_Channel").IsUnique();
            entity.HasIndex(e => new { e.Status, e.NextAttemptAtUtc }, "IX_NotificationDeliveries_Status_NextAttemptAtUtc");

            entity.Property(e => e.Channel).HasMaxLength(20).IsUnicode(false);
            entity.Property(e => e.CreatedAtUtc).HasDefaultValueSql("CURRENT_TIMESTAMP");
            entity.Property(e => e.ErrorMessage).HasMaxLength(500);
            entity.Property(e => e.EventId).HasMaxLength(100).IsUnicode(false);
            entity.Property(e => e.NotificationType).HasMaxLength(50).IsUnicode(false);
            entity.Property(e => e.ProviderMessageId).HasMaxLength(150).IsUnicode(false);
            entity.Property(e => e.Status).HasMaxLength(30).IsUnicode(false).HasDefaultValue("Pending");

            entity.HasOne(d => d.Notification).WithMany(p => p.NotificationDeliveries)
                .HasForeignKey(d => d.NotificationId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_NotificationDeliveries_Notifications");

            entity.HasOne(d => d.RecipientUser).WithMany()
                .HasForeignKey(d => d.RecipientUserId)
                .OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_NotificationDeliveries_Users");
        });

        modelBuilder.Entity<PaymentTransaction>(entity =>
        {
            entity.ToTable("PaymentTransactions", t =>
            {
                t.HasCheckConstraint("CK_PaymentTransactions_Provider", "\"Provider\" IN ('Mock', 'Razorpay')");
                t.HasCheckConstraint("CK_PaymentTransactions_Status",
                    "\"Status\" IN ('Created', 'PendingVerification', 'CapturedUnapplied', 'Succeeded', 'Failed', 'Cancelled', 'Expired')");
                t.HasCheckConstraint("CK_PaymentTransactions_Amounts", "\"Amount\" >= 0 AND \"AmountMinorUnits\" >= 0 AND \"ReservedAmount\" >= 0");
            });

            entity.HasKey(e => e.PaymentTransactionId).HasName("PK_PaymentTransactions");

            entity.HasIndex(e => new { e.BillId, e.IdempotencyKey }, "UQ_PaymentTransactions_IdempotencyKey").IsUnique();
            entity.HasIndex(e => e.BillId, "UQ_PaymentTransactions_SucceededBill")
                .IsUnique()
                .HasFilter("\"Status\" = 'Succeeded'");
            entity.HasIndex(e => e.BillId, "UQ_PaymentTransactions_ActiveOrder")
                .IsUnique()
                .HasFilter("\"Status\" IN ('Created', 'PendingVerification')");
            entity.HasIndex(e => new { e.Provider, e.GatewayPaymentId }, "UQ_PaymentTransactions_GatewayPaymentId")
                .IsUnique()
                .HasFilter("\"GatewayPaymentId\" IS NOT NULL");
            entity.HasIndex(e => new { e.Provider, e.GatewayOrderId }, "UQ_PaymentTransactions_GatewayOrderId")
                .IsUnique()
                .HasFilter("\"GatewayOrderId\" IS NOT NULL");
            entity.HasIndex(e => new { e.UserId, e.CreatedAtUtc }, "IX_PaymentTransactions_UserId_CreatedAtUtc");

            entity.Property(e => e.ConcurrencyStamp).IsConcurrencyToken();

            entity.Property(e => e.Amount).HasColumnType("decimal(12, 2)");
            entity.Property(e => e.CreatedAtUtc).HasDefaultValueSql("CURRENT_TIMESTAMP");
            entity.Property(e => e.Currency).HasMaxLength(10).IsUnicode(false).HasDefaultValue("INR");
            entity.Property(e => e.FailureCode).HasMaxLength(100).IsUnicode(false);
            entity.Property(e => e.FailureReason).HasMaxLength(500);
            entity.Property(e => e.GatewayOrderId).HasMaxLength(100).IsUnicode(false);
            entity.Property(e => e.GatewayPaymentId).HasMaxLength(100).IsUnicode(false);
            entity.Property(e => e.GatewaySignature).HasMaxLength(256).IsUnicode(false);
            entity.Property(e => e.IdempotencyKey).HasMaxLength(100).IsUnicode(false);
            entity.Property(e => e.PaymentMethod).HasMaxLength(30).IsUnicode(false);
            entity.Property(e => e.Provider).HasMaxLength(20).IsUnicode(false);
            entity.Property(e => e.ReceiptNumber).HasMaxLength(50).IsUnicode(false);
            entity.Property(e => e.ReconciliationNote).HasMaxLength(500);
            entity.Property(e => e.ReservedAmount).HasColumnType("decimal(12, 2)");
            entity.Property(e => e.Status).HasMaxLength(30).IsUnicode(false).HasDefaultValue("Created");

            entity.HasOne(d => d.Bill).WithMany(p => p.PaymentTransactions)
                .HasForeignKey(d => d.BillId)
                .OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_PaymentTransactions_Bills");

            entity.HasOne(d => d.User).WithMany()
                .HasForeignKey(d => d.UserId)
                .OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_PaymentTransactions_Users");
        });

        modelBuilder.Entity<RolePermission>(entity =>
        {
            entity.ToTable("RolePermissions", t =>
            {
                t.HasCheckConstraint("CK_RolePermissions_RoleName", "\"RoleName\" IN ('EnterpriseAdmin', 'ZoneAdmin', 'Consumer')");
            });

            entity.HasKey(e => e.PermissionId).HasName("PK_RolePermissions");

            entity.HasIndex(e => new { e.RoleName, e.PermissionKey }, "UQ_RolePermissions_Role_Key").IsUnique();

            entity.Property(e => e.PermissionKey).HasMaxLength(100).IsUnicode(false);
            entity.Property(e => e.RoleName).HasMaxLength(30).IsUnicode(false);
            entity.Property(e => e.UpdatedAtUtc).HasDefaultValueSql("CURRENT_TIMESTAMP");

            entity.HasOne(d => d.UpdatedByUser).WithMany()
                .HasForeignKey(d => d.UpdatedByUserId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_RolePermissions_Users");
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

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        RotateConcurrencyStamps();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        RotateConcurrencyStamps();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void RotateConcurrencyStamps()
    {
        foreach (var entry in ChangeTracker.Entries<Bill>())
        {
            if (entry.State == EntityState.Modified)
            {
                entry.Entity.ConcurrencyStamp = Guid.NewGuid();
            }
        }

        foreach (var entry in ChangeTracker.Entries<PaymentTransaction>())
        {
            if (entry.State == EntityState.Modified)
            {
                entry.Entity.ConcurrencyStamp = Guid.NewGuid();
            }
        }
    }
}
