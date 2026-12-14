using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class GuestTripPage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "Deposit",
                table: "Trips",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "DepositDue",
                table: "Trips",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ExcludedText",
                table: "Trips",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "IncludedText",
                table: "Trips",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "RequiredDocument",
                table: "Trips",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "SignupDeadline",
                table: "Trips",
                type: "date",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Deposit",
                table: "Trips");

            migrationBuilder.DropColumn(
                name: "DepositDue",
                table: "Trips");

            migrationBuilder.DropColumn(
                name: "ExcludedText",
                table: "Trips");

            migrationBuilder.DropColumn(
                name: "IncludedText",
                table: "Trips");

            migrationBuilder.DropColumn(
                name: "RequiredDocument",
                table: "Trips");

            migrationBuilder.DropColumn(
                name: "SignupDeadline",
                table: "Trips");
        }
    }
}
