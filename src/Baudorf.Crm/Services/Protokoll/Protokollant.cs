using System.Collections;
using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using Baudorf.Crm.Data;
using Baudorf.Crm.Services.Care;
using Baudorf.PropertyCare.Data;
using Baudorf.Web.Data;
using Baudorf.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using NpgsqlTypes;

namespace Baudorf.Crm.Services.Protokollierung;

/// <summary>Eine Änderung an einer Tabellenzeile, bereits dem Datensatz zugeordnet, zu dem sie gehört.</summary>
public sealed record Posten(string Entitaet, string Id, bool IstWurzel, EntityState Art, string? Bezeichnung, List<Feldwechsel> Felder);

/// <summary>
/// Übersetzt Änderungen aus allen drei Datenbanken in Protokollzeilen und schreibt sie in crm.Protokoll.
/// Läuft über den ProtokollInterceptor bei jedem SaveChanges und über <see cref="ProtokollExtensions"/> bei ExecuteUpdate/ExecuteDelete.
/// </summary>
public sealed partial class Protokollant(IHttpContextAccessor http, NpgsqlDataSource quelle, ILogger<Protokollant> logger)
{
    private const int MaxText = 4000;

    // --- Was nicht ins Protokoll gehört: das Protokoll selbst, Zähler, Statistik und der Versand der Formulare.
    //     Telefone und Versionen der App haben mit AppEreignis ihre eigene Liste (Seite "App und Telefone").
    private static readonly HashSet<string> OhneEntitaet =
        ["Protokoll", "Verlauf", "Benutzer", "LoginEvent", "PropertyView", "WhatsAppClick", "ConsentLog", "ZugangsProtokoll", "EingangAusgang", "WebFoto", "AppGeraet", "AppNachricht", "AppHinweis",
         "AppTelefon", "AppCode", "AppEreignis", "AppVersion", "AppEinstellung"];

    private static readonly HashSet<string> OhneFeld =
        ["ErstelltAm", "ErstelltVon", "GeaendertAm", "GeaendertVon", "CreatedAt", "UpdatedAt", "HochgeladenAm", "HochgeladenVon", "SendeAm", "GesendetAm",
         "AltQuelle", "AltId", "AltNr", "ClientId", "Schluessel", "Sub", "SerieId", "Pfad", "ContentType", "Treffer", "LetzterTreffer", "KontaktNeu", "EmpfangenAm",
         "ErinnertFuer", "GeloeschtAm", "Felder", "BerichtId", "PruefPunktId", "ZugangsanfrageId", "ThumbnailUrl", "AktivitaetId"];

    /// <summary>Kennwörter, Token und Schlüssel erscheinen nie im Protokoll.</summary>
    [GeneratedRegex("password|passwort|kennwort|token|secret|geheim|stamp|hash|apikey", RegexOptions.IgnoreCase)] private static partial Regex Geheim();
    [GeneratedRegex("<[^>]+>")] private static partial Regex Tags();
    [GeneratedRegex(@"[ \t]*\n\s*")] private static partial Regex Umbrueche();

