using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Baudorf.PropertyCare.Data.Migrations
{
    /// <inheritdoc />
    public partial class WartungSchluesselBestand : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Schluessel_ObjektId",
                table: "Schluessel");

            migrationBuilder.AddColumn<string>(
                name: "Anlass",
                table: "Schluessel",
                type: "character varying(160)",
                maxLength: 160,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Person",
                table: "Schluessel",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SchluesselName",
                table: "Schluessel",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Kontrollrhythmus",
                table: "Objekte",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "AngebotAm",
                table: "Hinweise",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "AngebotDokumentId",
                table: "Hinweise",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ErstelltVon",
                table: "Hinweise",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Anlagen",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ObjektId = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Art = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Intervall = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Zuletzt = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    Naechste = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    Reihenfolge = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Anlagen", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Anlagen_Objekte_ObjektId",
                        column: x => x.ObjektId,
                        principalTable: "Objekte",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SchluesselSaetze",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ObjektId = table.Column<int>(type: "integer", nullable: false),
                    Bezeichnung = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Anzahl = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    Ort = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Reihenfolge = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SchluesselSaetze", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SchluesselSaetze_Objekte_ObjektId",
                        column: x => x.ObjektId,
                        principalTable: "Objekte",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Wartungen",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ObjektId = table.Column<int>(type: "integer", nullable: false),
                    Titel = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    Datum = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Text = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Wartungen", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Wartungen_Objekte_ObjektId",
                        column: x => x.ObjektId,
                        principalTable: "Objekte",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Schluessel_ObjektId_Zeitpunkt",
                table: "Schluessel",
                columns: new[] { "ObjektId", "Zeitpunkt" });

            migrationBuilder.CreateIndex(
                name: "IX_Anlagen_ObjektId",
                table: "Anlagen",
                column: "ObjektId");

            migrationBuilder.CreateIndex(
                name: "IX_SchluesselSaetze_ObjektId",
                table: "SchluesselSaetze",
                column: "ObjektId");

            migrationBuilder.CreateIndex(
                name: "IX_Wartungen_ObjektId_Datum",
                table: "Wartungen",
                columns: new[] { "ObjektId", "Datum" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Anlagen");

            migrationBuilder.DropTable(
                name: "SchluesselSaetze");

            migrationBuilder.DropTable(
                name: "Wartungen");

            migrationBuilder.DropIndex(
                name: "IX_Schluessel_ObjektId_Zeitpunkt",
                table: "Schluessel");

            migrationBuilder.DropColumn(
                name: "Anlass",
                table: "Schluessel");

            migrationBuilder.DropColumn(
                name: "Person",
                table: "Schluessel");

            migrationBuilder.DropColumn(
                name: "SchluesselName",
                table: "Schluessel");

            migrationBuilder.DropColumn(
                name: "Kontrollrhythmus",
                table: "Objekte");

            migrationBuilder.DropColumn(
                name: "AngebotAm",
                table: "Hinweise");

            migrationBuilder.DropColumn(
                name: "AngebotDokumentId",
                table: "Hinweise");

            migrationBuilder.DropColumn(
                name: "ErstelltVon",
                table: "Hinweise");

            migrationBuilder.CreateIndex(
                name: "IX_Schluessel_ObjektId",
                table: "Schluessel",
                column: "ObjektId");
        }
    }
}
