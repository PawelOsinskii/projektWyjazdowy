using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class CostPaymentPln : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "AmountPln",
                table: "CostPayment",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            // Dotychczasowe wpłaty: w zł = kwota; w obcej walucie – po kursie wyjazdu (organizator poprawi na kwotę z karty).
            migrationBuilder.Sql("""
                UPDATE "CostPayment" p SET "AmountPln" = CASE
                    WHEN c."Currency" = 'PLN' THEN p."Amount"
                    ELSE ROUND(p."Amount" * COALESCE((SELECT r."Rate" FROM "TripRates" r WHERE r."TripId" = c."TripId" AND r."Code" = c."Currency"), 0), 2)
                END
                FROM "Cost" c WHERE c."Id" = p."CostId";
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AmountPln",
                table: "CostPayment");
        }
    }
}
