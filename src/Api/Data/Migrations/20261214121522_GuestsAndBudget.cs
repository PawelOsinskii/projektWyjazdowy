using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class GuestsAndBudget : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "BudgetConfirmed",
                table: "Trips",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "GuestPrice",
                table: "Trips",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MaxPeople",
                table: "Trips",
                type: "integer",
                nullable: false,
                defaultValue: 20);

            migrationBuilder.AddColumn<bool>(
                name: "ShowToGuests",
                table: "Trips",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // Istniejące wyjazdy organizowane od razu widoczne dla gości (jak domyślnie przy nowych).
            migrationBuilder.Sql("UPDATE \"Trips\" SET \"ShowToGuests\" = \"Organized\";");

            migrationBuilder.AddColumn<string>(
                name: "GuestToken",
                table: "Organizer",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "GuestTokenHash",
                table: "Organizer",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Organizer_GuestTokenHash",
                table: "Organizer",
                column: "GuestTokenHash",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Organizer_GuestTokenHash",
                table: "Organizer");

            migrationBuilder.DropColumn(
                name: "BudgetConfirmed",
                table: "Trips");

            migrationBuilder.DropColumn(
                name: "GuestPrice",
                table: "Trips");

            migrationBuilder.DropColumn(
                name: "MaxPeople",
                table: "Trips");

            migrationBuilder.DropColumn(
                name: "ShowToGuests",
                table: "Trips");

            migrationBuilder.DropColumn(
                name: "GuestToken",
                table: "Organizer");

            migrationBuilder.DropColumn(
                name: "GuestTokenHash",
                table: "Organizer");
        }
    }
}
