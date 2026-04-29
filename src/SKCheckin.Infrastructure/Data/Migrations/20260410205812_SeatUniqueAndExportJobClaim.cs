using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SKCheckin.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class SeatUniqueAndExportJobClaim : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ClaimedAt",
                table: "ExportJobs",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ClaimedBy",
                table: "ExportJobs",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "UX_Guests_EventId_SeatNumber",
                table: "Guests",
                columns: new[] { "EventId", "SeatNumber" },
                unique: true,
                filter: "\"SeatNumber\" IS NOT NULL AND NOT \"IsDeleted\"");

            migrationBuilder.CreateIndex(
                name: "IX_ExportJobs_Status_CreatedAt",
                table: "ExportJobs",
                columns: new[] { "Status", "CreatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_Guests_EventId_SeatNumber",
                table: "Guests");

            migrationBuilder.DropIndex(
                name: "IX_ExportJobs_Status_CreatedAt",
                table: "ExportJobs");

            migrationBuilder.DropColumn(
                name: "ClaimedAt",
                table: "ExportJobs");

            migrationBuilder.DropColumn(
                name: "ClaimedBy",
                table: "ExportJobs");
        }
    }
}
