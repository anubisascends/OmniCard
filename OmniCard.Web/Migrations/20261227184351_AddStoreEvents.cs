using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OmniCard.Web.Migrations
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
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "StoreEvents",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SiteId = table.Column<int>(type: "int", nullable: false),
                    Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    EventType = table.Column<string>(type: "nvarchar(24)", maxLength: 24, nullable: false),
                    Game = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                    StartsAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    EndsAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    TimeZoneId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    MaxSlots = table.Column<int>(type: "int", nullable: true),
                    EnableWaitlist = table.Column<bool>(type: "bit", nullable: false),
                    CheckInCutoffMinutes = table.Column<int>(type: "int", nullable: true),
                    EntryFee = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    IsTaxable = table.Column<bool>(type: "bit", nullable: false),
                    ReservationHoldHours = table.Column<int>(type: "int", nullable: false),
                    Description = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    PrizeSupportNotes = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    LinkedInventoryProductId = table.Column<int>(type: "int", nullable: true),
                    SeriesId = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                    Status = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    Revision = table.Column<int>(type: "int", nullable: false),
                    SyncToGoogle = table.Column<bool>(type: "bit", nullable: false),
                    GoogleCalendarEventId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    GoogleCalendarId = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    LastSyncedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    SyncPending = table.Column<bool>(type: "bit", nullable: false),
                    SyncError = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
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
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    EventId = table.Column<int>(type: "int", nullable: false),
                    CustomerId = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    PaymentStatus = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    Source = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    PlayerId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    ReservationExpiresAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    OrderId = table.Column<int>(type: "int", nullable: true),
                    CheckedInAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    KitGivenAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    PrizeCredit = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false)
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
