using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Baudorf.PropertyCare.Data.Migrations
{
    /// <inheritdoc />
    public partial class BannerNeubau : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Drittes Banner: Neubauwohnungen und Bauträger. Nur, wenn noch Platz ist (Banner.MaxAnzahl) und keines dorthin führt.
            migrationBuilder.Sql("""
                INSERT INTO "Banner" ("Reihenfolge", "Aktiv", "ReiterDe", "ReiterEn", "OberzeileDe", "OberzeileEn", "TitelDe", "TitelEn", "TextDe", "TextEn",
                    "KnopfDe", "KnopfEn", "KnopfZusatzDe", "KnopfZusatzEn", "KnopfZiel", "Standardbild", "BildBreite", "FokusX", "FokusY", "GeaendertAm")
                SELECT (SELECT COALESCE(MAX("Reihenfolge"), 0) + 1 FROM "Banner"), true, 'Neubau', 'New build',
                    'Für Bauträger · Ruhrgebiet', 'For developers · Ruhr region',
                    E'Fertig gebaut.\nGut betreut.', E'Newly built.\nIn good care.',
                    'Wir kontrollieren und pflegen fertiggestellte, noch ungenutzte Wohnungen bis zum Einzug.',
                    'We inspect and look after completed, still unused flats until move-in.',
                    'Mehr zur Neubaubetreuung', 'About new-build care', 'Für Bauträger und Projektentwickler', 'For property and project developers',
                    '/leistungen/neubau-bautraeger', 'neubau', 0, 75, 50, now()
                WHERE (SELECT COUNT(*) FROM "Banner") < 4
                    AND NOT EXISTS (SELECT 1 FROM "Banner" WHERE "KnopfZiel" = '/leistungen/neubau-bautraeger');
                """);
            // Mit drei Reitern ist "Inherited home" zu lang und würde abgeschnitten.
            migrationBuilder.Sql("""
                UPDATE "Banner" SET "ReiterEn" = 'Inherited' WHERE "ReiterEn" = 'Inherited home' AND "GeaendertVon" IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
