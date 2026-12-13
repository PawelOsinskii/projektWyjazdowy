using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class HotelCoordinates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "GooglePlaceId",
                table: "Hotel");

            migrationBuilder.AddColumn<double>(
                name: "Latitude",
                table: "Hotel",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "Longitude",
                table: "Hotel",
                type: "double precision",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Latitude",
                table: "Hotel");

            migrationBuilder.DropColumn(
                name: "Longitude",
                table: "Hotel");

            migrationBuilder.AddColumn<string>(
                name: "GooglePlaceId",
                table: "Hotel",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);
        }
    }
}
