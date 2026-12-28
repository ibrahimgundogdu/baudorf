using Microsoft.EntityFrameworkCore;

namespace Baudorf.Crm.Data;

/// <summary>
/// Bildet die bestehende Datenbank baudorf-crm ab (Schemas ref/crm). Das Schema wird NICHT
/// von EF verwaltet (keine Migrationen) — Änderungen gehören in tools/crm-migration.
/// </summary>
public class CrmDbContext(DbContextOptions<CrmDbContext> options) : DbContext(options)
{
    public DbSet<Kontaktrolle> Kontaktrollen => Set<Kontaktrolle>();
    public DbSet<Merkmal> Merkmale => Set<Merkmal>();
    public DbSet<Quelle> Quellen => Set<Quelle>();
    public DbSet<Objektart> Objektarten => Set<Objektart>();
    public DbSet<Nutzungsart> Nutzungsarten => Set<Nutzungsart>();
    public DbSet<Objektstatus> Objektstatus => Set<Objektstatus>();
    public DbSet<Dealphase> Dealphasen => Set<Dealphase>();
    public DbSet<Absagegrund> Absagegruende => Set<Absagegrund>();
    public DbSet<Aktivitaetskategorie> Aktivitaetskategorien => Set<Aktivitaetskategorie>();

    public DbSet<Kontakt> Kontakte => Set<Kontakt>();
    public DbSet<Kommunikation> Kommunikation => Set<Kommunikation>();
    public DbSet<Adresse> Adressen => Set<Adresse>();
    public DbSet<KontaktRolle> KontaktRollen => Set<KontaktRolle>();
    public DbSet<KontaktMerkmal> KontaktMerkmale => Set<KontaktMerkmal>();
    public DbSet<KontaktBeziehung> KontaktBeziehungen => Set<KontaktBeziehung>();
    public DbSet<Suchprofil> Suchprofile => Set<Suchprofil>();
    public DbSet<Objekt> Objekte => Set<Objekt>();
    public DbSet<Energieausweis> Energieausweise => Set<Energieausweis>();
    public DbSet<ObjektKontakt> ObjektKontakte => Set<ObjektKontakt>();
    public DbSet<ObjektMerkmal> ObjektMerkmale => Set<ObjektMerkmal>();
    public DbSet<Deal> Deals => Set<Deal>();
    public DbSet<Aktivitaet> Aktivitaeten => Set<Aktivitaet>();
    public DbSet<Erinnerung> Erinnerungen => Set<Erinnerung>();
    public DbSet<Benutzer> Benutzer => Set<Benutzer>();
    public DbSet<AppGeraet> AppGeraete => Set<AppGeraet>();
    public DbSet<AppNachricht> AppNachrichten => Set<AppNachricht>();
    public DbSet<AppHinweis> AppHinweise => Set<AppHinweis>();
    public DbSet<AppTelefon> AppTelefone => Set<AppTelefon>();
    public DbSet<AppCode> AppCodes => Set<AppCode>();
    public DbSet<AppEreignis> AppEreignisse => Set<AppEreignis>();
    public DbSet<AppVersion> AppVersionen => Set<AppVersion>();
    public DbSet<AppEinstellung> AppEinstellungen => Set<AppEinstellung>();
    public DbSet<Datei> Dateien => Set<Datei>();
    public DbSet<Eingang> Eingaenge => Set<Eingang>();
    public DbSet<Verlauf> Verlauf => Set<Verlauf>();
    public DbSet<Protokoll> Protokoll => Set<Protokoll>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Kontaktrolle>().ToTable("Kontaktrolle", "ref");
        b.Entity<Merkmal>().ToTable("Merkmal", "ref");
        b.Entity<Quelle>().ToTable("Quelle", "ref");
        b.Entity<Objektart>().ToTable("Objektart", "ref");
        b.Entity<Nutzungsart>().ToTable("Nutzungsart", "ref");
        b.Entity<Objektstatus>().ToTable("Objektstatus", "ref");
        b.Entity<Dealphase>().ToTable("Dealphase", "ref");
        b.Entity<Absagegrund>().ToTable("Absagegrund", "ref");
        b.Entity<Aktivitaetskategorie>().ToTable("Aktivitaetskategorie", "ref");

