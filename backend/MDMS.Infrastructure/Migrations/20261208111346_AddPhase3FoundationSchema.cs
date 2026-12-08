using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace MDMS.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPhase3FoundationSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Stage 1: Guard against non-synthetic Bills before clearing obsolete Phase 2 synthetic user-level bills/billdays,
            // and deduplicate any existing unresolved alerts per MeterId before creating UQ_Alerts_Unresolved_Meter_Rule.
            migrationBuilder.Sql("""
                DO $$
                DECLARE
                    bill_count integer;
                    non_synthetic_count integer;
                BEGIN
                    SELECT COUNT(*) INTO bill_count FROM "Bills";
                    IF bill_count > 0 THEN
                        SELECT COUNT(*) INTO non_synthetic_count
                        FROM "Bills" b
                        LEFT JOIN "Users" u ON u."UserId" = b."UserId"
                        WHERE u."Email" IS NULL OR u."Email" NOT LIKE '%@example.com';

                        IF non_synthetic_count > 0 OR bill_count > 576 THEN
                            RAISE EXCEPTION 'Refusing automatic deletion of non-synthetic Bills (% total, % non-synthetic).', bill_count, non_synthetic_count;
                        END IF;

                        DELETE FROM "BillDays"
                        WHERE "BillId" IN (SELECT "BillId" FROM "Bills");
                        DELETE FROM "Bills";
                    END IF;
                END $$;

                WITH ranked_alerts AS (
                    SELECT "AlertId",
                           ROW_NUMBER() OVER (PARTITION BY "MeterId" ORDER BY "CreatedAt" DESC NULLS LAST, "AlertId" DESC) AS rn
                    FROM "Alerts"
                    WHERE "MeterId" IS NOT NULL AND "Status" IN ('Open', 'Acknowledged')
                )
                UPDATE "Alerts"
                SET "Status" = 'Resolved'
                WHERE "AlertId" IN (SELECT "AlertId" FROM ranked_alerts WHERE rn > 1);
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_Bills_Users",
                table: "Bills");

            migrationBuilder.DropIndex(
                name: "UQ_Bills_User_Month",
                table: "Bills");

            migrationBuilder.DropIndex(
                name: "IX_Alerts_MeterId",
                table: "Alerts");

            migrationBuilder.DropIndex(
                name: "IX_Alerts_ZoneId",
                table: "Alerts");

            migrationBuilder.AddColumn<string>(
                name: "EventId",
                table: "Notifications",
                type: "character varying(100)",
                unicode: false,
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "RelatedEntityId",
                table: "Notifications",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RelatedEntityType",
                table: "Notifications",
                type: "character varying(50)",
                unicode: false,
                maxLength: 50,
                nullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "LastReading",
                table: "Meters",
                type: "numeric(16,6)",
                nullable: true,
                defaultValue: 0m,
                oldClrType: typeof(decimal),
                oldType: "numeric(12,2)",
                oldNullable: true,
                oldDefaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "ExpectedReportingIntervalSeconds",
                table: "Meters",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "LastAlertEvaluatedReadingId",
                table: "Meters",
                type: "bigint",
                nullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "ReadingValue",
                table: "MeterReadings",
                type: "numeric(16,6)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(12,2)");

            migrationBuilder.AlterColumn<decimal>(
                name: "Consumption",
                table: "MeterReadings",
                type: "numeric(16,6)",
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(12,2)",
                oldNullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DateFormat",
                table: "EnterpriseSettings",
                type: "character varying(30)",
                unicode: false,
                maxLength: 30,
                nullable: false,
                defaultValue: "dd/MM/yyyy");

            migrationBuilder.AddColumn<decimal>(
                name: "FixedTariffRate",
                table: "EnterpriseSettings",
                type: "numeric(10,2)",
                nullable: false,
                defaultValue: 5.00m);

            migrationBuilder.AddColumn<DateTime>(
                name: "LastRetentionRunAtUtc",
                table: "EnterpriseSettings",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LastRetentionSummary",
                table: "EnterpriseSettings",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TariffMode",
                table: "EnterpriseSettings",
                type: "character varying(20)",
                unicode: false,
                maxLength: 20,
                nullable: false,
                defaultValue: "Slab");

            migrationBuilder.AddColumn<DateOnly>(
                name: "BillingPeriodEnd",
                table: "Bills",
                type: "date",
                nullable: false,
                defaultValue: new DateOnly(1, 1, 1));

            migrationBuilder.AddColumn<DateOnly>(
                name: "BillingPeriodStart",
                table: "Bills",
                type: "date",
                nullable: false,
                defaultValue: new DateOnly(1, 1, 1));

            migrationBuilder.AddColumn<Guid>(
                name: "ConcurrencyStamp",
                table: "Bills",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<string>(
                name: "Currency",
                table: "Bills",
                type: "character varying(10)",
                unicode: false,
                maxLength: 10,
                nullable: false,
                defaultValue: "INR");

            migrationBuilder.AddColumn<decimal>(
                name: "EnergyCharge",
                table: "Bills",
                type: "numeric(12,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "FixedCharge",
                table: "Bills",
                type: "numeric(12,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<DateTime>(
                name: "GeneratedAtUtc",
                table: "Bills",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "CURRENT_TIMESTAMP");

            migrationBuilder.AddColumn<decimal>(
                name: "LateFee",
                table: "Bills",
                type: "numeric(12,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<DateTime>(
                name: "LateFeeAppliedAtUtc",
                table: "Bills",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MeterId",
                table: "Bills",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "TariffMode",
                table: "Bills",
                type: "character varying(20)",
                unicode: false,
                maxLength: 20,
                nullable: false,
                defaultValue: "Slab");

            migrationBuilder.AddColumn<string>(
                name: "TariffSnapshotJson",
                table: "Bills",
                type: "jsonb",
                nullable: false,
                defaultValue: "{}");

            migrationBuilder.AddColumn<decimal>(
                name: "TaxAmount",
                table: "Bills",
                type: "numeric(12,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "TotalConsumption",
                table: "Bills",
                type: "numeric(16,6)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AlterColumn<decimal>(
                name: "MeterReading",
                table: "BillDays",
                type: "numeric(16,6)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(12,2)");

            migrationBuilder.AlterColumn<decimal>(
                name: "Consumption",
                table: "BillDays",
                type: "numeric(16,6)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(12,2)");

            migrationBuilder.AddColumn<DateTime>(
                name: "AcknowledgedAtUtc",
                table: "Alerts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "AcknowledgedByUserId",
                table: "Alerts",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "EvaluationWindowEndUtc",
                table: "Alerts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "EvaluationWindowStartUtc",
                table: "Alerts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ObservedValue",
                table: "Alerts",
                type: "numeric(16,6)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ResolutionNote",
                table: "Alerts",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ResolvedAtUtc",
                table: "Alerts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ResolvedByUserId",
                table: "Alerts",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RuleType",
                table: "Alerts",
                type: "character varying(50)",
                unicode: false,
                maxLength: 50,
                nullable: false,
                defaultValue: "Manual");

            migrationBuilder.AddColumn<decimal>(
                name: "ThresholdValue",
                table: "Alerts",
                type: "numeric(16,6)",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "BulkCommandRequests",
                columns: table => new
                {
                    RequestId = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CorrelationId = table.Column<Guid>(type: "uuid", nullable: false),
                    IdempotencyKey = table.Column<string>(type: "character varying(100)", unicode: false, maxLength: 100, nullable: true),
                    RequestedByUserId = table.Column<int>(type: "integer", nullable: false),
                    RequestedByRole = table.Column<string>(type: "character varying(30)", unicode: false, maxLength: 30, nullable: false),
                    ScopeZoneId = table.Column<int>(type: "integer", nullable: true),
                    CommandType = table.Column<string>(type: "character varying(40)", unicode: false, maxLength: 40, nullable: false),
                    TotalCount = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<string>(type: "character varying(30)", unicode: false, maxLength: 30, nullable: false, defaultValue: "Pending"),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                    CompletedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BulkCommandRequests", x => x.RequestId);
                    table.CheckConstraint("CK_BulkCommandRequests_CommandType", "\"CommandType\" IN ('PingMeter', 'RequestLatestReading')");
                    table.CheckConstraint("CK_BulkCommandRequests_Status", "\"Status\" IN ('Pending', 'InProgress', 'Completed', 'CompletedWithErrors', 'Failed')");
                    table.CheckConstraint("CK_BulkCommandRequests_TotalCount", "\"TotalCount\" > 0");
                    table.ForeignKey(
                        name: "FK_BulkCommandRequests_Users",
                        column: x => x.RequestedByUserId,
                        principalTable: "Users",
                        principalColumn: "UserId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "BusinessEvents",
                columns: table => new
                {
                    EventId = table.Column<string>(type: "character varying(100)", unicode: false, maxLength: 100, nullable: false),
                    EventType = table.Column<string>(type: "character varying(80)", unicode: false, maxLength: 80, nullable: false),
                    SchemaVersion = table.Column<int>(type: "integer", nullable: false, defaultValue: 1),
                    PayloadJson = table.Column<string>(type: "jsonb", nullable: false),
                    CorrelationId = table.Column<Guid>(type: "uuid", nullable: false),
                    OccurredAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<string>(type: "character varying(30)", unicode: false, maxLength: 30, nullable: false, defaultValue: "Pending"),
                    AttemptCount = table.Column<int>(type: "integer", nullable: false),
                    NextAttemptAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ClaimedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LeaseExpiresAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ProcessedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastError = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BusinessEvents", x => x.EventId);
                    table.CheckConstraint("CK_BusinessEvents_Status", "\"Status\" IN ('Pending', 'Processing', 'Completed', 'Failed')");
                });

            migrationBuilder.CreateTable(
                name: "NotificationDeliveries",
                columns: table => new
                {
                    DeliveryId = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    NotificationId = table.Column<int>(type: "integer", nullable: true),
                    EventId = table.Column<string>(type: "character varying(100)", unicode: false, maxLength: 100, nullable: false),
                    RecipientUserId = table.Column<int>(type: "integer", nullable: false),
                    NotificationType = table.Column<string>(type: "character varying(50)", unicode: false, maxLength: 50, nullable: false),
                    Channel = table.Column<string>(type: "character varying(20)", unicode: false, maxLength: 20, nullable: false),
                    Status = table.Column<string>(type: "character varying(30)", unicode: false, maxLength: 30, nullable: false, defaultValue: "Pending"),
                    ProviderMessageId = table.Column<string>(type: "character varying(150)", unicode: false, maxLength: 150, nullable: true),
                    AttemptCount = table.Column<int>(type: "integer", nullable: false),
                    NextAttemptAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ClaimedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastAttemptAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ProviderAcceptedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ConfirmedDeliveredAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ErrorMessage = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NotificationDeliveries", x => x.DeliveryId);
                    table.CheckConstraint("CK_NotificationDeliveries_Channel", "\"Channel\" IN ('InApp', 'Email', 'Sms')");
                    table.CheckConstraint("CK_NotificationDeliveries_Status", "\"Status\" IN ('Pending', 'Processing', 'ProviderAccepted', 'ConfirmedDelivered', 'RetryableFailed', 'TerminalFailed', 'Simulated', 'SuppressedByPreference')");
                    table.ForeignKey(
                        name: "FK_NotificationDeliveries_Notifications",
                        column: x => x.NotificationId,
                        principalTable: "Notifications",
                        principalColumn: "NotificationId");
                    table.ForeignKey(
                        name: "FK_NotificationDeliveries_Users",
                        column: x => x.RecipientUserId,
                        principalTable: "Users",
                        principalColumn: "UserId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PaymentTransactions",
                columns: table => new
                {
                    PaymentTransactionId = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    BillId = table.Column<int>(type: "integer", nullable: false),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    Provider = table.Column<string>(type: "character varying(20)", unicode: false, maxLength: 20, nullable: false),
                    PaymentMethod = table.Column<string>(type: "character varying(30)", unicode: false, maxLength: 30, nullable: true),
                    Amount = table.Column<decimal>(type: "numeric(12,2)", nullable: false),
                    AmountMinorUnits = table.Column<long>(type: "bigint", nullable: false),
                    ReservedAmount = table.Column<decimal>(type: "numeric(12,2)", nullable: false),
                    Currency = table.Column<string>(type: "character varying(10)", unicode: false, maxLength: 10, nullable: false, defaultValue: "INR"),
                    Status = table.Column<string>(type: "character varying(30)", unicode: false, maxLength: 30, nullable: false, defaultValue: "Created"),
                    IdempotencyKey = table.Column<string>(type: "character varying(100)", unicode: false, maxLength: 100, nullable: false),
                    GatewayOrderId = table.Column<string>(type: "character varying(100)", unicode: false, maxLength: 100, nullable: true),
                    GatewayPaymentId = table.Column<string>(type: "character varying(100)", unicode: false, maxLength: 100, nullable: true),
                    GatewaySignature = table.Column<string>(type: "character varying(256)", unicode: false, maxLength: 256, nullable: true),
                    ReceiptNumber = table.Column<string>(type: "character varying(50)", unicode: false, maxLength: 50, nullable: true),
                    FailureCode = table.Column<string>(type: "character varying(100)", unicode: false, maxLength: 100, nullable: true),
                    FailureReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ReconciliationNote = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                    VerifiedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CompletedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ExpiresAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ConcurrencyStamp = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaymentTransactions", x => x.PaymentTransactionId);
                    table.CheckConstraint("CK_PaymentTransactions_Amounts", "\"Amount\" >= 0 AND \"AmountMinorUnits\" >= 0 AND \"ReservedAmount\" >= 0");
                    table.CheckConstraint("CK_PaymentTransactions_Provider", "\"Provider\" IN ('Mock', 'Razorpay')");
                    table.CheckConstraint("CK_PaymentTransactions_Status", "\"Status\" IN ('Created', 'PendingVerification', 'CapturedUnapplied', 'Succeeded', 'Failed', 'Cancelled', 'Expired')");
                    table.ForeignKey(
                        name: "FK_PaymentTransactions_Bills",
                        column: x => x.BillId,
                        principalTable: "Bills",
                        principalColumn: "BillId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PaymentTransactions_Users",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "UserId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RolePermissions",
                columns: table => new
                {
                    PermissionId = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    RoleName = table.Column<string>(type: "character varying(30)", unicode: false, maxLength: 30, nullable: false),
                    PermissionKey = table.Column<string>(type: "character varying(100)", unicode: false, maxLength: 100, nullable: false),
                    IsGranted = table.Column<bool>(type: "boolean", nullable: false),
                    UpdatedByUserId = table.Column<int>(type: "integer", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RolePermissions", x => x.PermissionId);
                    table.CheckConstraint("CK_RolePermissions_RoleName", "\"RoleName\" IN ('EnterpriseAdmin', 'ZoneAdmin', 'Consumer')");
                    table.ForeignKey(
                        name: "FK_RolePermissions_Users",
                        column: x => x.UpdatedByUserId,
                        principalTable: "Users",
                        principalColumn: "UserId");
                });

            migrationBuilder.CreateTable(
                name: "MeterCommands",
                columns: table => new
                {
                    CommandId = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    RequestId = table.Column<long>(type: "bigint", nullable: false),
                    MeterId = table.Column<int>(type: "integer", nullable: false),
                    CommandType = table.Column<string>(type: "character varying(40)", unicode: false, maxLength: 40, nullable: false),
                    Status = table.Column<string>(type: "character varying(30)", unicode: false, maxLength: 30, nullable: false, defaultValue: "Pending"),
                    AttemptCount = table.Column<int>(type: "integer", nullable: false),
                    MessageId = table.Column<string>(type: "character varying(100)", unicode: false, maxLength: 100, nullable: true),
                    ResultSummary = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ResultPayloadJson = table.Column<string>(type: "jsonb", nullable: true),
                    ErrorMessage = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    QueuedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ClaimedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LeaseExpiresAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CompletedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MeterCommands", x => x.CommandId);
                    table.CheckConstraint("CK_MeterCommands_CommandType", "\"CommandType\" IN ('PingMeter', 'RequestLatestReading')");
                    table.CheckConstraint("CK_MeterCommands_Status", "\"Status\" IN ('Pending', 'Queued', 'Processing', 'Succeeded', 'Failed')");
                    table.ForeignKey(
                        name: "FK_MeterCommands_BulkCommandRequests",
                        column: x => x.RequestId,
                        principalTable: "BulkCommandRequests",
                        principalColumn: "RequestId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MeterCommands_Meters",
                        column: x => x.MeterId,
                        principalTable: "Meters",
                        principalColumn: "MeterId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "UQ_Notifications_Event_User",
                table: "Notifications",
                columns: new[] { "EventId", "UserId" },
                unique: true,
                filter: "\"EventId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Meters_ZoneId_Status",
                table: "Meters",
                columns: new[] { "ZoneId", "Status" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_EnterpriseSettings_FixedTariffRate",
                table: "EnterpriseSettings",
                sql: "\"FixedTariffRate\" > 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_EnterpriseSettings_TariffMode",
                table: "EnterpriseSettings",
                sql: "\"TariffMode\" IN ('Slab', 'Fixed')");

            migrationBuilder.CreateIndex(
                name: "IX_Bills_Status_DueDate",
                table: "Bills",
                columns: new[] { "Status", "DueDate" });

            migrationBuilder.CreateIndex(
                name: "IX_Bills_UserId_BillingMonth",
                table: "Bills",
                columns: new[] { "UserId", "BillingMonth" });

            migrationBuilder.CreateIndex(
                name: "UQ_Bills_Meter_Month",
                table: "Bills",
                columns: new[] { "MeterId", "BillingMonth" },
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Bills_NonNegativeAmounts",
                table: "Bills",
                sql: "\"TotalConsumption\" >= 0 AND \"EnergyCharge\" >= 0 AND \"FixedCharge\" >= 0 AND \"TaxAmount\" >= 0 AND \"LateFee\" >= 0 AND \"TotalAmount\" >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Bills_PeriodOrder",
                table: "Bills",
                sql: "\"BillingPeriodEnd\" >= \"BillingPeriodStart\"");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Bills_TariffMode",
                table: "Bills",
                sql: "\"TariffMode\" IN ('Slab', 'Fixed')");

            migrationBuilder.CreateIndex(
                name: "IX_Alerts_AcknowledgedByUserId",
                table: "Alerts",
                column: "AcknowledgedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_Alerts_ResolvedByUserId",
                table: "Alerts",
                column: "ResolvedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_Alerts_ZoneId_Status_Severity",
                table: "Alerts",
                columns: new[] { "ZoneId", "Status", "Severity" });

            migrationBuilder.CreateIndex(
                name: "UQ_Alerts_Unresolved_Meter_Rule",
                table: "Alerts",
                columns: new[] { "MeterId", "RuleType" },
                unique: true,
                filter: "\"MeterId\" IS NOT NULL AND \"Status\" IN ('Open', 'Acknowledged')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Alerts_RuleType",
                table: "Alerts",
                sql: "\"RuleType\" IN ('HighConsumption', 'LowConsumption', 'AbnormalFrequency', 'InactiveMeter', 'Manual')");

            migrationBuilder.CreateIndex(
                name: "IX_BulkCommandRequests_RequestedBy_CreatedAt",
                table: "BulkCommandRequests",
                columns: new[] { "RequestedByUserId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "UQ_BulkCommandRequests_CorrelationId",
                table: "BulkCommandRequests",
                column: "CorrelationId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UQ_BulkCommandRequests_User_IdempotencyKey",
                table: "BulkCommandRequests",
                columns: new[] { "RequestedByUserId", "IdempotencyKey" },
                unique: true,
                filter: "\"IdempotencyKey\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_BusinessEvents_Status_NextAttemptAtUtc",
                table: "BusinessEvents",
                columns: new[] { "Status", "NextAttemptAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_MeterCommands_MeterId",
                table: "MeterCommands",
                column: "MeterId");

            migrationBuilder.CreateIndex(
                name: "IX_MeterCommands_Status_ClaimedAtUtc",
                table: "MeterCommands",
                columns: new[] { "Status", "ClaimedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "UQ_MeterCommands_Request_Meter",
                table: "MeterCommands",
                columns: new[] { "RequestId", "MeterId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_NotificationDeliveries_NotificationId",
                table: "NotificationDeliveries",
                column: "NotificationId");

            migrationBuilder.CreateIndex(
                name: "IX_NotificationDeliveries_RecipientUserId",
                table: "NotificationDeliveries",
                column: "RecipientUserId");

            migrationBuilder.CreateIndex(
                name: "IX_NotificationDeliveries_Status_NextAttemptAtUtc",
                table: "NotificationDeliveries",
                columns: new[] { "Status", "NextAttemptAtUtc" });

            migrationBuilder.CreateIndex(
                name: "UQ_NotificationDeliveries_Event_User_Channel",
                table: "NotificationDeliveries",
                columns: new[] { "EventId", "RecipientUserId", "Channel" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PaymentTransactions_UserId_CreatedAtUtc",
                table: "PaymentTransactions",
                columns: new[] { "UserId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "UQ_PaymentTransactions_ActiveOrder",
                table: "PaymentTransactions",
                column: "BillId",
                unique: true,
                filter: "\"Status\" IN ('Created', 'PendingVerification')");

            migrationBuilder.CreateIndex(
                name: "UQ_PaymentTransactions_GatewayOrderId",
                table: "PaymentTransactions",
                columns: new[] { "Provider", "GatewayOrderId" },
                unique: true,
                filter: "\"GatewayOrderId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UQ_PaymentTransactions_GatewayPaymentId",
                table: "PaymentTransactions",
                columns: new[] { "Provider", "GatewayPaymentId" },
                unique: true,
                filter: "\"GatewayPaymentId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UQ_PaymentTransactions_IdempotencyKey",
                table: "PaymentTransactions",
                columns: new[] { "BillId", "IdempotencyKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UQ_PaymentTransactions_SucceededBill",
                table: "PaymentTransactions",
                column: "BillId",
                unique: true,
                filter: "\"Status\" = 'Succeeded'");

            migrationBuilder.CreateIndex(
                name: "IX_RolePermissions_UpdatedByUserId",
                table: "RolePermissions",
                column: "UpdatedByUserId");

            migrationBuilder.CreateIndex(
                name: "UQ_RolePermissions_Role_Key",
                table: "RolePermissions",
                columns: new[] { "RoleName", "PermissionKey" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Alerts_AcknowledgedByUser",
                table: "Alerts",
                column: "AcknowledgedByUserId",
                principalTable: "Users",
                principalColumn: "UserId");

            migrationBuilder.AddForeignKey(
                name: "FK_Alerts_ResolvedByUser",
                table: "Alerts",
                column: "ResolvedByUserId",
                principalTable: "Users",
                principalColumn: "UserId");

            migrationBuilder.AddForeignKey(
                name: "FK_Bills_Meters",
                table: "Bills",
                column: "MeterId",
                principalTable: "Meters",
                principalColumn: "MeterId",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Bills_Users",
                table: "Bills",
                column: "UserId",
                principalTable: "Users",
                principalColumn: "UserId",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Alerts_AcknowledgedByUser",
                table: "Alerts");

            migrationBuilder.DropForeignKey(
                name: "FK_Alerts_ResolvedByUser",
                table: "Alerts");

            migrationBuilder.DropForeignKey(
                name: "FK_Bills_Meters",
                table: "Bills");

            migrationBuilder.DropForeignKey(
                name: "FK_Bills_Users",
                table: "Bills");

            migrationBuilder.DropTable(
                name: "BusinessEvents");

            migrationBuilder.DropTable(
                name: "MeterCommands");

            migrationBuilder.DropTable(
                name: "NotificationDeliveries");

            migrationBuilder.DropTable(
                name: "PaymentTransactions");

            migrationBuilder.DropTable(
                name: "RolePermissions");

            migrationBuilder.DropTable(
                name: "BulkCommandRequests");

            migrationBuilder.DropIndex(
                name: "UQ_Notifications_Event_User",
                table: "Notifications");

            migrationBuilder.DropIndex(
                name: "IX_Meters_ZoneId_Status",
                table: "Meters");

            migrationBuilder.DropCheckConstraint(
                name: "CK_EnterpriseSettings_FixedTariffRate",
                table: "EnterpriseSettings");

            migrationBuilder.DropCheckConstraint(
                name: "CK_EnterpriseSettings_TariffMode",
                table: "EnterpriseSettings");

            migrationBuilder.DropIndex(
                name: "IX_Bills_Status_DueDate",
                table: "Bills");

            migrationBuilder.DropIndex(
                name: "IX_Bills_UserId_BillingMonth",
                table: "Bills");

            migrationBuilder.DropIndex(
                name: "UQ_Bills_Meter_Month",
                table: "Bills");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Bills_NonNegativeAmounts",
                table: "Bills");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Bills_PeriodOrder",
                table: "Bills");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Bills_TariffMode",
                table: "Bills");

            migrationBuilder.DropIndex(
                name: "IX_Alerts_AcknowledgedByUserId",
                table: "Alerts");

            migrationBuilder.DropIndex(
                name: "IX_Alerts_ResolvedByUserId",
                table: "Alerts");

            migrationBuilder.DropIndex(
                name: "IX_Alerts_ZoneId_Status_Severity",
                table: "Alerts");

            migrationBuilder.DropIndex(
                name: "UQ_Alerts_Unresolved_Meter_Rule",
                table: "Alerts");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Alerts_RuleType",
                table: "Alerts");

            migrationBuilder.DropColumn(
                name: "EventId",
                table: "Notifications");

            migrationBuilder.DropColumn(
                name: "RelatedEntityId",
                table: "Notifications");

            migrationBuilder.DropColumn(
                name: "RelatedEntityType",
                table: "Notifications");

            migrationBuilder.DropColumn(
                name: "ExpectedReportingIntervalSeconds",
                table: "Meters");

            migrationBuilder.DropColumn(
                name: "LastAlertEvaluatedReadingId",
                table: "Meters");

            migrationBuilder.DropColumn(
                name: "DateFormat",
                table: "EnterpriseSettings");

            migrationBuilder.DropColumn(
                name: "FixedTariffRate",
                table: "EnterpriseSettings");

            migrationBuilder.DropColumn(
                name: "LastRetentionRunAtUtc",
                table: "EnterpriseSettings");

            migrationBuilder.DropColumn(
                name: "LastRetentionSummary",
                table: "EnterpriseSettings");

            migrationBuilder.DropColumn(
                name: "TariffMode",
                table: "EnterpriseSettings");

            migrationBuilder.DropColumn(
                name: "BillingPeriodEnd",
                table: "Bills");

            migrationBuilder.DropColumn(
                name: "BillingPeriodStart",
                table: "Bills");

            migrationBuilder.DropColumn(
                name: "ConcurrencyStamp",
                table: "Bills");

            migrationBuilder.DropColumn(
                name: "Currency",
                table: "Bills");

            migrationBuilder.DropColumn(
                name: "EnergyCharge",
                table: "Bills");

            migrationBuilder.DropColumn(
                name: "FixedCharge",
                table: "Bills");

            migrationBuilder.DropColumn(
                name: "GeneratedAtUtc",
                table: "Bills");

            migrationBuilder.DropColumn(
                name: "LateFee",
                table: "Bills");

            migrationBuilder.DropColumn(
                name: "LateFeeAppliedAtUtc",
                table: "Bills");

            migrationBuilder.DropColumn(
                name: "MeterId",
                table: "Bills");

            migrationBuilder.DropColumn(
                name: "TariffMode",
                table: "Bills");

            migrationBuilder.DropColumn(
                name: "TariffSnapshotJson",
                table: "Bills");

            migrationBuilder.DropColumn(
                name: "TaxAmount",
                table: "Bills");

            migrationBuilder.DropColumn(
                name: "TotalConsumption",
                table: "Bills");

            migrationBuilder.DropColumn(
                name: "AcknowledgedAtUtc",
                table: "Alerts");

            migrationBuilder.DropColumn(
                name: "AcknowledgedByUserId",
                table: "Alerts");

            migrationBuilder.DropColumn(
                name: "EvaluationWindowEndUtc",
                table: "Alerts");

            migrationBuilder.DropColumn(
                name: "EvaluationWindowStartUtc",
                table: "Alerts");

            migrationBuilder.DropColumn(
                name: "ObservedValue",
                table: "Alerts");

            migrationBuilder.DropColumn(
                name: "ResolutionNote",
                table: "Alerts");

            migrationBuilder.DropColumn(
                name: "ResolvedAtUtc",
                table: "Alerts");

            migrationBuilder.DropColumn(
                name: "ResolvedByUserId",
                table: "Alerts");

            migrationBuilder.DropColumn(
                name: "RuleType",
                table: "Alerts");

            migrationBuilder.DropColumn(
                name: "ThresholdValue",
                table: "Alerts");

            migrationBuilder.AlterColumn<decimal>(
                name: "LastReading",
                table: "Meters",
                type: "numeric(12,2)",
                nullable: true,
                defaultValue: 0m,
                oldClrType: typeof(decimal),
                oldType: "numeric(16,6)",
                oldNullable: true,
                oldDefaultValue: 0m);

            migrationBuilder.AlterColumn<decimal>(
                name: "ReadingValue",
                table: "MeterReadings",
                type: "numeric(12,2)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(16,6)");

            migrationBuilder.AlterColumn<decimal>(
                name: "Consumption",
                table: "MeterReadings",
                type: "numeric(12,2)",
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(16,6)",
                oldNullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "MeterReading",
                table: "BillDays",
                type: "numeric(12,2)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(16,6)");

            migrationBuilder.AlterColumn<decimal>(
                name: "Consumption",
                table: "BillDays",
                type: "numeric(12,2)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(16,6)");

            migrationBuilder.CreateIndex(
                name: "UQ_Bills_User_Month",
                table: "Bills",
                columns: new[] { "UserId", "BillingMonth" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Alerts_MeterId",
                table: "Alerts",
                column: "MeterId");

            migrationBuilder.CreateIndex(
                name: "IX_Alerts_ZoneId",
                table: "Alerts",
                column: "ZoneId");

            migrationBuilder.AddForeignKey(
                name: "FK_Bills_Users",
                table: "Bills",
                column: "UserId",
                principalTable: "Users",
                principalColumn: "UserId");
        }
    }
}
