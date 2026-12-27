using Baudorf.Shared.Eingang;
using Microsoft.EntityFrameworkCore;

namespace Baudorf.PropertyCare.Data;

public class PcDbContext(DbContextOptions<PcDbContext> options) : DbContext(options)
{
    public DbSet<Anfrage> Anfragen => Set<Anfrage>();
    public DbSet<Objekt> Objekte => Set<Objekt>();
    public DbSet<ObjektZugang> Zugaenge => Set<ObjektZugang>();
    public DbSet<Bericht> Berichte => Set<Bericht>();
    public DbSet<BerichtAufgabe> BerichtAufgaben => Set<BerichtAufgabe>();
    public DbSet<BerichtFoto> Fotos => Set<BerichtFoto>();
    public DbSet<PruefPunkt> PruefPunkte => Set<PruefPunkt>();
    public DbSet<Zaehlerstand> Zaehlerstaende => Set<Zaehlerstand>();
    public DbSet<Hinweis> Hinweise => Set<Hinweis>();
    public DbSet<Dokument> Dokumente => Set<Dokument>();
    public DbSet<Besuch> Besuche => Set<Besuch>();
    public DbSet<SchluesselEintrag> Schluessel => Set<SchluesselEintrag>();
    public DbSet<SchluesselSatz> SchluesselSaetze => Set<SchluesselSatz>();
    public DbSet<Anlage> Anlagen => Set<Anlage>();
    public DbSet<WartungsTermin> Wartungen => Set<WartungsTermin>();
    public DbSet<Einladung> Einladungen => Set<Einladung>();
    public DbSet<Zugangsanfrage> Zugangsanfragen => Set<Zugangsanfrage>();
    public DbSet<ZugangsProtokoll> ZugangsProtokolle => Set<ZugangsProtokoll>();
    public DbSet<Banner> Banner => Set<Banner>();
    public DbSet<WebLeistung> WebLeistungen => Set<WebLeistung>();
    public DbSet<WebMandat> WebMandate => Set<WebMandat>();
    public DbSet<WebFrage> WebFragen => Set<WebFrage>();
    public DbSet<WebArtikel> WebArtikel => Set<WebArtikel>();
    public DbSet<WebText> WebTexte => Set<WebText>();
    public DbSet<WebRecht> WebRecht => Set<WebRecht>();
    public DbSet<WebFoto> WebFotos => Set<WebFoto>();
    public DbSet<WebFotoPlatz> WebFotoPlaetze => Set<WebFotoPlatz>();
    public DbSet<WebAngabe> WebAngaben => Set<WebAngabe>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.AddEingangAusgang(); // Formulare auf dem Weg ins CRM
        b.Entity<Anfrage>().HasIndex(x => x.ErstelltAm);

        b.Entity<ObjektZugang>().HasIndex(x => new { x.ObjektId, x.Email }).IsUnique();
        b.Entity<ObjektZugang>().HasIndex(x => x.Email);
        b.Entity<ObjektZugang>().HasIndex(x => x.Sub);

        b.Entity<Bericht>().HasIndex(x => new { x.ObjektId, x.Nummer }).IsUnique();
        b.Entity<Bericht>().Property(x => x.InnenTemperatur).HasPrecision(4, 1);
        b.Entity<Bericht>().HasIndex(x => x.BesuchId).IsUnique();
        b.Entity<Bericht>().HasOne(x => x.Besuch).WithMany().HasForeignKey(x => x.BesuchId).OnDelete(DeleteBehavior.SetNull);
        b.Entity<BerichtFoto>().HasIndex(x => new { x.BerichtId, x.ClientId }).IsUnique();
        b.Entity<Zaehlerstand>().HasIndex(x => new { x.BerichtId, x.Art }).IsUnique();
        // Bestehende Zeilen gelten als geprüft bzw. veröffentlicht
        b.Entity<PruefPunkt>().Property(x => x.Geprueft).HasDefaultValue(true).HasSentinel(true);
        b.Entity<Hinweis>().Property(x => x.Veroeffentlicht).HasDefaultValue(true).HasSentinel(true);
        b.Entity<Hinweis>().HasIndex(x => new { x.ObjektId, x.ClientId }).IsUnique();
        b.Entity<Dokument>().Property(x => x.Veroeffentlicht).HasDefaultValue(true).HasSentinel(true);
        b.Entity<Zaehlerstand>().Property(x => x.Wert).HasPrecision(14, 2);
        b.Entity<Zaehlerstand>().Property(x => x.Veraenderung).HasPrecision(14, 2);
        b.Entity<Hinweis>().Property(x => x.AngebotBetrag).HasPrecision(10, 2);
        b.Entity<Hinweis>().HasIndex(x => new { x.ObjektId, x.Status });
        b.Entity<Besuch>().HasIndex(x => new { x.ObjektId, x.GeplantAm });
        b.Entity<WartungsTermin>().HasIndex(x => new { x.ObjektId, x.Datum });
        b.Entity<WartungsTermin>().HasOne(x => x.Anlage).WithMany().HasForeignKey(x => x.AnlageId).OnDelete(DeleteBehavior.SetNull);
        b.Entity<WartungsTermin>().HasOne(x => x.Dokument).WithMany().HasForeignKey(x => x.DokumentId).OnDelete(DeleteBehavior.SetNull);
        b.Entity<SchluesselEintrag>().HasIndex(x => new { x.ObjektId, x.Zeitpunkt });
        b.Entity<Einladung>().HasIndex(x => x.TokenHash).IsUnique();
        b.Entity<Einladung>().HasIndex(x => new { x.ObjektId, x.Email });
        b.Entity<Zugangsanfrage>().HasIndex(x => new { x.Status, x.ErstelltAm });
        b.Entity<Banner>().HasIndex(x => x.BildId);
        b.AddWebInhalte();
        b.Entity<ZugangsProtokoll>().HasIndex(x => x.Zeitpunkt);
    }
}
