using System.Security.Claims;
using Baudorf.Crm.Data;
using Baudorf.Crm.Services.Care;
using Baudorf.Crm.Services.Protokollierung;
using Baudorf.Crm.Services.Web;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace Baudorf.Crm.Services;

public static class ChronikArten
{
    public const string Notiz = "notiz", Telefonat = "telefonat", Termin = "termin", Aufgabe = "aufgabe", Aenderung = "aenderung", Anfrage = "anfrage";
    /// <summary>Reiter der Seite. Anfragen von den Websites stehen bei den Notizen.</summary>
    public static readonly (string Wert, string Name)[] Reiter =
        [("", "Alle"), (Notiz, "Notizen"), (Telefonat, "Telefonate"), (Termin, "Termine"), (Aufgabe, "Aufgaben"), (Aenderung, "Änderungen")];

    public static string Name(string art) => art switch { Telefonat => "Telefonat", Termin => "Termin", Aufgabe => "Aufgabe", Aenderung => "Änderung", Anfrage => "Anfrage", _ => "Notiz" };
    public static string Ton(string art) => art switch { Telefonat => "violet", Termin => "blue", Aufgabe => "amber", Aenderung => "gray", Anfrage => "green", _ => "gold" };
    public static string Icon(string art) => art switch { Telefonat => "i-phone", Termin => "i-calendar", Aufgabe => "i-check-square", Aenderung => "i-edit", Anfrage => "i-mail", _ => "i-note" };
}

/// <summary>Eine Zeile aus der Datenbank: Aktivität (a), Protokoll (p) oder alter Verlauf von vor dem Protokoll (v).</summary>
public sealed class ChronikZeile
{
    public string Herkunft { get; set; } = "";
    public long Id { get; set; }
    public string Art { get; set; } = "";
    public DateTime? Zeit { get; set; }
    public string? Wer { get; set; }
    public string? Titel { get; set; }
    public string? Text { get; set; }
    public string? Kategorie { get; set; }
    public bool Erledigt { get; set; }
    public DateTime? Faellig { get; set; }
    public int? KontaktId { get; set; }
    public string? KontaktName { get; set; }
    public int? ObjektId { get; set; }
    public string? ObjektName { get; set; }
    public string? Bereich { get; set; }
    public string? Entitaet { get; set; }
    public string? EntitaetId { get; set; }
    public string? Vorgang { get; set; }
    public string? Aenderungen { get; set; }

    public string Schluessel => Herkunft + Id;
    public string Uhr => Zeit is { } z && z.TimeOfDay != TimeSpan.Zero ? CareFmt.Uhr(z) : "";
    public DateOnly? Tag => Zeit is { } z ? DateOnly.FromDateTime(z) : null;
}

/// <summary>KontaktId und ObjektId: Einträge dazu und Änderungen an diesem Datensatz.</summary>
public sealed record ChronikFilter(string Art, string? Person, DateOnly? Von, DateOnly? Bis, string? Q, int? KontaktId = null, int? ObjektId = null);

/// <summary>
/// Alles, was im CRM geschehen ist, nach Tagen: Notizen, Telefonate, vergangene Termine, Aufgaben und Änderungen.
/// Aufgaben stehen dort, wo sie erledigt wurden, sonst wo sie angelegt wurden. Künftige Termine zeigt der Kalender.
/// </summary>
public class ChronikService(CrmDbContext db, CareStatus care, WebStatus web, KalenderService kalender)
{
    public const int ProSeite = 60;

    public async Task<(List<ChronikZeile> Zeilen, bool Mehr)> LadenAsync(ChronikFilter f, int seite, ClaimsPrincipal user, int? kontaktId = null, int proSeite = ProSeite)
    {
        var zeilen = await Abfrage(f, user, kontaktId, null, proSeite + 1, (seite - 1) * proSeite).ToListAsync();
        var mehr = zeilen.Count > proSeite;
        return (mehr ? zeilen[..proSeite] : zeilen, mehr);
    }

    public Task<int> ZaehlenAsync(ChronikFilter f, ClaimsPrincipal user) => Abfrage(f, user, null, null, int.MaxValue, 0).CountAsync();

