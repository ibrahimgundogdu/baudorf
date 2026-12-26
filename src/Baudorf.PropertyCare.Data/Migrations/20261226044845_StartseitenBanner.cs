using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Baudorf.PropertyCare.Data.Migrations
{
    /// <inheritdoc />
    public partial class StartseitenBanner : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Banner",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Reihenfolge = table.Column<int>(type: "integer", nullable: false),
                    Aktiv = table.Column<bool>(type: "boolean", nullable: false),
                    ReiterDe = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    ReiterEn = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: true),
                    OberzeileDe = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    OberzeileEn = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    TitelDe = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    TitelEn = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    TextDe = table.Column<string>(type: "character varying(220)", maxLength: 220, nullable: false),
                    TextEn = table.Column<string>(type: "character varying(220)", maxLength: 220, nullable: true),
                    KnopfDe = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    KnopfEn = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    KnopfZusatzDe = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    KnopfZusatzEn = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    KnopfZiel = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Standardbild = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    BildId = table.Column<Guid>(type: "uuid", nullable: true),
                    BildBreite = table.Column<int>(type: "integer", nullable: false),
                    FokusX = table.Column<int>(type: "integer", nullable: false),
                    FokusY = table.Column<int>(type: "integer", nullable: false),
                    GeaendertAm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    GeaendertVon = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Banner", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Banner_BildId",
                table: "Banner",
                column: "BildId");

            // Bisheriges Banner (aktiv) und Entwurf für Büro und Gewerbe (inaktiv, bis Andrea ein Foto hochlädt)
            string[] spalten = ["Reihenfolge", "Aktiv", "ReiterDe", "ReiterEn", "OberzeileDe", "OberzeileEn", "TitelDe", "TitelEn", "TextDe", "TextEn",
                "KnopfDe", "KnopfEn", "KnopfZusatzDe", "KnopfZusatzEn", "KnopfZiel", "Standardbild", "BildBreite", "FokusX", "FokusY", "GeaendertAm"];
            var am = new DateTime(2026, 12, 26, 0, 0, 0, DateTimeKind.Utc);
            migrationBuilder.InsertData("Banner", spalten, new object[] { 1, true, "Wohnen", "Residential",
                "Ihre persönliche Immobilienrepräsentanz · Ruhrgebiet", "Your personal property representation · Ruhr region",
                "Ihr Eigentum.\nUnsere Verantwortung.", "Your property.\nOur responsibility.",
                "Wir sind vor Ort, wenn Sie es nicht sein können. Persönlich, diskret und mit dem geschulten Blick einer Architektin.",
                "We are there when you cannot be. Personal, discreet and with the trained eye of an architect.",
                "Leistungen entdecken", "Discover our services", "Fünf Bereiche, ein Ansprechpartner", "Five areas, one contact",
                "#leistungen", "hero", 0, 50, 50, am });
            migrationBuilder.InsertData("Banner", spalten, new object[] { 2, false, "Büro und Gewerbe", "Commercial",
                "Büro und Gewerbe · Ruhrgebiet", "Office and commercial · Ruhr region",
                "Ihr Geschäft.\nUnsere Sorgfalt.", "Your business.\nOur care.",
                "Büros, Praxen, Ladenlokale und leerstehende Flächen. Regelmäßig kontrolliert, gepflegt und dokumentiert.",
                "Offices, practices, shops and vacant space. Regularly checked, maintained and documented.",
                "Gewerbeflächen betreuen", "Commercial property care", "Leistungen im Überblick", "Services at a glance",
                "/leistungen", null, 0, 50, 50, am });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Banner");
        }
    }
}