    // --- Teile, die in der Ansicht ihres Datensatzes stehen: Typ → (Datensatz, Fremdschlüssel, Name des Teils)
    private static readonly Dictionary<(string, string), (string Eltern, string Fk, string Teil)> Teile = new()
    {
        [(Bereiche.Crm, "Kommunikation")] = ("Kontakt", "KontaktId", "Kontaktdaten"),
        [(Bereiche.Crm, "Adresse")] = ("Kontakt", "KontaktId", "Adresse"),
        [(Bereiche.Crm, "KontaktRolle")] = ("Kontakt", "KontaktId", "Rolle"),
        [(Bereiche.Crm, "KontaktMerkmal")] = ("Kontakt", "KontaktId", "Merkmal"),
        [(Bereiche.Crm, "KontaktBeziehung")] = ("Kontakt", "KontaktId", "Beziehung"),
        [(Bereiche.Crm, "SuchprofilMerkmal")] = ("Suchprofil", "SuchprofilId", "Merkmal"),
        [(Bereiche.Crm, "SuchprofilObjektart")] = ("Suchprofil", "SuchprofilId", "Objektart"),
        [(Bereiche.Crm, "Energieausweis")] = ("Objekt", "ObjektId", "Energieausweis"),
        [(Bereiche.Crm, "ObjektKontakt")] = ("Objekt", "ObjektId", "Kontakt"),
        [(Bereiche.Crm, "ObjektMerkmal")] = ("Objekt", "ObjektId", "Merkmal"),
        [(Bereiche.Crm, "ObjektZielgruppe")] = ("Objekt", "ObjektId", "Zielgruppe"),
        [(Bereiche.Crm, "Erinnerung")] = ("Aktivitaet", "AktivitaetId", "Erinnerung"),
        [(Bereiche.Web, "PropertyMedia")] = ("Property", "PropertyId", "Foto oder Datei"),
        [(Bereiche.Web, "HomeSectionItem")] = ("HomeSection", "HomeSectionId", "Eintrag"),
        [(Bereiche.Care, "BerichtAufgabe")] = ("Bericht", "BerichtId", "Aufgabe"),
        [(Bereiche.Care, "BerichtFoto")] = ("Bericht", "BerichtId", "Foto"),
        [(Bereiche.Care, "PruefPunkt")] = ("Bericht", "BerichtId", "Prüfpunkt"),
        [(Bereiche.Care, "Zaehlerstand")] = ("Bericht", "BerichtId", "Zählerstand"),
        [(Bereiche.Care, "ObjektZugang")] = ("Objekt", "ObjektId", "Kundenzugang"),
        [(Bereiche.Care, "Einladung")] = ("Objekt", "ObjektId", "Einladung"),
        [(Bereiche.Care, "Besuch")] = ("Objekt", "ObjektId", "Besuch"),
        [(Bereiche.Care, "Hinweis")] = ("Objekt", "ObjektId", "Hinweis"),
        [(Bereiche.Care, "SchluesselEintrag")] = ("Objekt", "ObjektId", "Schlüsselprotokoll"),
    };

    /// <summary>
    /// Wird so ein Datensatz endgültig gelöscht (Löschwunsch, Spam), bleibt nur, wer ihn wann gelöscht hat:
    /// Name und frühere Werte verschwinden auch aus dem Protokoll.
    /// </summary>
    private static readonly HashSet<string> Personen = ["Kontakt", "Suchprofil", "Eingang", "ApplicationUser", "Zugangsanfrage"];

    private static readonly string[] NamensFelder =
        ["Anzeigename", "AnzeigeName", "Titel", "TitelDe", "Bezeichnung", "FrageDe", "Name", "Label", "Raum", "Text", "Key", "Schluessel", "Slug", "VonPfad", "Dateiname", "FileName", "Alt", "Email", "Plattform", "Art"];

    public static string? BereichVon(DbContext? db) => db switch
    {
        CrmDbContext => Bereiche.Crm,
        ApplicationDbContext => Bereiche.Web,
        PcDbContext => Bereiche.Care,
        _ => null,
    };

    public static bool Relevant(EntityEntry e) => !OhneEntitaet.Contains(e.Metadata.ClrType.Name);

    // ------------------------------------------------------------------ Änderungen lesen

    /// <summary>Vor dem Speichern (geändert, gelöscht) oder danach (angelegt, dann stehen die Nummern fest).</summary>
    public static Task<Posten?> LesenAsync(DbContext db, EntityEntry e, EntityState art, CancellationToken ct) =>
        LesenAsync(db, e.Metadata, art, art == EntityState.Added ? null : e.OriginalValues, art == EntityState.Deleted ? null : e.CurrentValues, ct);