    /// <summary>Ein Eintrag nach seinem Schlüssel, zum Beispiel "a12" oder "p345". Dieselben Rechte wie in der Liste.</summary>
    public async Task<ChronikZeile?> EinerAsync(string schluessel, ClaimsPrincipal user) =>
        schluessel.Length is > 1 and < 20 && schluessel[0] is 'a' or 'p' or 'v' && long.TryParse(schluessel.AsSpan(1), System.Globalization.NumberStyles.None, null, out _)
            ? (await Abfrage(new("", null, null, null, null), user, null, schluessel, 1, 0).ToListAsync()).FirstOrDefault() : null;

    private static NpgsqlParameter Zeitstempel(DateTime d) => new() { Value = d, NpgsqlDbType = NpgsqlDbType.Timestamp };

    private IQueryable<ChronikZeile> Abfrage(ChronikFilter f, ClaimsPrincipal user, int? kontaktId, string? schluessel, int limit, int offset)
    {
        var (darfWeb, darfCare) = (web.Aktiv && user.DarfWeb(), care.Aktiv && user.DarfCare());
        var muster = f.Q is null ? "" : "%" + f.Q.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
        var (art, person, key, kontakt) = (f.Art, f.Person ?? "", schluessel ?? "", kontaktId ?? 0);
        var (nurKontakt, nurObjekt) = (f.KontaktId ?? 0, f.ObjektId ?? 0);
        var (kontaktNr, objektNr, ohneBezug) = (nurKontakt.ToString(), nurObjekt.ToString(), nurKontakt == 0 && nurObjekt == 0);
        var zeitraum = f.Von is not null || f.Bis is not null;
        var von = Zeitstempel((f.Von ?? new DateOnly(1900, 1, 1)).ToDateTime(default));
        var bis = Zeitstempel((f.Bis is { Year: < 9999 } b ? b : new DateOnly(9998, 1, 1)).AddDays(1).ToDateTime(default));
        var jetzt = Zeitstempel(Zeit.Jetzt);
        // Welche Teile überhaupt gebraucht werden
        var aktivitaeten = art != ChronikArten.Aenderung && (key == "" || key[0] == 'a');
        var protokoll = art is "" or ChronikArten.Aenderung && kontakt == 0 && (key == "" || key[0] == 'p');
        var verlauf = art is "" or ChronikArten.Aenderung && kontakt == 0 && (key == "" || key[0] == 'v');

        return db.Database.SqlQuery<ChronikZeile>($$"""
            SELECT * FROM (
              SELECT 'a' AS "Herkunft", a."Id"::bigint AS "Id",
                CASE WHEN a."Typ" = 'Termin' THEN 'termin' WHEN a."Typ" = 'Aufgabe' THEN 'aufgabe' WHEN kat."Name" = 'Telefonat' THEN 'telefonat'
                     WHEN a."ErstelltVon" = {{EingangService.Verfasser}} THEN 'anfrage' ELSE 'notiz' END AS "Art",
                CASE WHEN t.z > timestamp '1950-01-01' THEN t.z END AS "Zeit",
                NULLIF(CASE WHEN a."Typ" = 'Termin' THEN coalesce(a."Zustaendig", a."ErstelltVon") ELSE coalesce(fertig."Benutzer", a."ErstelltVon") END, '') AS "Wer",
                a."Titel"::text AS "Titel", a."Beschreibung"::text AS "Text", kat."Name"::text AS "Kategorie", a."Erledigt" AS "Erledigt", a."FaelligAm" AS "Faellig",
                a."KontaktId" AS "KontaktId", k."Anzeigename"::text AS "KontaktName", a."ObjektId" AS "ObjektId", coalesce(NULLIF(btrim(o."Titel"), ''), NULLIF(btrim(o."Bezeichnung"), ''))::text AS "ObjektName",
                NULL::text AS "Bereich", NULL::text AS "Entitaet", NULL::text AS "EntitaetId", NULL::text AS "Vorgang", NULL::text AS "Aenderungen"
              FROM crm."Aktivitaet" a
              LEFT JOIN ref."Aktivitaetskategorie" kat ON kat."Id" = a."KategorieId"
              LEFT JOIN crm."Kontakt" k ON k."Id" = a."KontaktId"
              LEFT JOIN crm."Objekt" o ON o."Id" = a."ObjektId"
              LEFT JOIN LATERAL (SELECT p."Zeitpunkt", p."Benutzer" FROM crm."Protokoll" p
                WHERE a."Typ" = 'Aufgabe' AND a."Erledigt" AND p."Bereich" = 'crm' AND p."Entitaet" = 'Aktivitaet' AND p."EntitaetId" = a."Id"::text
                  AND p."Aenderungen" @> '[{"f": "Erledigt", "n": "Ja"}]' ORDER BY p."Id" DESC LIMIT 1) fertig ON true
              CROSS JOIN LATERAL (SELECT CASE a."Typ" WHEN 'Termin' THEN coalesce(a."Beginn", a."ErstelltAm") ELSE coalesce(fertig."Zeitpunkt", a."ErstelltAm") END AS z) t
              WHERE {{aktivitaeten}} AND ({{kontakt}} = 0 OR a."KontaktId" = {{kontakt}}) AND ({{nurKontakt}} = 0 OR a."KontaktId" = {{nurKontakt}}) AND ({{nurObjekt}} = 0 OR a."ObjektId" = {{nurObjekt}})
                AND ({{key}} <> '' OR a."Typ" <> 'Termin' OR t.z IS NULL OR t.z <= {{jetzt}})

              UNION ALL
              SELECT 'p', p."Id", 'aenderung', p."Zeitpunkt", p."Benutzer", p."Bezeichnung", NULL, NULL, false, NULL, NULL, NULL, NULL, NULL,
                p."Bereich", p."Entitaet", p."EntitaetId", p."Vorgang", p."Aenderungen"::text
              FROM crm."Protokoll" p
              WHERE {{protokoll}} AND ({{ohneBezug}} OR (p."Bereich" = 'crm' AND ((p."Entitaet" = 'Kontakt' AND p."EntitaetId" = {{kontaktNr}}) OR (p."Entitaet" = 'Objekt' AND p."EntitaetId" = {{objektNr}}))))
                AND (p."Bereich" = 'crm' OR (p."Bereich" = 'web' AND {{darfWeb}}) OR (p."Bereich" = 'care' AND {{darfCare}}))
                -- Anfragen: nur wer den Posteingang der Website sieht. Ihr Eingang steht schon als Eintrag beim Kontakt.
                AND (p."Entitaet" <> 'Eingang' OR (p."Vorgang" <> 'angelegt' AND ({{darfCare}} OR EXISTS
                     (SELECT 1 FROM crm."Eingang" e WHERE e."Id"::text = p."EntitaetId" AND e."Quelle" <> {{EingangQuellen.Care}}))))
                -- Notizen und Aufgaben stehen selbst in der Liste, ebenso das Abhaken. Termine können in der Zukunft liegen.
                AND (p."Bereich" <> 'crm' OR p."Entitaet" <> 'Aktivitaet' OR (
                     (p."Vorgang" <> 'angelegt' OR p."Aenderungen" @> '[{"f": "Typ", "n": "Termin"}]')
                     AND NOT (p."Vorgang" = 'geändert' AND p."Aenderungen" @> '[{"f": "Erledigt", "n": "Ja"}]' AND jsonb_array_length(p."Aenderungen") = 1)
                     AND NOT EXISTS (SELECT 1 FROM crm."Protokoll" x WHERE x."Zeitpunkt" = p."Zeitpunkt" AND x."Bereich" = 'crm' AND x."Entitaet" = 'Aktivitaet'
                                     AND x."Vorgang" = p."Vorgang" AND x."Benutzer" = p."Benutzer" AND x."Bezeichnung" = p."Bezeichnung" AND x."Id" < p."Id")))
                -- Anlegen in zwei Schritten ist ein Eintrag (HerkunftViewComponent.Zusammenfassen)
                AND NOT (p."Vorgang" = 'geändert' AND NOT jsonb_path_exists(p."Aenderungen", '$[*] ? (@.a != null)') AND EXISTS
                     (SELECT 1 FROM crm."Protokoll" x WHERE x."Bereich" = p."Bereich" AND x."Entitaet" = p."Entitaet" AND x."EntitaetId" = p."EntitaetId" AND x."Id" < p."Id"
                      AND x."Vorgang" = 'angelegt' AND x."Benutzer" = p."Benutzer" AND x."Zeitpunkt" > p."Zeitpunkt" - interval '3 seconds'))
                -- Berichte speichern beim Tippen: nur der letzte Stand eines Zuges
                AND NOT (p."Bereich" = 'care' AND p."Entitaet" = 'Bericht' AND p."Vorgang" = 'geändert' AND EXISTS
                     (SELECT 1 FROM crm."Protokoll" x WHERE x."Bereich" = 'care' AND x."Entitaet" = 'Bericht' AND x."EntitaetId" = p."EntitaetId" AND x."Id" > p."Id"
                      AND x."Vorgang" = 'geändert' AND x."Benutzer" = p."Benutzer" AND x."Zeitpunkt" < p."Zeitpunkt" + interval '10 minutes'))

              UNION ALL
              SELECT 'v', v."Id", 'aenderung', v."Zeitpunkt", v."Benutzer",
                CASE v."Entitaet" WHEN 'Kontakt' THEN (SELECT k."Anzeigename" FROM crm."Kontakt" k WHERE k."Id" = v."EntitaetId")
                     ELSE (SELECT coalesce(NULLIF(btrim(o."Titel"), ''), o."Bezeichnung") FROM crm."Objekt" o WHERE o."Id" =
                           CASE v."Entitaet" WHEN 'Objekt' THEN v."EntitaetId" WHEN 'Deal' THEN (SELECT d."ObjektId" FROM crm."Deal" d WHERE d."Id" = v."EntitaetId") END) END,
                v."Details", v."Aktion", false, NULL, NULL, NULL, NULL, NULL, 'crm', v."Entitaet", v."EntitaetId"::text, NULL, NULL
              FROM crm."Verlauf" v
              WHERE {{verlauf}} AND ({{ohneBezug}} OR (v."Entitaet" = 'Kontakt' AND v."EntitaetId" = {{nurKontakt}}) OR (v."Entitaet" = 'Objekt' AND v."EntitaetId" = {{nurObjekt}}))
                AND NOT EXISTS (SELECT 1 FROM crm."Protokoll" p WHERE p."Bereich" = 'crm' AND p."Entitaet" = v."Entitaet" AND p."EntitaetId" = v."EntitaetId"::text
                AND p."Zeitpunkt" BETWEEN v."Zeitpunkt" - interval '5 seconds' AND v."Zeitpunkt" + interval '5 seconds')
            ) x
            WHERE ({{key}} = '' OR x."Herkunft" || x."Id" = {{key}})
              AND ({{art}} = '' OR x."Art" = {{art}} OR ({{art}} = 'notiz' AND x."Art" = 'anfrage'))
              AND ({{person}} = '' OR x."Wer" = {{person}})
              AND (NOT {{zeitraum}} OR (x."Zeit" >= {{von}} AND x."Zeit" < {{bis}}))
              AND ({{muster}} = '' OR concat_ws(' ', x."Titel", x."Text", x."KontaktName", x."ObjektName", x."Kategorie", x."Aenderungen") ILIKE {{muster}})
            ORDER BY x."Zeit" DESC NULLS LAST, x."Herkunft" DESC, x."Id" DESC
            LIMIT {{limit}} OFFSET {{offset}}
            """);
    }

