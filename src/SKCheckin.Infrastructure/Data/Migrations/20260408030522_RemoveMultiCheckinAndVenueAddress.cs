using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SKCheckin.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class RemoveMultiCheckinAndVenueAddress : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AllowMultipleCheckin",
                table: "Events");

            migrationBuilder.DropColumn(
                name: "MaxCheckinPerGuest",
                table: "Events");

            migrationBuilder.DropColumn(
                name: "VenueAddress",
                table: "Events");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AllowMultipleCheckin",
                table: "Events",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "MaxCheckinPerGuest",
                table: "Events",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "VenueAddress",
                table: "Events",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);
        }
    }
}
