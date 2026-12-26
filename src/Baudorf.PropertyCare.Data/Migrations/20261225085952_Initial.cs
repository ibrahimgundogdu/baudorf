using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Baudorf.PropertyCare.Data.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Anfragen",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ErstelltAm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Email = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Telefon = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Ort = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    Anliegen = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Nachricht = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    Sprache = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: false),
                    DatenschutzAkzeptiertAm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    Notiz = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Anfragen", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Objekte",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Bezeichnung = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Adresse = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Ort = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Leistung = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Mandat = table.Column<int>(type: "integer", nullable: false),
                    TitelbildPfad = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    Aktiv = table.Column<bool>(type: "boolean", nullable: false),
                    ErstelltAm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Objekte", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Berichte",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ObjektId = table.Column<int>(type: "integer", nullable: false),
                    Nummer = table.Column<int>(type: "integer", nullable: false),
                    Beginn = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Ende = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    DurchgefuehrtVon = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Witterung = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    InnenTemperatur = table.Column<decimal>(type: "numeric(4,1)", precision: 4, scale: 1, nullable: true),
                    Luftfeuchte = table.Column<int>(type: "integer", nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    Zusammenfassung = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Veroeffentlicht = table.Column<bool>(type: "boolean", nullable: false),
                    VeroeffentlichtAm = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Berichte", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Berichte_Objekte_ObjektId",
                        column: x => x.ObjektId,
                        principalTable: "Objekte",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Besuche",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ObjektId = table.Column<int>(type: "integer", nullable: false),
                    GeplantAm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Durch = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Aufgaben = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    KundenWunsch = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Besuche", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Besuche_Objekte_ObjektId",
                        column: x => x.ObjektId,
                        principalTable: "Objekte",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Dokumente",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ObjektId = table.Column<int>(type: "integer", nullable: false),
                    Titel = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    Kategorie = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Pfad = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    ContentType = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Groesse = table.Column<long>(type: "bigint", nullable: false),
                    ErstelltAm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Dokumente", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Dokumente_Objekte_ObjektId",
                        column: x => x.ObjektId,
                        principalTable: "Objekte",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Hinweise",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ObjektId = table.Column<int>(type: "integer", nullable: false),
                    BerichtId = table.Column<int>(type: "integer", nullable: true),
                    Titel = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    Text = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    Art = table.Column<int>(type: "integer", nullable: false),
                    AngebotBetrag = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: true),
                    AngebotVon = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    ErstelltAm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    EntschiedenAm = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    EntschiedenVon = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    Rueckfrage = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Hinweise", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Hinweise_Objekte_ObjektId",
                        column: x => x.ObjektId,
                        principalTable: "Objekte",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Schluessel",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ObjektId = table.Column<int>(type: "integer", nullable: false),
                    Zeitpunkt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Text = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Schluessel", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Schluessel_Objekte_ObjektId",
                        column: x => x.ObjektId,
                        principalTable: "Objekte",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Zugaenge",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ObjektId = table.Column<int>(type: "integer", nullable: false),
                    Email = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    Sub = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Rolle = table.Column<int>(type: "integer", nullable: false),
                    ErstelltAm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Zugaenge", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Zugaenge_Objekte_ObjektId",
                        column: x => x.ObjektId,
                        principalTable: "Objekte",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Fotos",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    BerichtId = table.Column<int>(type: "integer", nullable: false),
                    Pfad = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Raum = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    AufgenommenAm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Reihenfolge = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Fotos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Fotos_Berichte_BerichtId",
                        column: x => x.BerichtId,
                        principalTable: "Berichte",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PruefPunkte",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    BerichtId = table.Column<int>(type: "integer", nullable: false),
                    Gruppe = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Bezeichnung = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Ergebnis = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Ok = table.Column<bool>(type: "boolean", nullable: false),
                    Reihenfolge = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PruefPunkte", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PruefPunkte_Berichte_BerichtId",
                        column: x => x.BerichtId,
                        principalTable: "Berichte",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Zaehlerstaende",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    BerichtId = table.Column<int>(type: "integer", nullable: false),
                    Art = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Wert = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    Einheit = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Veraenderung = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Zaehlerstaende", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Zaehlerstaende_Berichte_BerichtId",
                        column: x => x.BerichtId,
                        principalTable: "Berichte",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Anfragen_ErstelltAm",
                table: "Anfragen",
                column: "ErstelltAm");

            migrationBuilder.CreateIndex(
                name: "IX_Berichte_ObjektId_Nummer",
                table: "Berichte",
                columns: new[] { "ObjektId", "Nummer" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Besuche_ObjektId_GeplantAm",
                table: "Besuche",
                columns: new[] { "ObjektId", "GeplantAm" });

            migrationBuilder.CreateIndex(
                name: "IX_Dokumente_ObjektId",
                table: "Dokumente",
                column: "ObjektId");

            migrationBuilder.CreateIndex(
                name: "IX_Fotos_BerichtId",
                table: "Fotos",
                column: "BerichtId");

            migrationBuilder.CreateIndex(
                name: "IX_Hinweise_ObjektId_Status",
                table: "Hinweise",
                columns: new[] { "ObjektId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_PruefPunkte_BerichtId",
                table: "PruefPunkte",
                column: "BerichtId");

            migrationBuilder.CreateIndex(
                name: "IX_Schluessel_ObjektId",
                table: "Schluessel",
                column: "ObjektId");

            migrationBuilder.CreateIndex(
                name: "IX_Zaehlerstaende_BerichtId",
                table: "Zaehlerstaende",
                column: "BerichtId");

            migrationBuilder.CreateIndex(
                name: "IX_Zugaenge_Email",
                table: "Zugaenge",
                column: "Email");

            migrationBuilder.CreateIndex(
                name: "IX_Zugaenge_ObjektId_Email",
                table: "Zugaenge",
                columns: new[] { "ObjektId", "Email" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Zugaenge_Sub",
                table: "Zugaenge",
                column: "Sub");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Anfragen");

            migrationBuilder.DropTable(
                name: "Besuche");

            migrationBuilder.DropTable(
                name: "Dokumente");

            migrationBuilder.DropTable(
                name: "Fotos");

            migrationBuilder.DropTable(
                name: "Hinweise");

            migrationBuilder.DropTable(
                name: "PruefPunkte");

            migrationBuilder.DropTable(
                name: "Schluessel");

            migrationBuilder.DropTable(
                name: "Zaehlerstaende");

            migrationBuilder.DropTable(
                name: "Zugaenge");

            migrationBuilder.DropTable(
                name: "Berichte");

            migrationBuilder.DropTable(
                name: "Objekte");
        }
    }
}
