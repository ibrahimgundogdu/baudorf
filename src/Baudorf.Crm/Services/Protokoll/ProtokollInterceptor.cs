using System.Data.Common;
using System.Runtime.CompilerServices;
using Baudorf.Crm.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;

namespace Baudorf.Crm.Services.Protokollierung;

/// <summary>
/// Hängt an allen Datenbanken des CRM. Im CRM selbst stehen Änderung und Protokoll in einer Transaktion:
/// ohne Protokoll wird nichts gespeichert. Bei baudorf.de und Property Care (andere Datenbanken) wird direkt danach geschrieben.
/// </summary>
public sealed class ProtokollInterceptor(Protokollant protokoll, ILogger<ProtokollInterceptor> logger) : SaveChangesInterceptor, IDbTransactionInterceptor
{
    private sealed class Stand
    {
        public List<Posten> Vorher = [];
        public List<EntityEntry> Neu = [];
        public IDbContextTransaction? Eigene;
        public List<Protokoll> NachCommit = [];
    }

    private readonly ConditionalWeakTable<DbContext, Stand> _stand = [];

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData e, InterceptionResult<int> result, CancellationToken ct = default)
    {
        if (e.Context is not { } db || Protokollant.BereichVon(db) is null) return result;
        var s = _stand.GetOrCreateValue(db);
        (s.Vorher, s.Neu) = ([], []);
        db.ChangeTracker.DetectChanges();
        foreach (var x in db.ChangeTracker.Entries().Where(x => x.State is EntityState.Added or EntityState.Modified or EntityState.Deleted && Protokollant.Relevant(x)).ToList())
        {
            if (x.State == EntityState.Added) s.Neu.Add(x);
            else if (await Protokollant.LesenAsync(db, x, x.State, ct) is { } p) s.Vorher.Add(p);
        }
        if (db is CrmDbContext && s.Vorher.Count + s.Neu.Count > 0 && db.Database.CurrentTransaction is null)
            s.Eigene = await db.Database.BeginTransactionAsync(ct);
        return result;
    }

    public override async ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData e, int result, CancellationToken ct = default)
    {
        if (e.Context is not { } db || !_stand.TryGetValue(db, out var s) || s.Vorher.Count + s.Neu.Count == 0) return result;
        var (vorher, neu) = (s.Vorher, s.Neu);
        (s.Vorher, s.Neu) = ([], []);
        try
        {
            foreach (var x in neu)
                if (await Protokollant.LesenAsync(db, x, EntityState.Added, ct) is { } p) vorher.Add(p);
            var zeilen = await protokoll.ZeilenAsync(db, vorher, ct);
            if (db is not CrmDbContext && db.Database.CurrentTransaction is not null) s.NachCommit.AddRange(zeilen);
            else await protokoll.SchreibenAsync(db, zeilen, ct);
            if (s.Eigene is not null) await s.Eigene.CommitAsync(ct);
        }
        // Die Änderung auf der Website ist schon gespeichert, daran ändert ein Fehler hier nichts mehr.
        catch (Exception ex) when (db is not CrmDbContext) { logger.LogError(ex, "Protokoll für {Bereich} nicht geschrieben.", Protokollant.BereichVon(db)); }
        finally { await EndeAsync(s); }
        return result;
    }

    public override Task SaveChangesFailedAsync(DbContextErrorEventData e, CancellationToken ct = default) => AbbruchAsync(e.Context);
    public override Task SaveChangesCanceledAsync(DbContextEventData e, CancellationToken ct = default) => AbbruchAsync(e.Context);

    // Im CRM wird nur asynchron gespeichert. Ein vergessenes SaveChanges() soll auffallen, statt am Protokoll vorbeizugehen.
    public override InterceptionResult<int> SavingChanges(DbContextEventData e, InterceptionResult<int> result) =>
        throw new InvalidOperationException("Bitte SaveChangesAsync verwenden, sonst fehlt das Protokoll.");

    private async Task AbbruchAsync(DbContext? db)
    {
        if (db is null || !_stand.TryGetValue(db, out var s)) return;
        (s.Vorher, s.Neu) = ([], []);
        await EndeAsync(s);
    }

    private static async Task EndeAsync(Stand s)
    {
        if (s.Eigene is not { } tx) return;
        s.Eigene = null;
        await tx.DisposeAsync(); // ohne Commit: alles zurück
    }

    // --- Eigene Transaktion einer Website-Datenbank: erst nach dem Commit protokollieren
    public async Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData e, CancellationToken ct = default)
    {
        if (e.Context is not { } db || !_stand.TryGetValue(db, out var s) || s.NachCommit.Count == 0) return;
        var zeilen = s.NachCommit;
        s.NachCommit = [];
        await protokoll.SchreibenAsync(db, zeilen, ct);
    }

    public Task TransactionRolledBackAsync(DbTransaction transaction, TransactionEndEventData e, CancellationToken ct = default)
    {
        if (e.Context is { } db && _stand.TryGetValue(db, out var s)) s.NachCommit = [];
        return Task.CompletedTask;
    }
}

public static class ProtokollExtensions
{
    /// <summary>Gespeicherte Werte eines Datensatzes nach Name und Nummer, ohne ihn zu laden.</summary>
    public static async Task<PropertyValues?> ProtokollZeileAsync(this DbContext db, string entitaet, string id) =>
        db.Model.GetEntityTypes().FirstOrDefault(t => t.ClrType.Name == entitaet) is { } t && Protokollant.Kennung(t, id) is { } key
            ? await Protokollant.ZeileAsync(db, entitaet, key, CancellationToken.None) : null;

    /// <summary>
    /// ExecuteUpdate und ExecuteDelete gehen an EF vorbei. Hiermit werden die betroffenen Zeilen vorher und nachher
    /// gelesen und verglichen: <c>await db.X.Where(…).ProtokolliertAsync(db, q => q.ExecuteUpdateAsync(…))</c>.
    /// </summary>
    public static async Task<int> ProtokolliertAsync<T>(this IQueryable<T> auswahl, DbContext db, Func<IQueryable<T>, Task<int>> tun, CancellationToken ct = default, bool spurlos = false) where T : class
    {
        var protokoll = db.GetService<Protokollant>();
        IDbContextTransaction? eigene = db is CrmDbContext && db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(ct) : null;
        try
        {
            var et = db.Model.FindEntityType(typeof(T))!;
            var vorher = new List<(EntityEntry Zeile, PropertyValues Werte, Posten? Geloescht)>();
            foreach (var x in await auswahl.AsNoTracking().ToListAsync(ct))
            {
                var e = db.Entry(x);
                var werte = e.CurrentValues.Clone();
                // Als Löschung schon jetzt lesen, danach fehlen die Namen
                vorher.Add((e, werte, await Protokollant.LesenAsync(db, et, EntityState.Deleted, werte, null, ct)));
            }
            var n = await tun(auswahl);
            var posten = new List<Posten>();
            if (n > 0)
                foreach (var (zeile, werte, geloescht) in vorher)
                {
                    var p = await zeile.GetDatabaseValuesAsync(ct) is { } nachher ? await Protokollant.LesenAsync(db, et, EntityState.Modified, werte, nachher, ct) : geloescht;
                    if (p is not null) posten.Add(p);
                }
            await protokoll.SchreibenAsync(db, await protokoll.ZeilenAsync(db, posten, ct, spurlos), ct);
            if (eigene is not null) await eigene.CommitAsync(ct);
            return n;
        }
        finally { if (eigene is not null) await eigene.DisposeAsync(); }
    }
}
