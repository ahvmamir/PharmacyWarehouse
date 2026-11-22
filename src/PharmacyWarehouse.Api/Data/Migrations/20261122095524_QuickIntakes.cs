using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PharmacyWarehouse.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class QuickIntakes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "QuickIntakes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    UserId = table.Column<Guid>(type: "TEXT", nullable: false),
                    IsReceipt = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Text = table.Column<string>(type: "TEXT", nullable: true),
                    Photo = table.Column<byte[]>(type: "BLOB", nullable: true),
                    PhotoType = table.Column<string>(type: "TEXT", nullable: true),
                    ReviewedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                    ReviewedById = table.Column<Guid>(type: "TEXT", nullable: true),
                    StockRecordId = table.Column<Guid>(type: "TEXT", nullable: true),
                    Rejected = table.Column<bool>(type: "INTEGER", nullable: false),
                    ReviewNote = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_QuickIntakes", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_QuickIntakes_ReviewedAtUtc",
                table: "QuickIntakes",
                column: "ReviewedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_QuickIntakes_StockRecordId",
                table: "QuickIntakes",
                column: "StockRecordId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_QuickIntakes_UserId_CreatedAtUtc",
                table: "QuickIntakes",
                columns: new[] { "UserId", "CreatedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "QuickIntakes");
        }
    }
}