        b.Entity<Kontakt>(e =>
        {
            e.ToTable("Kontakt", "crm");
            e.Property(x => x.Anzeigename).HasComputedColumnSql("generated", stored: true);
            e.HasOne(x => x.Firma).WithMany(x => x.Mitarbeiter).HasForeignKey(x => x.FirmaId);
            e.HasOne(x => x.Quelle).WithMany().HasForeignKey(x => x.QuelleId);
            e.Ignore(x => x.IstFirma);
        });
        b.Entity<Kommunikation>(e =>
        {
            e.ToTable("Kommunikation", "crm");
            e.HasOne<Kontakt>().WithMany(x => x.Kommunikation).HasForeignKey(x => x.KontaktId);
        });
        b.Entity<Adresse>(e =>
        {
            e.ToTable("Adresse", "crm");
            e.HasOne<Kontakt>().WithMany(x => x.Adressen).HasForeignKey(x => x.KontaktId);
        });
        b.Entity<KontaktRolle>(e =>
        {
            e.ToTable("KontaktRolle", "crm");
            e.HasKey(x => new { x.KontaktId, x.KontaktrolleId });
            e.HasOne<Kontakt>().WithMany(x => x.Rollen).HasForeignKey(x => x.KontaktId);
            e.HasOne(x => x.Rolle).WithMany().HasForeignKey(x => x.KontaktrolleId);
        });
        b.Entity<KontaktMerkmal>(e =>
        {
            e.ToTable("KontaktMerkmal", "crm");
            e.HasKey(x => new { x.KontaktId, x.MerkmalId });
            e.HasOne<Kontakt>().WithMany(x => x.Merkmale).HasForeignKey(x => x.KontaktId);
            e.HasOne(x => x.Merkmal).WithMany().HasForeignKey(x => x.MerkmalId);
        });
        b.Entity<KontaktBeziehung>(e =>
        {
            e.ToTable("KontaktBeziehung", "crm");
            e.HasOne(x => x.Kontakt).WithMany().HasForeignKey(x => x.KontaktId);
            e.HasOne(x => x.ZielKontakt).WithMany().HasForeignKey(x => x.ZielKontaktId);
        });

        b.Entity<Suchprofil>(e =>
        {
            e.ToTable("Suchprofil", "crm");
            e.HasOne(x => x.Kontakt).WithMany(x => x.Suchprofile).HasForeignKey(x => x.KontaktId);
        });
        b.Entity<SuchprofilMerkmal>(e =>
        {
            e.ToTable("SuchprofilMerkmal", "crm");
            e.HasKey(x => new { x.SuchprofilId, x.MerkmalId });
            e.HasOne<Suchprofil>().WithMany(x => x.Merkmale).HasForeignKey(x => x.SuchprofilId);
            e.HasOne(x => x.Merkmal).WithMany().HasForeignKey(x => x.MerkmalId);
        });
        b.Entity<SuchprofilObjektart>(e =>
        {
            e.ToTable("SuchprofilObjektart", "crm");
            e.HasKey(x => new { x.SuchprofilId, x.ObjektartId });
            e.HasOne<Suchprofil>().WithMany(x => x.Objektarten).HasForeignKey(x => x.SuchprofilId);
            e.HasOne(x => x.Objektart).WithMany().HasForeignKey(x => x.ObjektartId);
        });

        b.Entity<Objekt>(e =>
        {
            e.ToTable("Objekt", "crm");
            e.Property(x => x.FaktorIst).HasComputedColumnSql("generated", stored: true);
            e.Property(x => x.RenditeIstProzent).HasComputedColumnSql("generated", stored: true);
            e.HasOne(x => x.Objektart).WithMany().HasForeignKey(x => x.ObjektartId);
            e.HasOne(x => x.Nutzungsart).WithMany().HasForeignKey(x => x.NutzungsartId);
            e.HasOne(x => x.Objektstatus).WithMany().HasForeignKey(x => x.ObjektstatusId);
            e.HasOne(x => x.Energieausweis).WithOne().HasForeignKey<Energieausweis>(x => x.ObjektId);
            e.Ignore(x => x.Anzeigename);
            e.Ignore(x => x.Flaeche);
        });
        b.Entity<Energieausweis>(e =>
        {
            e.ToTable("Energieausweis", "crm");
            e.HasKey(x => x.ObjektId);
        });
        b.Entity<ObjektKontakt>(e =>
        {
            e.ToTable("ObjektKontakt", "crm");
            e.HasKey(x => new { x.ObjektId, x.KontaktId, x.Rolle });
            e.HasOne(x => x.Objekt).WithMany(x => x.Kontakte).HasForeignKey(x => x.ObjektId);
            e.HasOne(x => x.Kontakt).WithMany().HasForeignKey(x => x.KontaktId);
        });
        b.Entity<ObjektMerkmal>(e =>
        {
            e.ToTable("ObjektMerkmal", "crm");
            e.HasKey(x => new { x.ObjektId, x.MerkmalId });
            e.HasOne<Objekt>().WithMany(x => x.Merkmale).HasForeignKey(x => x.ObjektId);
            e.HasOne(x => x.Merkmal).WithMany().HasForeignKey(x => x.MerkmalId);
        });
        b.Entity<ObjektZielgruppe>(e =>
        {
            e.ToTable("ObjektZielgruppe", "crm");
            e.HasKey(x => new { x.ObjektId, x.KontaktrolleId });
            e.HasOne<Objekt>().WithMany(x => x.Zielgruppen).HasForeignKey(x => x.ObjektId);
            e.HasOne(x => x.Rolle).WithMany().HasForeignKey(x => x.KontaktrolleId);
        });

