using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Baudorf.PropertyCare.Data.Migrations
{
    /// <inheritdoc />
    public partial class BerichtEntwurf : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Zaehlerstaende_BerichtId",
                table: "Zaehlerstaende");

            migrationBuilder.DropIndex(
                name: "IX_Fotos_BerichtId",
                table: "Fotos");

            migrationBuilder.AddColumn<bool>(
                name: "Geprueft",
                table: "PruefPunkte",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ClientId",
                table: "Hinweise",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PruefPunktId",
                table: "Hinweise",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "Veroeffentlicht",
                table: "Hinweise",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ClientId",
                table: "Fotos",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PruefPunktId",
                table: "Fotos",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "Veroeffentlicht",
                table: "Dokumente",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<int>(
                name: "BesuchId",
                table: "Berichte",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "BerichtAufgaben",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    BerichtId = table.Column<int>(type: "integer", nullable: false),
                    Text = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Erledigt = table.Column<bool>(type: "boolean", nullable: false),
                    Reihenfolge = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BerichtAufgaben", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BerichtAufgaben_Berichte_BerichtId",
                        column: x => x.BerichtId,
                        principalTable: "Berichte",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Zaehlerstaende_BerichtId_Art",
                table: "Zaehlerstaende",
                columns: new[] { "BerichtId", "Art" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Hinweise_ObjektId_ClientId",
                table: "Hinweise",
                columns: new[] { "ObjektId", "ClientId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Fotos_BerichtId_ClientId",
                table: "Fotos",
                columns: new[] { "BerichtId", "ClientId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Berichte_BesuchId",
                table: "Berichte",
                column: "BesuchId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BerichtAufgaben_BerichtId",
                table: "BerichtAufgaben",
                column: "BerichtId");

            migrationBuilder.AddForeignKey(
                name: "FK_Berichte_Besuche_BesuchId",
                table: "Berichte",
                column: "BesuchId",
                principalTable: "Besuche",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Berichte_Besuche_BesuchId",
                table: "Berichte");

            migrationBuilder.DropTable(
                name: "BerichtAufgaben");

            migrationBuilder.DropIndex(
                name: "IX_Zaehlerstaende_BerichtId_Art",
                table: "Zaehlerstaende");

            migrationBuilder.DropIndex(
                name: "IX_Hinweise_ObjektId_ClientId",
                table: "Hinweise");

            migrationBuilder.DropIndex(
                name: "IX_Fotos_BerichtId_ClientId",
                table: "Fotos");

            migrationBuilder.DropIndex(
                name: "IX_Berichte_BesuchId",
                table: "Berichte");

            migrationBuilder.DropColumn(
                name: "Geprueft",
                table: "PruefPunkte");

            migrationBuilder.DropColumn(
                name: "ClientId",
                table: "Hinweise");

            migrationBuilder.DropColumn(
                name: "PruefPunktId",
                table: "Hinweise");

            migrationBuilder.DropColumn(
                name: "Veroeffentlicht",
                table: "Hinweise");

            migrationBuilder.DropColumn(
                name: "ClientId",
                table: "Fotos");

            migrationBuilder.DropColumn(
                name: "PruefPunktId",
                table: "Fotos");

            migrationBuilder.DropColumn(
                name: "Veroeffentlicht",
                table: "Dokumente");

            migrationBuilder.DropColumn(
                name: "BesuchId",
                table: "Berichte");

            migrationBuilder.CreateIndex(
                name: "IX_Zaehlerstaende_BerichtId",
                table: "Zaehlerstaende",
                column: "BerichtId");

            migrationBuilder.CreateIndex(
                name: "IX_Fotos_BerichtId",
                table: "Fotos",
                column: "BerichtId");
        }
    }
}
