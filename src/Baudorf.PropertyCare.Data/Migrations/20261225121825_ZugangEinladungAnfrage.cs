using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Baudorf.PropertyCare.Data.Migrations
{
    /// <inheritdoc />
    public partial class ZugangEinladungAnfrage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Einladungen",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ObjektId = table.Column<int>(type: "integer", nullable: false),
                    Email = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    Rolle = table.Column<int>(type: "integer", nullable: false),
                    Sprache = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: false),
                    TokenHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ErstelltAm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    GueltigBis = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ErstelltVon = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    AngenommenAm = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ZurueckgezogenAm = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ZugangsanfrageId = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Einladungen", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Einladungen_Objekte_ObjektId",
                        column: x => x.ObjektId,
                        principalTable: "Objekte",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Zugangsanfragen",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ErstelltAm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Email = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Telefon = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    ObjektAngabe = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Beziehung = table.Column<int>(type: "integer", nullable: false),
                    Nachricht = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Sprache = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: false),
                    DatenschutzAkzeptiertAm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    BearbeitetAm = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    BearbeitetVon = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Notiz = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Zugangsanfragen", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ZugangsProtokolle",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Zeitpunkt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Aktion = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Email = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ObjektId = table.Column<int>(type: "integer", nullable: true),
                    Von = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Details = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ZugangsProtokolle", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Einladungen_ObjektId_Email",
                table: "Einladungen",
                columns: new[] { "ObjektId", "Email" });

            migrationBuilder.CreateIndex(
                name: "IX_Einladungen_TokenHash",
                table: "Einladungen",
                column: "TokenHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Zugangsanfragen_Status_ErstelltAm",
                table: "Zugangsanfragen",
                columns: new[] { "Status", "ErstelltAm" });

            migrationBuilder.CreateIndex(
                name: "IX_ZugangsProtokolle_Zeitpunkt",
                table: "ZugangsProtokolle",
                column: "Zeitpunkt");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Einladungen");

            migrationBuilder.DropTable(
                name: "Zugangsanfragen");

            migrationBuilder.DropTable(
                name: "ZugangsProtokolle");
        }
    }
}