    public static async Task<Posten?> LesenAsync(DbContext db, IEntityType et, EntityState art, PropertyValues? vorher, PropertyValues? nachher, CancellationToken ct)
    {
        var typ = et.ClrType.Name;
        var bereich = BereichVon(db)!;
        var werte = nachher ?? vorher!;
        var teil = Teile.TryGetValue((bereich, typ), out var t);

        List<Feldwechsel> felder;
        if (!teil) felder = await FelderAsync(db, et, art, vorher, nachher, null, ct);
        else if (art != EntityState.Modified && typ is "Energieausweis") felder = await FelderAsync(db, et, art, vorher, nachher, t.Teil, ct);
        else if (art == EntityState.Added) felder = [new(TeilName(typ, t.Teil, werte), null, await KurztextAsync(db, typ, werte, ct))];
        else if (art == EntityState.Deleted) felder = [new(TeilName(typ, t.Teil, werte), await KurztextAsync(db, typ, werte, ct), null)];
        else if (typ is "Kommunikation" or "Adresse")
        {
            var (alt, neu) = (await KurztextAsync(db, typ, vorher!, ct), await KurztextAsync(db, typ, werte, ct));
            felder = alt == neu ? [] : [new(TeilName(typ, t.Teil, werte), alt, neu)];
        }
        else felder = await FelderAsync(db, et, art, vorher, nachher, typ is "Energieausweis" ? t.Teil : $"{t.Teil}|{await KurztextAsync(db, typ, werte, ct)}", ct);

        if (art == EntityState.Modified && felder.Count == 0) return null;
        if (!teil) return new(typ, Schluessel(et, werte), true, art,
            typ == nameof(Deal) ? await VerweisAsync(db, db.Model.FindEntityType(typeof(Data.Objekt))!, werte["ObjektId"], ct) : Name(werte), felder);

        // Zum Datensatz hinauf, höchstens zwei Stufen
        var (eltern, id) = (t.Eltern, werte[t.Fk]);
        if (Teile.TryGetValue((bereich, eltern), out var oben) && await ZeileAsync(db, eltern, id, ct) is { } zeile) (eltern, id) = (oben.Eltern, zeile[oben.Fk]);
        return id is null ? null : new(eltern, Text(id)!, false, art, null, felder);
    }

    private static async Task<List<Feldwechsel>> FelderAsync(DbContext db, IEntityType et, EntityState art, PropertyValues? vorher, PropertyValues? nachher, string? vorsatz, CancellationToken ct)
    {
        var liste = new List<Feldwechsel>();
        var (typ, werte) = (et.ClrType.Name, (nachher ?? vorher)!);
        foreach (var m in et.GetProperties())
        {
            if (m.IsPrimaryKey() || m.IsShadowProperty() || m.ValueGenerated == ValueGenerated.OnAddOrUpdate || OhneFeld.Contains(m.Name) || m.ClrType == typeof(byte[])) continue;
            object? a = vorher?[m], n = nachher?[m];
            if (art == EntityState.Modified && m.GetValueComparer().Equals(a, n)) continue;
            // Schalter, die beim Anlegen einfach aus sind, sagen nichts
            if (art != EntityState.Modified && (a ?? n) is null or false or "" or "[]") continue;

            string? alt, neu;
            var name = m.Name;
            if (Geheim().IsMatch(name) || (typ == "SiteSetting" && name == "Value" && Geheim().IsMatch(werte.GetValue<string>("Key"))))
                (alt, neu) = (a is null ? null : "•••", n is null ? null : "•••");
            else if (m.GetContainingForeignKeys().FirstOrDefault(f => f.Properties.Count == 1) is { } fk)
            {
                (alt, neu) = (await VerweisAsync(db, fk.PrincipalEntityType, a, ct), await VerweisAsync(db, fk.PrincipalEntityType, n, ct));
                if (name.EndsWith("Id")) name = name[..^2];
            }
            else (alt, neu) = (Text(a), Text(n));

            if (alt == neu && !(alt == "•••"))
            {
                if (art != EntityState.Modified || a is not string || n is not string || Tags().Replace((string)a, "") == (string)a && Tags().Replace((string)n, "") == (string)n) continue;
                (alt, neu) = (null, "Formatierung geändert"); // gleicher Text, andere Auszeichnung
            }
            // Einstellungen: der Schlüssel ist der Name des Feldes
            if (typ == "SiteSetting" && name == "Value") name = werte.GetValue<string>("Key");
            else if (typ == "WebAngabe" && name == "Wert") name = werte.GetValue<string>("Schluessel");
            liste.Add(new(vorsatz is null ? name : $"{vorsatz}|{name}", alt, neu));
        }
        return liste;
    }

