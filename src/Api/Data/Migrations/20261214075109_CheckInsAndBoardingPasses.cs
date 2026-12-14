using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class CheckInsAndBoardingPasses : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "FlightCheckIns",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FlightId = table.Column<Guid>(type: "uuid", nullable: false),
                    DoneAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    DoneBy = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    PassContentType = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    PassSize = table.Column<int>(type: "integer", nullable: true),
                    PassUploadedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    PassUploadedBy = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    ParticipantId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FlightCheckIns", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FlightCheckIns_Flight_FlightId",
                        column: x => x.FlightId,
                        principalTable: "Flight",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_FlightCheckIns_Participant_ParticipantId",
                        column: x => x.ParticipantId,
                        principalTable: "Participant",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "BoardingPasses",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Data = table.Column<byte[]>(type: "bytea", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BoardingPasses", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BoardingPasses_FlightCheckIns_Id",
                        column: x => x.Id,
                        principalTable: "FlightCheckIns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FlightCheckIns_FlightId",
                table: "FlightCheckIns",
                column: "FlightId");

            migrationBuilder.CreateIndex(
                name: "IX_FlightCheckIns_ParticipantId_FlightId",
                table: "FlightCheckIns",
                columns: new[] { "ParticipantId", "FlightId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BoardingPasses");

            migrationBuilder.DropTable(
                name: "FlightCheckIns");
        }
    }
}
