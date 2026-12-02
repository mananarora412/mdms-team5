using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace MDMS.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "EnterpriseSettings",
                columns: table => new
                {
                    SettingId = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    DataRetentionPeriod = table.Column<int>(type: "integer", nullable: true),
                    AutoLogoutTimer = table.Column<int>(type: "integer", nullable: true),
                    AuditLogRetention = table.Column<int>(type: "integer", nullable: true),
                    TimeZone = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    DefaultLanguage = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    Currency = table.Column<string>(type: "character varying(10)", unicode: false, maxLength: 10, nullable: true, defaultValue: "INR"),
                    EmailNotifications = table.Column<bool>(type: "boolean", nullable: true, defaultValue: true),
                    SMSNotifications = table.Column<bool>(type: "boolean", nullable: true, defaultValue: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK__Enterpri__54372B1DA79F2616", x => x.SettingId);
                });

            migrationBuilder.CreateTable(
                name: "Alerts",
                columns: table => new
                {
                    AlertId = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ZoneId = table.Column<int>(type: "integer", nullable: false),
                    MeterId = table.Column<int>(type: "integer", nullable: true),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Severity = table.Column<string>(type: "character varying(20)", unicode: false, maxLength: 20, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", unicode: false, maxLength: 20, nullable: false, defaultValue: "Open"),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true, defaultValueSql: "CURRENT_TIMESTAMP")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK__Alerts__EBB16A8DDE7441B7", x => x.AlertId);
                    table.CheckConstraint("CK_Alerts_Severity", "\"Severity\" IN ('Critical', 'Warning', 'Info')");
                    table.CheckConstraint("CK_Alerts_Status", "\"Status\" IN ('Open', 'Acknowledged', 'Resolved')");
                });

            migrationBuilder.CreateTable(
                name: "AuditLogs",
                columns: table => new
                {
                    LogId = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    UserId = table.Column<int>(type: "integer", nullable: true),
                    Action = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Resource = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    Status = table.Column<string>(type: "character varying(30)", unicode: false, maxLength: 30, nullable: true),
                    Timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: true, defaultValueSql: "CURRENT_TIMESTAMP")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK__AuditLog__5E54864883500933", x => x.LogId);
                });

            migrationBuilder.CreateTable(
                name: "BillDays",
                columns: table => new
                {
                    BillDayId = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    BillId = table.Column<int>(type: "integer", nullable: false),
                    ReadingDate = table.Column<DateOnly>(type: "date", nullable: false),
                    MeterReading = table.Column<decimal>(type: "numeric(12,2)", nullable: false),
                    Consumption = table.Column<decimal>(type: "numeric(12,2)", nullable: false),
                    Cost = table.Column<decimal>(type: "numeric(12,2)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK__BillDays__DD6F4916C333C557", x => x.BillDayId);
                });

            migrationBuilder.CreateTable(
                name: "Bills",
                columns: table => new
                {
                    BillId = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    BillingMonth = table.Column<DateOnly>(type: "date", nullable: false),
                    TotalAmount = table.Column<decimal>(type: "numeric(12,2)", nullable: false),
                    DueDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", unicode: false, maxLength: 20, nullable: false),
                    PaidOn = table.Column<DateOnly>(type: "date", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true, defaultValueSql: "CURRENT_TIMESTAMP")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK__Bills__11F2FC6A824E4F36", x => x.BillId);
                    table.CheckConstraint("CK_Bills_Status", "\"Status\" IN ('Paid', 'Pending', 'Overdue')");
                });

            migrationBuilder.CreateTable(
                name: "MeterReadings",
                columns: table => new
                {
                    ReadingId = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    MeterId = table.Column<int>(type: "integer", nullable: false),
                    ReadingTime = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ReadingValue = table.Column<decimal>(type: "numeric(12,2)", nullable: false),
                    Consumption = table.Column<decimal>(type: "numeric(12,2)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK__MeterRea__C80F9C4EB66739D7", x => x.ReadingId);
                });

            migrationBuilder.CreateTable(
                name: "Meters",
                columns: table => new
                {
                    MeterId = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    OwnerUserId = table.Column<int>(type: "integer", nullable: false),
                    ZoneId = table.Column<int>(type: "integer", nullable: false),
                    MeterNumber = table.Column<string>(type: "character varying(50)", unicode: false, maxLength: 50, nullable: false),
                    Address = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    Status = table.Column<string>(type: "character varying(20)", unicode: false, maxLength: 20, nullable: false, defaultValue: "Active"),
                    InstalledDate = table.Column<DateOnly>(type: "date", nullable: true),
                    TariffCategory = table.Column<string>(type: "character varying(50)", unicode: false, maxLength: 50, nullable: true),
                    LastReading = table.Column<decimal>(type: "numeric(12,2)", nullable: true, defaultValue: 0m)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK__Meters__59223BAC9DDB08D1", x => x.MeterId);
                    table.CheckConstraint("CK_Meters_Status", "\"Status\" IN ('Active', 'Deactivated', 'Pending')");
                });

            migrationBuilder.CreateTable(
                name: "Notifications",
                columns: table => new
                {
                    NotificationId = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Message = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Type = table.Column<string>(type: "character varying(50)", unicode: false, maxLength: 50, nullable: true),
                    IsRead = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true, defaultValueSql: "CURRENT_TIMESTAMP")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK__Notifica__20CF2E12BDD24C8D", x => x.NotificationId);
                });

            migrationBuilder.CreateTable(
                name: "Users",
                columns: table => new
                {
                    UserId = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ZoneId = table.Column<int>(type: "integer", nullable: true),
                    FullName = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Email = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Phone = table.Column<string>(type: "character varying(15)", unicode: false, maxLength: 15, nullable: true),
                    Role = table.Column<string>(type: "character varying(30)", unicode: false, maxLength: 30, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", unicode: false, maxLength: 20, nullable: false, defaultValue: "Active"),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true, defaultValueSql: "CURRENT_TIMESTAMP")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK__Users__1788CC4CE10D61B5", x => x.UserId);
                    table.CheckConstraint("CK_Users_Role", "\"Role\" IN ('EnterpriseAdmin', 'ZoneAdmin', 'Consumer')");
                    table.CheckConstraint("CK_Users_Status", "\"Status\" IN ('Active', 'Deactivated', 'Pending')");
                });

            migrationBuilder.CreateTable(
                name: "Zones",
                columns: table => new
                {
                    ZoneId = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ZoneName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Location = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Pincode = table.Column<string>(type: "character varying(10)", unicode: false, maxLength: 10, nullable: true),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Status = table.Column<string>(type: "character varying(20)", unicode: false, maxLength: 20, nullable: false, defaultValue: "Active"),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true, defaultValueSql: "CURRENT_TIMESTAMP"),
                    AdminUserId = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK__Zones__601667B50E9B1EC4", x => x.ZoneId);
                    table.CheckConstraint("CK_Zones_Status", "\"Status\" IN ('Active', 'Deactivated')");
                    table.ForeignKey(
                        name: "FK_Zones_Admin",
                        column: x => x.AdminUserId,
                        principalTable: "Users",
                        principalColumn: "UserId");
                });

            migrationBuilder.CreateTable(
                name: "ZoneSettings",
                columns: table => new
                {
                    SettingId = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ZoneId = table.Column<int>(type: "integer", nullable: false),
                    HighConsumptionThreshold = table.Column<decimal>(type: "numeric(12,2)", nullable: true),
                    LowConsumptionThreshold = table.Column<decimal>(type: "numeric(12,2)", nullable: true),
                    AbnormalReadingFrequency = table.Column<int>(type: "integer", nullable: true),
                    InactiveMeterDuration = table.Column<int>(type: "integer", nullable: true),
                    EmailNotifications = table.Column<bool>(type: "boolean", nullable: true, defaultValue: true),
                    SMSNotifications = table.Column<bool>(type: "boolean", nullable: true, defaultValue: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK__ZoneSett__54372B1DE6686400", x => x.SettingId);
                    table.ForeignKey(
                        name: "FK__ZoneSetti__ZoneI__6E01572D",
                        column: x => x.ZoneId,
                        principalTable: "Zones",
                        principalColumn: "ZoneId");
                });

            migrationBuilder.CreateIndex(
                name: "IX_Alerts_MeterId",
                table: "Alerts",
                column: "MeterId");

            migrationBuilder.CreateIndex(
                name: "IX_Alerts_ZoneId",
                table: "Alerts",
                column: "ZoneId");

            migrationBuilder.CreateIndex(
                name: "IX_AuditLogs_UserId",
                table: "AuditLogs",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "UQ_BillDays_Date",
                table: "BillDays",
                columns: new[] { "BillId", "ReadingDate" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UQ_Bills_User_Month",
                table: "Bills",
                columns: new[] { "UserId", "BillingMonth" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UQ_MeterReadings_Time",
                table: "MeterReadings",
                columns: new[] { "MeterId", "ReadingTime" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Meters_OwnerUserId",
                table: "Meters",
                column: "OwnerUserId");

            migrationBuilder.CreateIndex(
                name: "UQ__Meters__999CDEB35953FCA8",
                table: "Meters",
                column: "MeterNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_UserId",
                table: "Notifications",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_Users_ZoneId",
                table: "Users",
                column: "ZoneId");

            migrationBuilder.CreateIndex(
                name: "UQ__Users__A9D105342CEC4967",
                table: "Users",
                column: "Email",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UQ_Users_UserId_ZoneId",
                table: "Users",
                columns: new[] { "UserId", "ZoneId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Zones_AdminUserId",
                table: "Zones",
                column: "AdminUserId");

            migrationBuilder.CreateIndex(
                name: "UQ__ZoneSett__601667B4CF411816",
                table: "ZoneSettings",
                column: "ZoneId",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK__Alerts__MeterId__5FB337D6",
                table: "Alerts",
                column: "MeterId",
                principalTable: "Meters",
                principalColumn: "MeterId");

            migrationBuilder.AddForeignKey(
                name: "FK__Alerts__ZoneId__5EBF139D",
                table: "Alerts",
                column: "ZoneId",
                principalTable: "Zones",
                principalColumn: "ZoneId");

            migrationBuilder.AddForeignKey(
                name: "FK__AuditLogs__UserI__68487DD7",
                table: "AuditLogs",
                column: "UserId",
                principalTable: "Users",
                principalColumn: "UserId");

            migrationBuilder.AddForeignKey(
                name: "FK_BillDays_Bills",
                table: "BillDays",
                column: "BillId",
                principalTable: "Bills",
                principalColumn: "BillId");

            migrationBuilder.AddForeignKey(
                name: "FK_Bills_Users",
                table: "Bills",
                column: "UserId",
                principalTable: "Users",
                principalColumn: "UserId");

            migrationBuilder.AddForeignKey(
                name: "FK_MeterReadings_Meters",
                table: "MeterReadings",
                column: "MeterId",
                principalTable: "Meters",
                principalColumn: "MeterId");

            migrationBuilder.AddForeignKey(
                name: "FK_Meters_Users",
                table: "Meters",
                column: "OwnerUserId",
                principalTable: "Users",
                principalColumn: "UserId");

            migrationBuilder.AddForeignKey(
                name: "FK__Notificat__UserI__6477ECF3",
                table: "Notifications",
                column: "UserId",
                principalTable: "Users",
                principalColumn: "UserId");

            migrationBuilder.AddForeignKey(
                name: "FK_Users_Zones",
                table: "Users",
                column: "ZoneId",
                principalTable: "Zones",
                principalColumn: "ZoneId");

            migrationBuilder.Sql(
                """
                ALTER TABLE "Users"
                    ADD CONSTRAINT "UQ_Users_UserId_ZoneId_Key" UNIQUE ("UserId", "ZoneId");
                ALTER TABLE "Meters"
                    ADD CONSTRAINT "FK_Meters_OwnerZone" FOREIGN KEY ("OwnerUserId", "ZoneId")
                    REFERENCES "Users" ("UserId", "ZoneId");
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                ALTER TABLE "Meters" DROP CONSTRAINT IF EXISTS "FK_Meters_OwnerZone";
                ALTER TABLE "Users" DROP CONSTRAINT IF EXISTS "UQ_Users_UserId_ZoneId_Key";
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_Users_Zones",
                table: "Users");

            migrationBuilder.DropTable(
                name: "Alerts");

            migrationBuilder.DropTable(
                name: "AuditLogs");

            migrationBuilder.DropTable(
                name: "BillDays");

            migrationBuilder.DropTable(
                name: "EnterpriseSettings");

            migrationBuilder.DropTable(
                name: "MeterReadings");

            migrationBuilder.DropTable(
                name: "Notifications");

            migrationBuilder.DropTable(
                name: "ZoneSettings");

            migrationBuilder.DropTable(
                name: "Bills");

            migrationBuilder.DropTable(
                name: "Meters");

            migrationBuilder.DropTable(
                name: "Zones");

            migrationBuilder.DropTable(
                name: "Users");
        }
    }
}
