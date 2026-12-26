using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Baudorf.PropertyCare.Data.Migrations
{
    /// <inheritdoc />
    public partial class WartungDatumUndErinnerung : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "AnlageId",
                table: "Wartungen",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DokumentId",
                table: "Wartungen",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "ErinnertFuer",
                table: "Wartungen",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Notiz",
                table: "Wartungen",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "ErinnertFuer",
                table: "SchluesselSaetze",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "RueckgabeBis",
                table: "SchluesselSaetze",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "ErinnertFuer",
                table: "Anlagen",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "IntervallMonate",
                table: "Anlagen",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "NaechsteAm",
                table: "Anlagen",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "ZuletztAm",
                table: "Anlagen",
                type: "date",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Wartungen_AnlageId",
                table: "Wartungen",
                column: "AnlageId");

            migrationBuilder.CreateIndex(
                name: "IX_Wartungen_DokumentId",
                table: "Wartungen",
                column: "DokumentId");

            migrationBuilder.AddForeignKey(
                name: "FK_Wartungen_Anlagen_AnlageId",
                table: "Wartungen",
                column: "AnlageId",
                principalTable: "Anlagen",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_Wartungen_Dokumente_DokumentId",
                table: "Wartungen",
                column: "DokumentId",
                principalTable: "Dokumente",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Wartungen_Anlagen_AnlageId",
                table: "Wartungen");

            migrationBuilder.DropForeignKey(
                name: "FK_Wartungen_Dokumente_DokumentId",
                table: "Wartungen");

            migrationBuilder.DropIndex(
                name: "IX_Wartungen_AnlageId",
                table: "Wartungen");

            migrationBuilder.DropIndex(
                name: "IX_Wartungen_DokumentId",
                table: "Wartungen");

            migrationBuilder.DropColumn(
                name: "AnlageId",
                table: "Wartungen");

            migrationBuilder.DropColumn(
                name: "DokumentId",
                table: "Wartungen");

            migrationBuilder.DropColumn(
                name: "ErinnertFuer",
                table: "Wartungen");

            migrationBuilder.DropColumn(
                name: "Notiz",
                table: "Wartungen");

            migrationBuilder.DropColumn(
                name: "ErinnertFuer",
                table: "SchluesselSaetze");

            migrationBuilder.DropColumn(
                name: "RueckgabeBis",
                table: "SchluesselSaetze");

            migrationBuilder.DropColumn(
                name: "ErinnertFuer",
                table: "Anlagen");

            migrationBuilder.DropColumn(
                name: "IntervallMonate",
                table: "Anlagen");

            migrationBuilder.DropColumn(
                name: "NaechsteAm",
                table: "Anlagen");

            migrationBuilder.DropColumn(
                name: "ZuletztAm",
                table: "Anlagen");
        }
    }
}
