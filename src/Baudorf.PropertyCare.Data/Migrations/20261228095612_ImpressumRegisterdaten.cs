using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Baudorf.PropertyCare.Data.Migrations
{
    /// <inheritdoc />
    public partial class ImpressumRegisterdaten : Migration
    {
        // Handelsregister und Umsatzsteuer-ID laut Andrea Krüger. replace() lässt inzwischen geänderte Texte unberührt.
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                UPDATE "WebRecht" SET "Html" = regexp_replace(replace(replace("Html",
                    'HRB &lt;wird ergänzt&gt;', 'HRB 29431'),
                    'UStG: &lt;wird ergänzt&gt;', 'UStG: DE 196832894'),
                    '\s*<p[^>]*>Mit &lt;wird ergänzt&gt; markierte Angaben[^<]*</p>', ''),
                    "GeaendertAm" = now(), "GeaendertVon" = 'System'
                WHERE "Slug" = 'impressum' AND "Html" LIKE '%&lt;wird ergänzt&gt;%';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}
