using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Baudorf.PropertyCare.Data.Migrations
{
    /// <inheritdoc />
    public partial class EingangAusgang : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "EingangAusgang",
                columns: table => new
                {
                    Schluessel = table.Column<Guid>(type: "uuid", nullable: false),
                    Art = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Nutzlast = table.Column<string>(type: "text", nullable: false),
                    ErstelltAm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    NaechsterVersuchAm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    GesendetAm = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Versuche = table.Column<int>(type: "integer", nullable: false),
                    LetzterFehler = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EingangAusgang", x => x.Schluessel);
                });

            migrationBuilder.CreateIndex(
                name: "IX_EingangAusgang_NaechsterVersuchAm",
                table: "EingangAusgang",
                column: "NaechsterVersuchAm",
                filter: "\"GesendetAm\" IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EingangAusgang");
        }
    }
}
