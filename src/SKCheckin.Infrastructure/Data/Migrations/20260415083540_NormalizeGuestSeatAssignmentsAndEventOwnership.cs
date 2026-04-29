using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SKCheckin.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class NormalizeGuestSeatAssignmentsAndEventOwnership : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("CREATE EXTENSION IF NOT EXISTS pgcrypto;");

            migrationBuilder.DropIndex(
                name: "UX_Guests_EventId_SeatNumber",
                table: "Guests");

            migrationBuilder.AlterColumn<string>(
                name: "SeatNumber",
                table: "Guests",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(50)",
                oldMaxLength: 50,
                oldNullable: true);

            migrationBuilder.CreateTable(
                name: "GuestSeatAssignments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EventId = table.Column<Guid>(type: "uuid", nullable: false),
                    GuestId = table.Column<Guid>(type: "uuid", nullable: false),
                    SeatLabel = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    SeatOrder = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    UpdatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DeletedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GuestSeatAssignments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GuestSeatAssignments_Events_EventId",
                        column: x => x.EventId,
                        principalTable: "Events",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_GuestSeatAssignments_Guests_GuestId",
                        column: x => x.GuestId,
                        principalTable: "Guests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_GuestSeatAssignments_GuestId",
                table: "GuestSeatAssignments",
                column: "GuestId");

            migrationBuilder.CreateIndex(
                name: "IX_GuestSeatAssignments_GuestId_SeatOrder",
                table: "GuestSeatAssignments",
                columns: new[] { "GuestId", "SeatOrder" });

            migrationBuilder.CreateIndex(
                name: "UX_GuestSeatAssignments_EventId_SeatLabel",
                table: "GuestSeatAssignments",
                columns: new[] { "EventId", "SeatLabel" },
                unique: true,
                filter: "NOT \"IsDeleted\"");

            migrationBuilder.Sql("""
                INSERT INTO "EventUsers" (
                    "Id",
                    "EventId",
                    "UserId",
                    "Role",
                    "CreatedAt",
                    "CreatedBy",
                    "IsDeleted")
                SELECT
                    gen_random_uuid(),
                    e."Id",
                    u."Id",
                    0,
                    NOW(),
                    'migration-backfill',
                    FALSE
                FROM "Events" e
                INNER JOIN "Users" u
                    ON lower(u."Username") = lower(e."CreatedBy")
                LEFT JOIN "EventUsers" eu
                    ON eu."EventId" = e."Id"
                   AND eu."UserId" = u."Id"
                   AND NOT eu."IsDeleted"
                WHERE e."CreatedBy" IS NOT NULL
                  AND trim(e."CreatedBy") <> ''
                  AND eu."Id" IS NULL;
                """);

            migrationBuilder.Sql("""
                WITH exploded AS (
                    SELECT
                        g."Id" AS guest_id,
                        g."EventId" AS event_id,
                        UPPER(BTRIM(seat_parts.seat_label)) AS seat_label,
                        seat_parts.ordinality - 1 AS seat_order,
                        g."CreatedAt" AS guest_created_at
                    FROM "Guests" g
                    CROSS JOIN LATERAL regexp_split_to_table(COALESCE(g."SeatNumber", ''), '\s*,\s*')
                        WITH ORDINALITY AS seat_parts(seat_label, ordinality)
                    WHERE NOT g."IsDeleted"
                      AND BTRIM(COALESCE(seat_parts.seat_label, '')) <> ''
                ),
                dedup_per_guest AS (
                    SELECT
                        guest_id,
                        event_id,
                        seat_label,
                        MIN(seat_order) AS seat_order,
                        MIN(guest_created_at) AS guest_created_at
                    FROM exploded
                    GROUP BY guest_id, event_id, seat_label
                ),
                ranked AS (
                    SELECT
                        guest_id,
                        event_id,
                        seat_label,
                        seat_order,
                        ROW_NUMBER() OVER (
                            PARTITION BY event_id, seat_label
                            ORDER BY guest_created_at, guest_id
                        ) AS seat_rank
                    FROM dedup_per_guest
                )
                INSERT INTO "GuestSeatAssignments" (
                    "Id",
                    "EventId",
                    "GuestId",
                    "SeatLabel",
                    "SeatOrder",
                    "CreatedAt",
                    "CreatedBy",
                    "IsDeleted")
                SELECT
                    gen_random_uuid(),
                    event_id,
                    guest_id,
                    seat_label,
                    seat_order,
                    NOW(),
                    'migration-backfill',
                    FALSE
                FROM ranked
                WHERE seat_rank = 1;
                """);

            migrationBuilder.Sql("""
                UPDATE "Guests" g
                SET "SeatNumber" = seat_map.seat_number
                FROM (
                    SELECT
                        "GuestId",
                        string_agg("SeatLabel", ', ' ORDER BY "SeatOrder") AS seat_number
                    FROM "GuestSeatAssignments"
                    WHERE NOT "IsDeleted"
                    GROUP BY "GuestId"
                ) AS seat_map
                WHERE g."Id" = seat_map."GuestId";
                """);

            migrationBuilder.Sql("""
                UPDATE "Guests" g
                SET "SeatNumber" = NULL
                WHERE NOT EXISTS (
                    SELECT 1
                    FROM "GuestSeatAssignments" s
                    WHERE s."GuestId" = g."Id"
                      AND NOT s."IsDeleted"
                );
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DELETE FROM "EventUsers"
                WHERE "CreatedBy" = 'migration-backfill';
                """);

            migrationBuilder.DropTable(
                name: "GuestSeatAssignments");

            migrationBuilder.AlterColumn<string>(
                name: "SeatNumber",
                table: "Guests",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(500)",
                oldMaxLength: 500,
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "UX_Guests_EventId_SeatNumber",
                table: "Guests",
                columns: new[] { "EventId", "SeatNumber" },
                unique: true,
                filter: "\"SeatNumber\" IS NOT NULL AND NOT \"IsDeleted\"");
        }
    }
}
