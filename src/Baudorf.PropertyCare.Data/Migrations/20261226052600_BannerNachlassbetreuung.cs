using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Baudorf.PropertyCare.Data.Migrations
{
    /// <inheritdoc />
    public partial class BannerNachlassbetreuung : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Gewerbe gehört nicht zu den Leistungen: Das vorbereitete zweite Banner zeigt jetzt die Immobilien-Nachlassbetreuung.
            // Nur solange es niemand im CRM bearbeitet hat.
            migrationBuilder.Sql("""
                UPDATE "Banner" SET "Aktiv" = true, "Standardbild" = 'interior', "FokusX" = 70, "FokusY" = 50,
                    "ReiterDe" = 'Erbimmobilie', "ReiterEn" = 'Inherited home',
                    "OberzeileDe" = 'Nachlassbetreuung · Ruhrgebiet', "OberzeileEn" = 'Inherited property care · Ruhr region',
                    "TitelDe" = E'Ein geerbtes Zuhause.\nIn guten Händen.', "TitelEn" = E'An inherited home.\nIn good hands.',
                    "TextDe" = 'Wir kümmern uns persönlich und diskret um die geerbte Immobilie, auch wenn Sie weit entfernt leben.',
                    "TextEn" = 'We look after the inherited property personally and discreetly, even if you live far away.',
                    "KnopfDe" = 'Mehr zur Nachlassbetreuung', "KnopfEn" = 'About inherited property care',
                    "KnopfZusatzDe" = 'Unser besonderer Schwerpunkt', "KnopfZusatzEn" = 'Our special focus',
                    "KnopfZiel" = '/leistungen/nachlassbetreuung'
                WHERE "ReiterDe" = 'Büro und Gewerbe' AND "BildId" IS NULL AND "GeaendertVon" IS NULL AND NOT "Aktiv";
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
