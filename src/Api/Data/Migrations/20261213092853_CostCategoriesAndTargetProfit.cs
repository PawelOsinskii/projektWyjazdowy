using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class CostCategoriesAndTargetProfit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Category",
                table: "Cost");

            migrationBuilder.AddColumn<decimal>(
                name: "TargetProfit",
                table: "Trips",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<Guid>(
                name: "CategoryId",
                table: "Cost",
                type: "uuid",
                nullable: false,
                // Istniejące koszty trafiają do rodzaju „Inne” (wstawianego niżej, przed kluczem obcym).
                defaultValue: new Guid("00000000-0000-0000-0000-000000000008"));

            migrationBuilder.CreateTable(
                name: "CostCategories",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    BuiltIn = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CostCategories", x => x.Id);
                });

            migrationBuilder.InsertData(
                table: "CostCategories",
                columns: new[] { "Id", "BuiltIn", "Name", "SortOrder" },
                values: new object[,]
                {
                    { new Guid("00000000-0000-0000-0000-000000000001"), true, "Loty", 10 },
                    { new Guid("00000000-0000-0000-0000-000000000002"), true, "Nocleg", 20 },
                    { new Guid("00000000-0000-0000-0000-000000000003"), true, "Paliwo i opłaty", 30 },
                    { new Guid("00000000-0000-0000-0000-000000000004"), true, "Transport na miejscu", 40 },
                    { new Guid("00000000-0000-0000-0000-000000000005"), true, "Bilety", 50 },
                    { new Guid("00000000-0000-0000-0000-000000000006"), true, "Jedzenie", 60 },
                    { new Guid("00000000-0000-0000-0000-000000000007"), true, "Ubezpieczenie", 70 },
                    { new Guid("00000000-0000-0000-0000-000000000008"), true, "Inne", 1000 }
                });

            migrationBuilder.CreateIndex(
                name: "IX_Cost_CategoryId",
                table: "Cost",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_CostCategories_Name",
                table: "CostCategories",
                column: "Name",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Cost_CostCategories_CategoryId",
                table: "Cost",
                column: "CategoryId",
                principalTable: "CostCategories",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Cost_CostCategories_CategoryId",
                table: "Cost");

            migrationBuilder.DropTable(
                name: "CostCategories");

            migrationBuilder.DropIndex(
                name: "IX_Cost_CategoryId",
                table: "Cost");

            migrationBuilder.DropColumn(
                name: "TargetProfit",
                table: "Trips");

            migrationBuilder.DropColumn(
                name: "CategoryId",
                table: "Cost");

            migrationBuilder.AddColumn<string>(
                name: "Category",
                table: "Cost",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");
        }
    }
}
