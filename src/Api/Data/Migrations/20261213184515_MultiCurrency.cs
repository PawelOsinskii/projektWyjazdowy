using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class MultiCurrency : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Kolejność ręczna: najpierw nowe kolumny i tabela, przeniesienie danych, dopiero potem usunięcie starych kolumn.
            migrationBuilder.AddColumn<string>(
                name: "Currency",
                table: "Cost",
                type: "character varying(3)",
                maxLength: 3,
                nullable: false,
                defaultValue: "PLN");

            migrationBuilder.CreateTable(
                name: "TripRates",
                columns: table => new
                {
                    Code = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    TripId = table.Column<Guid>(type: "uuid", nullable: false),
                    Rate = table.Column<decimal>(type: "numeric(14,6)", precision: 14, scale: 6, nullable: false),
                    NbpDate = table.Column<DateOnly>(type: "date", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TripRates", x => new { x.TripId, x.Code });
                    table.ForeignKey(
                        name: "FK_TripRates_Trips_TripId",
                        column: x => x.TripId,
                        principalTable: "Trips",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            // Koszty w euro → waluta EUR; kurs euro wyjazdu → tabela kursów (dla wyjazdów, które mają koszty w euro).
            migrationBuilder.Sql("""UPDATE "Cost" SET "Currency" = 'EUR' WHERE "InEur";""");
            migrationBuilder.Sql("""
                INSERT INTO "TripRates" ("TripId", "Code", "Rate", "NbpDate")
                SELECT t."Id", 'EUR', t."EurRate", NULL FROM "Trips" t
                WHERE EXISTS (SELECT 1 FROM "Cost" c WHERE c."TripId" = t."Id" AND c."InEur");
                """);

            migrationBuilder.DropColumn(
                name: "EurRate",
                table: "Trips");

            migrationBuilder.DropColumn(
                name: "InEur",
                table: "Cost");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "EurRate",
                table: "Trips",
                type: "numeric(12,4)",
                precision: 12,
                scale: 4,
                nullable: false,
                defaultValue: 4.30m);

            migrationBuilder.AddColumn<bool>(
                name: "InEur",
                table: "Cost",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // Inne waluty niż EUR nie miały odpowiednika – przy cofnięciu zostają liczone jak złote.
            migrationBuilder.Sql("""UPDATE "Cost" SET "InEur" = TRUE WHERE "Currency" = 'EUR';""");
            migrationBuilder.Sql("""UPDATE "Trips" t SET "EurRate" = ROUND(r."Rate", 4) FROM "TripRates" r WHERE r."TripId" = t."Id" AND r."Code" = 'EUR';""");

            migrationBuilder.DropTable(
                name: "TripRates");

            migrationBuilder.DropColumn(
                name: "Currency",
                table: "Cost");
        }
    }
}
