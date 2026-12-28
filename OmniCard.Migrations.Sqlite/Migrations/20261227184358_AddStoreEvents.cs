using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OmniCard.Migrations.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class AddStoreEvents : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "EventRegistrationId",
                table: "OrderLines",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "StoreEvents",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    SiteId = table.Column<int>(type: "INTEGER", nullable: false),
                    Title = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false, collation: "NOCASE"),
                    EventType = table.Column<string>(type: "TEXT", maxLength: 24, nullable: false),
                    Game = table.Column<string>(type: "TEXT", maxLength: 32, nullable: true),
                    StartsAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    EndsAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    TimeZoneId = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false, collation: "NOCASE"),
                    MaxSlots = table.Column<int>(type: "INTEGER", nullable: true),
                    EnableWaitlist = table.Column<bool>(type: "INTEGER", nullable: false),
                    CheckInCutoffMinutes = table.Column<int>(type: "INTEGER", nullable: true),
                    EntryFee = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: false),
                    IsTaxable = table.Column<bool>(type: "INTEGER", nullable: false),
                    ReservationHoldHours = table.Column<int>(type: "INTEGER", nullable: false),
                    Description = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: true, collation: "NOCASE"),
                    PrizeSupportNotes = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: true, collation: "NOCASE"),
                    LinkedInventoryProductId = table.Column<int>(type: "INTEGER", nullable: true),
                    SeriesId = table.Column<string>(type: "TEXT", maxLength: 32, nullable: true, collation: "NOCASE"),
                    Status = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    CreatedByName = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false, collation: "NOCASE"),
                    Revision = table.Column<int>(type: "INTEGER", nullable: false),
                    SyncToGoogle = table.Column<bool>(type: "INTEGER", nullable: false),
                    GoogleCalendarEventId = table.Column<string>(type: "TEXT", maxLength: 128, nullable: true, collation: "NOCASE"),
                    GoogleCalendarId = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true, collation: "NOCASE"),
                    LastSyncedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    SyncPending = table.Column<bool>(type: "INTEGER", nullable: false),
                    SyncError = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true, collation: "NOCASE")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StoreEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StoreEvents_Products_LinkedInventoryProductId",
                        column: x => x.LinkedInventoryProductId,
                        principalTable: "Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_StoreEvents_Sites_SiteId",
                        column: x => x.SiteId,
                        principalTable: "Sites",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "EventRegistrations",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    EventId = table.Column<int>(type: "INTEGER", nullable: false),
                    CustomerId = table.Column<int>(type: "INTEGER", nullable: false),
                    Status = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    PaymentStatus = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    Source = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    PlayerId = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true, collation: "NOCASE"),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    CreatedByName = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false, collation: "NOCASE"),
                    ReservationExpiresAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    OrderId = table.Column<int>(type: "INTEGER", nullable: true),
                    CheckedInAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    KitGivenAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    PrizeCredit = table.Column<double>(type: "REAL", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EventRegistrations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EventRegistrations_Customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_EventRegistrations_StoreEvents_EventId",
                        column: x => x.EventId,
                        principalTable: "StoreEvents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_OrderLines_EventRegistrationId",
                table: "OrderLines",
                column: "EventRegistrationId");

            migrationBuilder.CreateIndex(
                name: "IX_EventRegistrations_CustomerId",
                table: "EventRegistrations",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_EventRegistrations_EventId_CustomerId",
                table: "EventRegistrations",
                columns: new[] { "EventId", "CustomerId" },
                unique: true,
                filter: "[Status] IN ('PendingPayment','Registered','Waitlisted','CheckedIn')");

            migrationBuilder.CreateIndex(
                name: "IX_EventRegistrations_EventId_Status",
                table: "EventRegistrations",
                columns: new[] { "EventId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_EventRegistrations_Status_ReservationExpiresAt",
                table: "EventRegistrations",
                columns: new[] { "Status", "ReservationExpiresAt" });

            migrationBuilder.CreateIndex(
                name: "IX_StoreEvents_LinkedInventoryProductId",
                table: "StoreEvents",
                column: "LinkedInventoryProductId");

            migrationBuilder.CreateIndex(
                name: "IX_StoreEvents_SeriesId",
                table: "StoreEvents",
                column: "SeriesId");

            migrationBuilder.CreateIndex(
                name: "IX_StoreEvents_SiteId",
                table: "StoreEvents",
                column: "SiteId");

            migrationBuilder.CreateIndex(
                name: "IX_StoreEvents_StartsAt",
                table: "StoreEvents",
                column: "StartsAt");

            migrationBuilder.CreateIndex(
                name: "IX_StoreEvents_SyncPending",
                table: "StoreEvents",
                column: "SyncPending");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EventRegistrations");

            migrationBuilder.DropTable(
                name: "StoreEvents");

            migrationBuilder.DropIndex(
                name: "IX_OrderLines_EventRegistrationId",
                table: "OrderLines");

            migrationBuilder.DropColumn(
                name: "EventRegistrationId",
                table: "OrderLines");
        }
    }
}