    private static string TeilName(string typ, string teil, PropertyValues w) => typ switch
    {
        "Kommunikation" => w.GetValue<string>("Kanal"),
        "ObjektKontakt" => w.GetValue<string>("Rolle"),
        _ => teil,
    };

    private static async Task<string?> KurztextAsync(DbContext db, string typ, PropertyValues w, CancellationToken ct)
    {
        string? S(string feld) => Text(w[feld]);
        switch (typ)
        {
            case "Kommunikation": return S("Wert");
            case "Adresse": return Verbinden(S("Strasse"), $"{S("Plz")} {S("Ort")}", S("Land") is "Deutschland" ? null : S("Land"));
            case "Erinnerung": return Vorlauf(w.GetValue<int>("MinutenVorher"));
            case "Energieausweis": return Verbinden(S("Ausweisart"), S("Effizienzklasse"), S("Energiekennwert")) ?? "Angelegt";
            case "Besuch": return S("GeplantAm");
            case "SchluesselEintrag": return Verbinden(S("Anlass"), S("SchluesselName"), S("Person"));
            case "Zaehlerstand": return Verbinden(S("Art"), S("Wert"));
            case "KontaktBeziehung": return Verbinden(S("Beziehungsart"), await VerweisAsync(db, db.Model.FindEntityType(typeof(Kontakt))!, w["ZielKontaktId"], ct));
        }
        // Reine Verknüpfung: Name der anderen Seite
        var anderer = Typ(w).GetForeignKeys().FirstOrDefault(f => f.Properties.Count == 1 && f.Properties[0].Name != Teile.GetValueOrDefault((BereichVon(db)!, typ)).Fk);
        if (Typ(w).FindPrimaryKey()!.Properties.Count > 1 && anderer is not null) return await VerweisAsync(db, anderer.PrincipalEntityType, w[anderer.Properties[0]], ct);
        return Name(w) ?? (Typ(w).FindProperty("Url") is { } u ? Path.GetFileName(Text(w[u])) : null) ?? "";
    }

    public static string Vorlauf(int minuten) => minuten switch
    {
        0 => "Zum Beginn",
        1440 => "1 Tag vorher",
        _ when minuten % 1440 == 0 => $"{minuten / 1440} Tage vorher",
        _ when minuten % 60 == 0 => $"{minuten / 60} Std. vorher",
        _ => $"{minuten} Min. vorher",
    };

