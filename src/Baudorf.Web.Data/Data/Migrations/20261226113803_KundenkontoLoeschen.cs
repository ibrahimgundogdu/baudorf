using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Baudorf.Web.Data.Migrations
{
    /// <summary>
    /// Kundenkonto löschen für das CRM. Seine Datenbankrolle darf in AspNetUsers nicht löschen, sondern nur diese
    /// Funktion aufrufen (GRANT in deploy/crm-web-zugang.sh). Konten mit Rolle Admin oder Redakteur weist sie ab.
    /// </summary>
    public partial class KundenkontoLoeschen : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE FUNCTION public.kundenkonto_loeschen(konto text) RETURNS boolean
                LANGUAGE plpgsql SECURITY DEFINER SET search_path = public, pg_temp AS $$
                BEGIN
                    DELETE FROM "AspNetUsers" u WHERE u."Id" = konto AND NOT EXISTS (
                        SELECT 1 FROM "AspNetUserRoles" ur JOIN "AspNetRoles" r ON r."Id" = ur."RoleId"
                        WHERE ur."UserId" = u."Id" AND r."Name" IN ('Admin', 'Redakteur'));
                    RETURN FOUND;
                END $$;
                REVOKE ALL ON FUNCTION public.kundenkonto_loeschen(text) FROM PUBLIC;
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION public.kundenkonto_loeschen(text);");
        }
    }
}
