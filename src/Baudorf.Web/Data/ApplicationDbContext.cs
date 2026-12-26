using Baudorf.Shared.Eingang;
using Baudorf.Web.Models.Entities;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Baudorf.Web.Data;

public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
    : IdentityDbContext<ApplicationUser>(options)
{
    public DbSet<Property> Properties => Set<Property>();
    public DbSet<PropertyMedia> PropertyMedia => Set<PropertyMedia>();
    public DbSet<Lead> Leads => Set<Lead>();
    public DbSet<BlogPost> BlogPosts => Set<BlogPost>();
    public DbSet<TeamMember> TeamMembers => Set<TeamMember>();
    public DbSet<TippgeberApplication> TippgeberApplications => Set<TippgeberApplication>();
    public DbSet<CareerApplication> CareerApplications => Set<CareerApplication>();
    public DbSet<Favorite> Favorites => Set<Favorite>();
    public DbSet<SiteSetting> SiteSettings => Set<SiteSetting>();
    public DbSet<HomeSection> HomeSections => Set<HomeSection>();
    public DbSet<HomeSectionItem> HomeSectionItems => Set<HomeSectionItem>();
    public DbSet<LoginEvent> LoginEvents => Set<LoginEvent>();
    public DbSet<PropertyView> PropertyViews => Set<PropertyView>();
    public DbSet<WhatsAppClick> WhatsAppClicks => Set<WhatsAppClick>();
    public DbSet<ConsentLog> ConsentLogs => Set<ConsentLog>();
    public DbSet<LegalPage> LegalPages => Set<LegalPage>();
    public DbSet<MediaAsset> MediaAssets => Set<MediaAsset>();
    public DbSet<WiderrufAntrag> WiderrufAntraege => Set<WiderrufAntrag>();
    public DbSet<Leistung> Leistungen => Set<Leistung>();
    public DbSet<Redirect> Redirects => Set<Redirect>();
    public DbSet<NotFoundHit> NotFoundHits => Set<NotFoundHit>();
    public DbSet<LookupOption> LookupOptions => Set<LookupOption>();
    public DbSet<SocialLink> SocialLinks => Set<SocialLink>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.AddEingangAusgang(); // Formulare auf dem Weg ins CRM

        builder.Entity<Redirect>().HasIndex(r => r.VonPfad).IsUnique();
        builder.Entity<NotFoundHit>().HasIndex(n => n.Pfad).IsUnique();
        builder.Entity<LookupOption>().HasIndex(l => new { l.Kategorie, l.Wert }).IsUnique();

        builder.Entity<Property>(e =>
        {
            // Soft-Delete: gelöschte Objekte global ausblenden (Startseite, Liste, Detail,
            // Sitemap, Admin-Liste). Der Papierkorb nutzt IgnoreQueryFilters().
            e.HasQueryFilter(p => !p.IstGeloescht);
            e.HasIndex(p => p.Slug).IsUnique();
            e.Property(p => p.Faktor).HasPrecision(9, 2);
            e.Property(p => p.RenditeProzent).HasPrecision(6, 2);
            e.Property(p => p.Kaufpreis).HasPrecision(18, 2);
            e.HasMany(p => p.Medien)
                .WithOne(m => m.Property!)
                .HasForeignKey(m => m.PropertyId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<BlogPost>().HasIndex(b => b.Slug).IsUnique();

        builder.Entity<SiteSetting>().HasIndex(s => s.Key).IsUnique();

        builder.Entity<LegalPage>().HasIndex(l => l.Slug).IsUnique();

        builder.Entity<Leistung>().HasIndex(l => l.Slug).IsUnique();

        builder.Entity<Lead>()
            .HasOne(l => l.Property)
            .WithMany(p => p.Leads)
            .HasForeignKey(l => l.PropertyId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.Entity<Favorite>(e =>
        {
            e.HasIndex(f => new { f.UserId, f.PropertyId }).IsUnique();
            e.HasOne(f => f.User)
                .WithMany(u => u.Favoriten)
                .HasForeignKey(f => f.UserId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(f => f.Property)
                .WithMany()
                .HasForeignKey(f => f.PropertyId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<HomeSection>(e =>
        {
            e.HasIndex(s => s.Key).IsUnique();
            e.HasMany(s => s.Items)
                .WithOne(i => i.HomeSection!)
                .HasForeignKey(i => i.HomeSectionId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // Aktivitäts-Logs: Nutzerbezug auf SetNull, damit Logs bei Nutzer-Löschung bleiben.
        builder.Entity<LoginEvent>()
            .HasOne(l => l.User).WithMany().HasForeignKey(l => l.UserId).OnDelete(DeleteBehavior.SetNull);

        builder.Entity<PropertyView>(e =>
        {
            e.HasIndex(v => v.CreatedAt);
            e.HasOne(v => v.User).WithMany().HasForeignKey(v => v.UserId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(v => v.Property).WithMany().HasForeignKey(v => v.PropertyId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<WhatsAppClick>(e =>
        {
            e.HasOne(w => w.User).WithMany().HasForeignKey(w => w.UserId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(w => w.Property).WithMany().HasForeignKey(w => w.PropertyId).OnDelete(DeleteBehavior.SetNull);
        });
    }

    // PostgreSQL (timestamptz) speichert nur UTC — Npgsql lehnt DateTimeOffset mit anderem
    // Offset ab. Werte aus Formularen oder der Server-Zeitzone werden daher zentral vor dem
    // Speichern nach UTC umgerechnet (gleicher Zeitpunkt, nur Offset 0).
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        NormalizeToUtc();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        NormalizeToUtc();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void NormalizeToUtc()
    {
        foreach (var entry in ChangeTracker.Entries())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified)) continue;
            foreach (var prop in entry.Properties)
            {
                if (prop.CurrentValue is DateTimeOffset dto && dto.Offset != TimeSpan.Zero)
                    prop.CurrentValue = dto.ToUniversalTime();
            }
        }
    }
}
