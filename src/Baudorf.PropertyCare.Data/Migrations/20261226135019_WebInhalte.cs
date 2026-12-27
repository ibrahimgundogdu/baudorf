using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Baudorf.PropertyCare.Data.Migrations
{
    /// <inheritdoc />
    public partial class WebInhalte : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "WebAngaben",
                columns: table => new
                {
                    Schluessel = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Wert = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    GeaendertAm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    GeaendertVon = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebAngaben", x => x.Schluessel);
                });

            migrationBuilder.CreateTable(
                name: "WebFotos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Breite = table.Column<int>(type: "integer", nullable: false),
                    ErstelltAm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebFotos", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "WebFragen",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    FrageDe = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    FrageEn = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    AntwortDe = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    AntwortEn = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Reihenfolge = table.Column<int>(type: "integer", nullable: false),
                    Aktiv = table.Column<bool>(type: "boolean", nullable: false),
                    GeaendertAm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    GeaendertVon = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebFragen", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "WebMandate",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Name = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    FuerDe = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    FuerEn = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    TextDe = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    TextEn = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    PunkteDe = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    PunkteEn = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    AbschlussDe = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    AbschlussEn = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    Hervorgehoben = table.Column<bool>(type: "boolean", nullable: false),
                    Reihenfolge = table.Column<int>(type: "integer", nullable: false),
                    Aktiv = table.Column<bool>(type: "boolean", nullable: false),
                    GeaendertAm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    GeaendertVon = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebMandate", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "WebRecht",
                columns: table => new
                {
                    Slug = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Html = table.Column<string>(type: "text", nullable: false),
                    GeaendertAm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    GeaendertVon = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebRecht", x => x.Slug);
                });

            migrationBuilder.CreateTable(
                name: "WebTexte",
                columns: table => new
                {
                    Schluessel = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    De = table.Column<string>(type: "character varying(1200)", maxLength: 1200, nullable: false),
                    En = table.Column<string>(type: "character varying(1200)", maxLength: 1200, nullable: true),
                    GeaendertAm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    GeaendertVon = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebTexte", x => x.Schluessel);
                });

            migrationBuilder.CreateTable(
                name: "WebArtikel",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Slug = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    KategorieDe = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    KategorieEn = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    TitelDe = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    TitelEn = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    TeaserDe = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    TeaserEn = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    Minuten = table.Column<int>(type: "integer", nullable: false),
                    TextDe = table.Column<string>(type: "text", nullable: false),
                    TextEn = table.Column<string>(type: "text", nullable: true),
                    ChecklisteDe = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    ChecklisteEn = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Standardbild = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    FotoId = table.Column<Guid>(type: "uuid", nullable: true),
                    Reihenfolge = table.Column<int>(type: "integer", nullable: false),
                    Aktiv = table.Column<bool>(type: "boolean", nullable: false),
                    GeaendertAm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    GeaendertVon = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebArtikel", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WebArtikel_WebFotos_FotoId",
                        column: x => x.FotoId,
                        principalTable: "WebFotos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "WebFotoPlaetze",
                columns: table => new
                {
                    Schluessel = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    FotoId = table.Column<Guid>(type: "uuid", nullable: false),
                    GeaendertAm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    GeaendertVon = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebFotoPlaetze", x => x.Schluessel);
                    table.ForeignKey(
                        name: "FK_WebFotoPlaetze_WebFotos_FotoId",
                        column: x => x.FotoId,
                        principalTable: "WebFotos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "WebLeistungen",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Slug = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Anliegen = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Kennung = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    TitelDe = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    TitelEn = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    ClaimDe = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    ClaimEn = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    IntroDe = table.Column<string>(type: "character varying(600)", maxLength: 600, nullable: false),
                    IntroEn = table.Column<string>(type: "character varying(600)", maxLength: 600, nullable: true),
                    KurzDe = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    KurzEn = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    TagDe = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    TagEn = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    FuerWenDe = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    FuerWenEn = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    PunkteDe = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    PunkteEn = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    GrenzeDe = table.Column<string>(type: "character varying(600)", maxLength: 600, nullable: true),
                    GrenzeEn = table.Column<string>(type: "character varying(600)", maxLength: 600, nullable: true),
                    Standardbild = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    FotoId = table.Column<Guid>(type: "uuid", nullable: true),
                    Reihenfolge = table.Column<int>(type: "integer", nullable: false),
                    Aktiv = table.Column<bool>(type: "boolean", nullable: false),
                    GeaendertAm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    GeaendertVon = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebLeistungen", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WebLeistungen_WebFotos_FotoId",
                        column: x => x.FotoId,
                        principalTable: "WebFotos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WebArtikel_FotoId",
                table: "WebArtikel",
                column: "FotoId");

            migrationBuilder.CreateIndex(
                name: "IX_WebArtikel_Slug",
                table: "WebArtikel",
                column: "Slug",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WebFotoPlaetze_FotoId",
                table: "WebFotoPlaetze",
                column: "FotoId");

            migrationBuilder.CreateIndex(
                name: "IX_WebLeistungen_FotoId",
                table: "WebLeistungen",
                column: "FotoId");

            migrationBuilder.CreateIndex(
                name: "IX_WebLeistungen_Slug",
                table: "WebLeistungen",
                column: "Slug",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WebAngaben");

            migrationBuilder.DropTable(
                name: "WebArtikel");

            migrationBuilder.DropTable(
                name: "WebFotoPlaetze");

            migrationBuilder.DropTable(
                name: "WebFragen");

            migrationBuilder.DropTable(
                name: "WebLeistungen");

            migrationBuilder.DropTable(
                name: "WebMandate");

            migrationBuilder.DropTable(
                name: "WebRecht");

            migrationBuilder.DropTable(
                name: "WebTexte");

            migrationBuilder.DropTable(
                name: "WebFotos");
        }
    }
}