    /// <summary>Für den Filter: Team und alle, die sonst als Verfasser vorkommen.</summary>
    public async Task<List<string>> PersonenAsync(string ich, string? aktuell)
    {
        var namen = await kalender.PersonenAsync(ich, aktuell);
        var weitere = await db.Database.SqlQuery<string>($"""
            SELECT DISTINCT "ErstelltVon"::text AS "Value" FROM crm."Aktivitaet" WHERE "ErstelltVon" <> '' UNION SELECT DISTINCT "Benutzer"::text FROM crm."Protokoll"
            """).ToListAsync();
        return [.. namen, .. weitere.Where(n => !namen.Contains(n)).Order(StringComparer.CurrentCulture)];
    }

    // ------------------------------------------------------------------ Darstellung

    public static List<Feldwechsel> Felder(ChronikZeile z) => z.Aenderungen is null
        ? [.. (VerlaufService.ParseDiff(z.Text) ?? []).Select(d => new Feldwechsel(d.Feld, d.Alt.Length > 0 ? d.Alt : null, d.Neu.Length > 0 ? d.Neu : null))]
        : System.Text.Json.JsonSerializer.Deserialize<List<Feldwechsel>>(z.Aenderungen) ?? [];

    private static readonly System.Text.RegularExpressions.Regex Umbruch = new(@"\s+");
    private static string? Kurz(string? s) => string.IsNullOrWhiteSpace(s) ? null : Umbruch.Replace(s.Trim(), " ") is var t && t.Length > 260 ? t[..259] + "…" : t;

