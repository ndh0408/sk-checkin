using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SKCheckin.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddAuditLogEventFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Detail",
                table: "AuditLogs",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EventId",
                table: "AuditLogs",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EventName",
                table: "AuditLogs",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Detail",
                table: "AuditLogs");

            migrationBuilder.DropColumn(
                name: "EventId",
                table: "AuditLogs");

            migrationBuilder.DropColumn(
                name: "EventName",
                table: "AuditLogs");
        }
    }
}
