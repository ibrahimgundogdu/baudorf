using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Baudorf.PropertyCare.Data.Migrations
{
    /// <inheritdoc />
    public partial class BerichtVideo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Dauer",
                table: "Fotos",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "Video",
                table: "Fotos",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "VorschauPfad",
                table: "Fotos",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Dauer",
                table: "Fotos");

            migrationBuilder.DropColumn(
                name: "Video",
                table: "Fotos");

            migrationBuilder.DropColumn(
                name: "VorschauPfad",
                table: "Fotos");
        }
    }
}