    public static string Titel(ChronikZeile z)
    {
        if (z.Art == ChronikArten.Aenderung)
        {
            var art = Sprache.T(Datensaetze.Name(z.Bereich!, z.Entitaet!));
            return z.Titel is not { Length: > 0 } t ? art : z.Entitaet is "Deal" or "Suchprofil" ? $"{art} {t}" : z.Entitaet is "SiteSetting" or "WebAngabe" or "WebText" or "WebFotoPlatz" ? art : t;
        }
        if (z.Art is ChronikArten.Termin or ChronikArten.Aufgabe) return EigenerTitel(z);
        return z.KontaktName ?? z.ObjektName ?? EigenerTitel(z);
    }

    public static string EigenerTitel(ChronikZeile z) =>
        z.Kategorie is { } k && z.Titel is { } t && (t == k || t.StartsWith(k + ": ")) ? Sprache.T(k) + t[k.Length..]
        : z.Art == ChronikArten.Anfrage || z.Titel == AltNotiz ? Sprache.T(z.Titel!) : z.Titel ?? "";

    private const string AltNotiz = "Notiz (Altsystem)";

    /// <summary>Text der Notiz ohne doppelte erste Zeile (KalenderService.NotizTitel nimmt sie als Titel).</summary>
    public static string NotizText(ChronikZeile z)
    {
        var titel = z.Titel ?? "";
        if (z.Text is not { Length: > 0 } text) return titel;
        return titel is AltNotiz or "Telefonat" || text.TrimStart().StartsWith(titel.TrimEnd('…'), StringComparison.Ordinal) ? text : EigenerTitel(z) + "\n" + text;
    }

