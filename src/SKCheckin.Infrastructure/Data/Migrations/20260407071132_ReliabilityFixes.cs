using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SKCheckin.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class ReliabilityFixes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ExportJobItems_Guests_GuestId",
                table: "ExportJobItems");

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "Users",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "Templates",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "TemplateMappings",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "Guests",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "Gates",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "ExportJobs",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "ExportJobItems",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "EventUsers",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "Events",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "Devices",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "Checkins",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.CreateIndex(
                name: "IX_Checkins_EventId_ScannedAt",
                table: "Checkins",
                columns: new[] { "EventId", "ScannedAt" });

            migrationBuilder.AddForeignKey(
                name: "FK_ExportJobItems_Guests_GuestId",
                table: "ExportJobItems",
                column: "GuestId",
                principalTable: "Guests",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ExportJobItems_Guests_GuestId",
                table: "ExportJobItems");

            migrationBuilder.DropIndex(
                name: "IX_Checkins_EventId_ScannedAt",
                table: "Checkins");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "Templates");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "TemplateMappings");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "Guests");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "Gates");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "ExportJobs");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "ExportJobItems");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "EventUsers");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "Events");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "Devices");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "Checkins");

            migrationBuilder.AddForeignKey(
                name: "FK_ExportJobItems_Guests_GuestId",
                table: "ExportJobItems",
                column: "GuestId",
                principalTable: "Guests",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