    private static string? Verbinden(params string?[] teile) =>
        string.Join(", ", teile.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!.Trim())) is { Length: > 0 } s ? s : null;

    /// <summary>Name statt Nummer, zum Beispiel "Besichtigung" für DealphaseId = 3.</summary>
    private static async Task<string?> VerweisAsync(DbContext db, IEntityType typ, object? id, CancellationToken ct)
    {
        if (id is null) return null;
        return await ZeileAsync(db, typ.ClrType.Name, id, ct) is { } z && Name(z) is { } name ? name : typ.ClrType == typeof(WebFoto) ? "Foto " + Text(id)![..8] : "#" + Text(id);
    }

    /// <summary>Zeile zum Schlüssel, zuerst aus dem Speicher. Hängt nichts an den Kontext an.</summary>
    public static async Task<PropertyValues?> ZeileAsync(DbContext db, string typ, object? id, CancellationToken ct)
    {
        // Bei Kundenkonten darf das CRM auf dem Server nur einzelne Spalten lesen (deploy/crm-web-zugang.sh)
        if (id is null || typ == nameof(ApplicationUser) || db.Model.GetEntityTypes().FirstOrDefault(t => t.ClrType.Name == typ) is not { } et) return null;
        var key = et.FindPrimaryKey()!.Properties;
        if (key.Count != 1) return null;
        var da = db.ChangeTracker.Entries().FirstOrDefault(x => x.Metadata == et && Equals(x.CurrentValues[key[0]], id));
        if (da is not null) return da.State == EntityState.Deleted ? da.OriginalValues : da.CurrentValues;
        var leer = db.Entry(Activator.CreateInstance(et.ClrType)!);
        leer.Property(key[0].Name).CurrentValue = id;
        return await leer.GetDatabaseValuesAsync(ct);
    }

    public static string Schluessel(IEntityType typ, PropertyValues w) => string.Join(',', typ.FindPrimaryKey()!.Properties.Select(p => Text(w[p])));

    private static IEntityType Typ(PropertyValues w) => (IEntityType)w.StructuralType;

    public static string? Name(PropertyValues w)
    {
        if (Typ(w).ClrType == typeof(Kontakt) && Text(w["Anzeigename"]) is null)
            return Text(w["Firmenname"]) ?? Verbinden($"{w["Vorname"]} {w["Nachname"]}");
        if (Typ(w).ClrType == typeof(Bericht)) return "Bericht Nr. " + w["Nummer"];
        foreach (var n in NamensFelder)
            if (Typ(w).FindProperty(n) is { } p && Text(w[p]) is { } s) return s.Length > 300 ? s[..299] + "…" : s;
        return null;
    }

    /// <summary>Lesbarer Wert, immer deutsch gespeichert. HTML wird zu Text, Zeiten zu deutscher Ortszeit.</summary>
    public static string? Text(object? v)
    {
        var s = v switch
        {
            null => null,
            string x => x.Contains('<') ? System.Net.WebUtility.HtmlDecode(Tags().Replace(x.Replace("</p>", "\n").Replace("<br>", "\n").Replace("</li>", "\n"), "")) : x,
            bool b => b ? "Ja" : "Nein",
            Guid g => "Foto " + g.ToString("N")[..8],
            Enum e => Feldnamen.Wert(e),
            decimal d => d.ToString("#,##0.##", Fmt.De),
            DateOnly d => Fmt.Datum(d),
            DateTime d => Fmt.DatumZeit(d.Kind == DateTimeKind.Utc ? Ortszeit.Lokal(d) : d),
            DateTimeOffset d => Fmt.DatumZeit(Ortszeit.Lokal(d.UtcDateTime)),
            string[] l => string.Join(", ", l),
            IEnumerable l and not string => string.Join(", ", l.Cast<object?>()),
            IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
            _ => v.ToString(),
        };
        s = s is null ? null : Umbrueche().Replace(s, "\n").Trim();
        return string.IsNullOrEmpty(s) ? null : s.Length > MaxText ? s[..(MaxText - 1)] + "…" : s;
    }

    // ------------------------------------------------------------------ Schreiben

    /// <summary>Fasst zusammen, was zu einem Datensatz gehört: eine Speicherung = eine Zeile.</summary>
    public async Task<List<Protokoll>> ZeilenAsync(DbContext db, IEnumerable<Posten> posten, CancellationToken ct, bool spurlos = false)
    {
        var wer = Herkunft.Aus(http.HttpContext);
        var jetzt = Zeit.Jetzt;
        var bereich = BereichVon(db)!;
        var zeilen = new List<Protokoll>();
        foreach (var g in posten.GroupBy(p => (p.Entitaet, p.Id)))
        {
            var wurzel = g.FirstOrDefault(p => p.IstWurzel);
            var vorgang = wurzel?.Art switch { EntityState.Added => Vorgaenge.Angelegt, EntityState.Deleted => Vorgaenge.Geloescht, _ => Vorgaenge.Geaendert };
            var felder = Verrechnen(g.SelectMany(p => p.Felder));
            if (vorgang == Vorgaenge.Geaendert && felder.Count == 0) continue;

            var name = wurzel?.Bezeichnung;
            if (vorgang == Vorgaenge.Geloescht)
            {
                if (spurlos || Personen.Contains(g.Key.Entitaet)) (name, felder) = (null, []);
                else if (bereich == Bereiche.Care) felder = [];
            }
            else if (db.Model.GetEntityTypes().FirstOrDefault(t => t.ClrType.Name == g.Key.Entitaet) is { } et && Kennung(et, g.Key.Id) is { } id)
                name = await ZeileAsync(db, g.Key.Entitaet, id, ct) is not { } z ? name
                    // Suchprofile heißen im Altbestand fast alle gleich, erkennbar ist nur, wer sucht
                    : g.Key.Entitaet == nameof(Suchprofil) ? await VerweisAsync(db, db.Model.FindEntityType(typeof(Kontakt))!, z["KontaktId"], ct) : Name(z) ?? name;

            zeilen.Add(new()
            {
                Spurlos = vorgang == Vorgaenge.Geloescht && (spurlos || Personen.Contains(g.Key.Entitaet)),
                Zeitpunkt = jetzt, Bereich = bereich, Entitaet = g.Key.Entitaet, EntitaetId = g.Key.Id, Vorgang = vorgang, Bezeichnung = name,
                Benutzer = wer.Benutzer, BenutzerId = wer.BenutzerId, Quelle = wer.Quelle, Geraet = wer.Geraet, Ip = wer.Ip,
                Aenderungen = JsonSerializer.Serialize(felder, Json),
            });
        }
        return zeilen;
    }

    private static readonly JsonSerializerOptions Json = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static object? Kennung(IEntityType typ, string id)
    {
        var key = typ.FindPrimaryKey()!.Properties;
        if (key.Count != 1) return null;
        var t = key[0].ClrType;
        return t == typeof(int) ? int.TryParse(id, out var i) ? i : null : t == typeof(long) ? long.TryParse(id, out var l) ? l : null
            : t == typeof(Guid) ? Guid.TryParse(id, out var g) ? g : null : t == typeof(string) ? id : null;
    }

    /// <summary>Formulare löschen Telefonnummern, Rollen usw. und legen sie neu an. Gleiches hebt sich auf, Rest wird zu "alt → neu".</summary>
    private static List<Feldwechsel> Verrechnen(IEnumerable<Feldwechsel> alle)
    {
        var liste = new List<Feldwechsel>();
        foreach (var g in alle.GroupBy(f => f.Feld))
        {
            var weg = g.Where(f => f.Neu is null && f.Alt is not null).Select(f => f.Alt!).ToList();
            var neu = g.Where(f => f.Alt is null && f.Neu is not null).Select(f => f.Neu!).ToList();
            liste.AddRange(g.Where(f => f.Alt is not null && f.Neu is not null));
            foreach (var x in weg.ToList()) if (neu.Remove(x)) weg.Remove(x);
            for (var i = 0; i < Math.Max(weg.Count, neu.Count); i++) liste.Add(new(g.Key, weg.ElementAtOrDefault(i), neu.ElementAtOrDefault(i)));
        }
        return liste;
    }

    /// <summary>Im CRM selbst in derselben Transaktion wie die Änderung, bei den Websites über eine eigene Verbindung.</summary>
    public async Task SchreibenAsync(DbContext db, List<Protokoll> zeilen, CancellationToken ct)
    {
        if (zeilen.Count == 0) return;
        if (db is CrmDbContext)
        {
            await db.Database.OpenConnectionAsync(ct);
            try { await EinfuegenAsync((NpgsqlConnection)db.Database.GetDbConnection(), (NpgsqlTransaction?)db.Database.CurrentTransaction?.GetDbTransaction(), zeilen, ct); }
            finally { await db.Database.CloseConnectionAsync(); }
            return;
        }
        // Die Änderung auf der Website ist schon gespeichert. Ein Fehler hier darf sie nicht mehr als gescheitert melden.
        try
        {
            await using var c = await quelle.OpenConnectionAsync(CancellationToken.None);
            await using var tx = await c.BeginTransactionAsync(CancellationToken.None);
            await EinfuegenAsync(c, tx, zeilen, CancellationToken.None);
            await tx.CommitAsync(CancellationToken.None);
        }
        catch (Exception e) { logger.LogError(e, "Protokoll für {Bereich} nicht geschrieben.", BereichVon(db)); }
    }

    private static async Task EinfuegenAsync(NpgsqlConnection c, NpgsqlTransaction? tx, List<Protokoll> zeilen, CancellationToken ct)
    {
        foreach (var z in zeilen)
        {
            if (z.Spurlos)
            {
                await using var leeren = new NpgsqlCommand("""UPDATE crm."Protokoll" SET "Bezeichnung" = NULL, "Aenderungen" = '[]' WHERE "Bereich" = $1 AND "Entitaet" = $2 AND "EntitaetId" = $3""", c, tx);
                foreach (var v in new[] { z.Bereich, z.Entitaet, z.EntitaetId }) leeren.Parameters.AddWithValue(v);
                await leeren.ExecuteNonQueryAsync(ct);
            }
            await using var cmd = new NpgsqlCommand("""
                INSERT INTO crm."Protokoll" ("Zeitpunkt", "Bereich", "Entitaet", "EntitaetId", "Vorgang", "Bezeichnung", "Benutzer", "BenutzerId", "Quelle", "Geraet", "Ip", "Aenderungen")
                VALUES ($1, $2, $3, $4, $5, $6, $7, $8, $9, $10, $11, $12)
                """, c, tx);
            cmd.Parameters.Add(new() { Value = z.Zeitpunkt, NpgsqlDbType = NpgsqlDbType.Timestamp });
            foreach (var (v, max) in new (string?, int)[] { (z.Bereich, 10), (z.Entitaet, 60), (z.EntitaetId, 80), (z.Vorgang, 10), (z.Bezeichnung, 300), (z.Benutzer, 200), (z.BenutzerId, 80), (z.Quelle, 60), (z.Geraet, 120), (z.Ip, 45) })
                cmd.Parameters.Add(new() { Value = v is null ? DBNull.Value : v.Length > max ? v[..max] : v, NpgsqlDbType = NpgsqlDbType.Varchar });
            cmd.Parameters.Add(new() { Value = z.Aenderungen.Replace("\\u0000", ""), NpgsqlDbType = NpgsqlDbType.Jsonb });
            await cmd.ExecuteNonQueryAsync(ct);
        }
    }

    /// <summary>
    /// Kundenkonten von Hand: das CRM darf dort nur einzelne Spalten lesen, und gelöscht wird über eine Datenbankfunktion.
    /// Ohne Felder = gelöscht.
    /// </summary>
    public async Task KundenkontoAsync(DbContext db, string id, string? name, params Feldwechsel[] felder) =>
        await SchreibenAsync(db, await ZeilenAsync(db,
            [new(nameof(ApplicationUser), id, true, felder.Length == 0 ? EntityState.Deleted : EntityState.Modified, name, [.. felder])], CancellationToken.None), CancellationToken.None);
}