    public static string? Zeile2(ChronikZeile z) => z.Art switch
    {
        ChronikArten.Aenderung => Aenderungstext(z),
        ChronikArten.Termin => Kurz(string.Join(", ", new[] { z.KontaktName, z.ObjektName }.Where(x => x is not null))) ?? Kurz(z.Text),
        ChronikArten.Aufgabe => string.Join(", ", new[] { z.Erledigt ? Sprache.T("Erledigt") : z.Faellig is { } f ? Sprache.TF("Fällig {0}", CareFmt.Kurz(f)) : Sprache.T("Offen"), z.KontaktName, z.ObjektName }.Where(x => x is not null)),
        _ => z.KontaktName is null && z.ObjektName is null ? Kurz(z.Text) : Kurz(NotizText(z)),
    };

    public static string Aenderungstext(ChronikZeile z)
    {
        var name = Sprache.T(Datensaetze.Name(z.Bereich!, z.Entitaet!));
        if (z.Vorgang == Vorgaenge.Angelegt) return Sprache.TF("{0} angelegt", name);
        if (z.Vorgang == Vorgaenge.Geloescht) return Sprache.TF("{0} gelöscht", name);
        var felder = Felder(z);
        if (z.Entitaet == "Bericht") return Sprache.TF("{0} bearbeitet", name);
        if (felder.Count == 0) return z.Kategorie is { } aktion ? Kurz(Sprache.Aktion(FeedService.AktionText(aktion)))! : Sprache.TF("{0} bearbeitet", name);
        if (felder.Count == 1)
        {
            var f = felder[0];
            string W(string? w) => w is null ? Sprache.T("leer") : Feldnamen.Wert(f.Feld, w) is { Length: > 60 } l ? l[..59] + "…" : Feldnamen.Wert(f.Feld, w);
            return Kurz(f.Alt is null ? $"{Feldnamen.Text(f.Feld)}: {W(f.Neu)}" : Sprache.TF("{0}: vorher {1}, jetzt {2}", Feldnamen.Text(f.Feld), W(f.Alt), W(f.Neu)))!;
        }
        var namen = felder.Select(f => Feldnamen.Text(f.Feld)).Distinct().ToList();
        var liste = string.Join(", ", namen.Take(3));
        return namen.Count > 3 ? Sprache.TF("{0} Änderungen: {1} und {2} weitere", felder.Count, liste, namen.Count - 3) : Sprache.TF("{0} Änderungen: {1}", felder.Count, liste);
    }
}
