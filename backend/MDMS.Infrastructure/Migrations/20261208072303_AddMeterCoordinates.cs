using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MDMS.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddMeterCoordinates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "Latitude",
                table: "Meters",
                type: "numeric(9,6)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Longitude",
                table: "Meters",
                type: "numeric(9,6)",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Meters_Latitude",
                table: "Meters",
                sql: "\"Latitude\" IS NULL OR (\"Latitude\" >= -90 AND \"Latitude\" <= 90)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Meters_Longitude",
                table: "Meters",
                sql: "\"Longitude\" IS NULL OR (\"Longitude\" >= -180 AND \"Longitude\" <= 180)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Meters_Latitude",
                table: "Meters");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Meters_Longitude",
                table: "Meters");

            migrationBuilder.DropColumn(
                name: "Latitude",
                table: "Meters");

            migrationBuilder.DropColumn(
                name: "Longitude",
                table: "Meters");
        }
    }
}
