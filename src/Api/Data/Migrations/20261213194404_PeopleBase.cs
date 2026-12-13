using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class PeopleBase : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "PersonId",
                table: "Participant",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "People",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FirstName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    LastName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    BirthDate = table.Column<DateOnly>(type: "date", nullable: true),
                    Pesel = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Phone = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_People", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PersonDocuments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Number = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ExpiresOn = table.Column<DateOnly>(type: "date", nullable: true),
                    PersonId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PersonDocuments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PersonDocuments_People_PersonId",
                        column: x => x.PersonId,
                        principalTable: "People",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            // Obecni uczestnicy → osoby w bazie: to samo imię i nazwisko (bez wielkości liter i nadmiarowych spacji) = jedna osoba;
            // pierwsze słowo to imię, reszta nazwisko.
            migrationBuilder.Sql("""
                WITH names AS (
                    SELECT DISTINCT ON (lower(regexp_replace(trim("FullName"), '\s+', ' ', 'g')))
                        lower(regexp_replace(trim("FullName"), '\s+', ' ', 'g')) AS key,
                        regexp_replace(trim("FullName"), '\s+', ' ', 'g') AS name
                    FROM "Participant" ORDER BY 1, 2)
                INSERT INTO "People" ("Id", "FirstName", "LastName", "BirthDate", "Pesel", "Phone", "Note")
                SELECT gen_random_uuid(), split_part(name, ' ', 1), trim(substr(name, length(split_part(name, ' ', 1)) + 1)), NULL, '', '', ''
                FROM names;
                """);
            migrationBuilder.Sql("""
                UPDATE "Participant" p SET "PersonId" = o."Id"
                FROM "People" o
                WHERE lower(regexp_replace(trim(p."FullName"), '\s+', ' ', 'g')) = lower(trim(o."FirstName" || ' ' || o."LastName"));
                """);

            migrationBuilder.CreateIndex(
                name: "IX_Participant_PersonId",
                table: "Participant",
                column: "PersonId");

            migrationBuilder.CreateIndex(
                name: "IX_PersonDocuments_PersonId",
                table: "PersonDocuments",
                column: "PersonId");

            migrationBuilder.AddForeignKey(
                name: "FK_Participant_People_PersonId",
                table: "Participant",
                column: "PersonId",
                principalTable: "People",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Participant_People_PersonId",
                table: "Participant");

            migrationBuilder.DropTable(
                name: "PersonDocuments");

            migrationBuilder.DropTable(
                name: "People");

            migrationBuilder.DropIndex(
                name: "IX_Participant_PersonId",
                table: "Participant");

            migrationBuilder.DropColumn(
                name: "PersonId",
                table: "Participant");
        }
    }
}