        b.Entity<Deal>(e =>
        {
            e.ToTable("Deal", "crm");
            e.HasOne(x => x.Kontakt).WithMany(x => x.Deals).HasForeignKey(x => x.KontaktId);
            e.HasOne(x => x.Objekt).WithMany(x => x.Deals).HasForeignKey(x => x.ObjektId);
            e.HasOne(x => x.Phase).WithMany().HasForeignKey(x => x.DealphaseId);
            e.HasOne(x => x.Absagegrund).WithMany().HasForeignKey(x => x.AbsagegrundId);
        });
        b.Entity<Aktivitaet>(e =>
        {
            e.ToTable("Aktivitaet", "crm");
            e.HasOne(x => x.Kategorie).WithMany().HasForeignKey(x => x.KategorieId);
            e.HasOne(x => x.Kontakt).WithMany().HasForeignKey(x => x.KontaktId);
            e.HasOne(x => x.Objekt).WithMany().HasForeignKey(x => x.ObjektId);
            e.HasOne(x => x.Deal).WithMany().HasForeignKey(x => x.DealId);
        });
        b.Entity<Erinnerung>(e =>
        {
            e.ToTable("Erinnerung", "crm");
            e.HasOne(x => x.Aktivitaet).WithMany(x => x.Erinnerungen).HasForeignKey(x => x.AktivitaetId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<Benutzer>().ToTable("Benutzer", "crm");
        b.Entity<AppGeraet>().ToTable("AppGeraet", "crm");
        b.Entity<AppTelefon>().ToTable("AppTelefon", "crm");
        b.Entity<AppCode>().ToTable("AppCode", "crm");
        b.Entity<AppEreignis>().ToTable("AppEreignis", "crm");
        b.Entity<AppVersion>().ToTable("AppVersion", "crm");
        b.Entity<AppEinstellung>(e =>
        {
            e.ToTable("AppEinstellung", "crm");
            e.Property(x => x.Id).ValueGeneratedNever();
        });
        b.Entity<AppHinweis>(e =>
        {
            e.ToTable("AppHinweis", "crm");
            e.Property(x => x.Daten).HasColumnType("jsonb");
        });
        b.Entity<AppNachricht>(e =>
        {
            e.ToTable("AppNachricht", "crm");
            e.Property(x => x.Daten).HasColumnType("jsonb");
            e.HasOne(x => x.Geraet).WithMany().HasForeignKey(x => x.GeraetId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<Datei>().ToTable("Datei", "crm");
        b.Entity<Verlauf>().ToTable("Verlauf", "crm");
        b.Entity<Protokoll>(e =>
        {
            e.ToTable("Protokoll", "crm");
            e.Property(x => x.Aenderungen).HasColumnType("jsonb");
            e.Ignore(x => x.Felder);
            e.Ignore(x => x.Spurlos);
        });
        b.Entity<Eingang>(e =>
        {
            e.ToTable("Eingang", "crm");
            e.Property(x => x.Felder).HasColumnType("jsonb");
            e.HasOne(x => x.Kontakt).WithMany().HasForeignKey(x => x.KontaktId);
            e.Ignore(x => x.FelderListe);
        });

        // Alle Zeitstempel im Schema sind "timestamp(0) without time zone" in deutscher Ortszeit.
        foreach (var p in b.Model.GetEntityTypes().SelectMany(t => t.GetProperties())
                     .Where(p => p.ClrType == typeof(DateTime) || p.ClrType == typeof(DateTime?)))
            p.SetColumnType("timestamp(0) without time zone");
    }
}
