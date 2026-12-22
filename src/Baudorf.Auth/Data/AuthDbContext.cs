using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Baudorf.Auth.Data;

public class AuthDbContext(DbContextOptions<AuthDbContext> options)
    : IdentityDbContext<BaudorfUser, IdentityRole, string>(options)
{
    public DbSet<UserAppRole> UserAppRoles => Set<UserAppRole>();
    public DbSet<LoginEvent> LoginEvents => Set<LoginEvent>();
    public DbSet<EmailLoginCode> EmailLoginCodes => Set<EmailLoginCode>();
    public DbSet<UserSession> UserSessions => Set<UserSession>();
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        // OpenIddict-Tabellen (Applications, Authorizations, Scopes, Tokens).
        builder.UseOpenIddict();

        builder.Entity<UserAppRole>(e =>
        {
            e.HasIndex(x => new { x.UserId, x.ClientId, x.Rolle }).IsUnique();
            e.HasOne(x => x.User).WithMany(u => u.AppRollen).HasForeignKey(x => x.UserId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<LoginEvent>(e =>
        {
            e.HasIndex(x => x.UserId);
            e.HasIndex(x => x.Zeitpunkt);
        });

        builder.Entity<EmailLoginCode>(e =>
        {
            e.HasIndex(x => new { x.Email, x.CreatedAt });
            e.HasIndex(x => x.ExpiresAt);
        });

        builder.Entity<UserSession>(e =>
        {
            e.HasIndex(x => x.UserId);
            e.HasIndex(x => x.ExpiresAt);
        });

        builder.Entity<AuditEvent>(e =>
        {
            e.HasIndex(x => x.Zeitpunkt);
            e.HasIndex(x => x.TargetUserId);
        });
    }
}
