using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SKCheckin.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class HardenSecurityAndCheckinUnique : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "ResetPasswordToken",
                table: "Users",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "text",
                oldNullable: true);

            // Add nullable first, backfill each row with its own random 32-byte hex
            // value (pgcrypto.gen_random_uuid is already available — see prior
            // migration `NormalizeGuestSeatAssignmentsAndEventOwnership`), then
            // promote to NOT NULL. If we shipped defaultValue: "" everyone's
            // SecurityStamp would be empty, defeating its purpose on migration day.
            migrationBuilder.AddColumn<string>(
                name: "SecurityStamp",
                table: "Users",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);
            migrationBuilder.Sql(
                "UPDATE \"Users\" SET \"SecurityStamp\" = REPLACE(gen_random_uuid()::text, '-', '') WHERE \"SecurityStamp\" IS NULL;");
            migrationBuilder.AlterColumn<string>(
                name: "SecurityStamp",
                table: "Users",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64,
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "UX_Checkins_EventId_GuestId_Valid",
                table: "Checkins",
                columns: new[] { "EventId", "GuestId" },
                unique: true,
                filter: "\"IsValid\" = true AND \"GuestId\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_Checkins_EventId_GuestId_Valid",
                table: "Checkins");

            migrationBuilder.DropColumn(
                name: "SecurityStamp",
                table: "Users");

            migrationBuilder.AlterColumn<string>(
                name: "ResetPasswordToken",
                table: "Users",
                type: "text",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(200)",
                oldMaxLength: 200,
                oldNullable: true);
        }
    }
}
