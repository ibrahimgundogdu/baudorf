using Baudorf.Shared.Storage;
using Baudorf.PropertyCare.Services;
using Microsoft.EntityFrameworkCore;

namespace Baudorf.PropertyCare.Data;

/// <summary>
/// NUR Entwicklung: fiktive Beispielobjekte, damit der Kundenbereich lokal getestet werden kann.
/// Freigabe für die E-Mail aus "Demo:Email" (lokaler Testnutzer in Baudorf ID).
/// </summary>
public static class DemoDaten
{
    public static async Task AnlegenAsync(PcDbContext db, IDateiSpeicher speicher, IWebHostEnvironment env, string? email)
    {
        if (!await db.Objekte.AnyAsync()) await BasisAsync(db, speicher, env, email);
        if (!await db.Anlagen.AnyAsync()) await ErgaenzenAsync(db, speicher);
    }

    private static async Task BasisAsync(PcDbContext db, IDateiSpeicher speicher, IWebHostEnvironment env, string? email)
    {

        var hochladen = new List<(string Quelle, string Schluessel)>();
        string Foto(string name)
        {
            var rel = $"demo/{name}";
            hochladen.Add((Path.Combine(env.WebRootPath, "img", name), rel));
            return rel;
        }

        var heute = DateTime.UtcNow.Date;
        var haus = new Objekt
        {
            Bezeichnung = "Einfamilienhaus", Adresse = "Musterweg 12", Ort = "Essen-Bredeney",
            Leistung = "leerstand-abwesenheit", Mandat = Mandat.Signature, TitelbildPfad = Foto("hero-800.webp")
        };
        var eltern = new Objekt
        {
            Bezeichnung = "Elternhaus", Adresse = "Beispielstraße 3", Ort = "Velbert-Mitte",
            Leistung = "angehoerige", Mandat = Mandat.Presence, TitelbildPfad = Foto("interior-640.webp")
        };
        if (!string.IsNullOrWhiteSpace(email))
        {
            haus.Zugaenge.Add(new ObjektZugang { Email = email.ToLowerInvariant(), Name = "Martina Weber", Rolle = ZugangsRolle.Eigentuemer });
            eltern.Zugaenge.Add(new ObjektZugang { Email = email.ToLowerInvariant(), Name = "Martina Weber", Rolle = ZugangsRolle.Eigentuemer });
        }

        var b1 = new Bericht
        {
            Nummer = 23, Beginn = heute.AddDays(-1).AddHours(13).AddMinutes(32), Ende = heute.AddDays(-1).AddHours(14).AddMinutes(14),
            DurchgefuehrtVon = "Andrea Krüger", Witterung = "4 °C, trocken", InnenTemperatur = 12.1m, Luftfeuchte = 58,
            Status = BerichtStatus.InOrdnung, Veroeffentlicht = true, VeroeffentlichtAm = heute.AddDays(-1).AddHours(14).AddMinutes(20),
            Zusammenfassung = "Leichte Laubansammlung auf der Terrasse. Wird beim nächsten Besuch entfernt.",
        };
        var raeume = new[] { ("hero-1200.webp", "Eingang", 1), ("interior-1000.webp", "Wohnzimmer", 9), ("detail1-700.webp", "Küche", 15), ("detail2-700.webp", "Flur OG", 23), ("detail3-700.webp", "Bad OG", 26), ("hero-800.webp", "Fassade Süd", 36) };
        var i = 0;
        foreach (var (datei, raum, min) in raeume)
            b1.Fotos.Add(new BerichtFoto { Pfad = Foto(datei), Raum = raum, AufgenommenAm = b1.Beginn.AddMinutes(min), Reihenfolge = i++ });
        var punkte = new[]
        {
            ("Haustechnik", "Wasserhaupthahn", "geschlossen"), ("Haustechnik", "Heizung / Frostschutz", "aktiv, 12 °C"), ("Haustechnik", "Elektrik", "unauffällig"),
            ("Gebäude", "Fenster & Türen", "verschlossen"), ("Gebäude", "Feuchtigkeit Keller", "unauffällig"), ("Gebäude", "Dach & Rinnen", "ohne Befund"),
            ("Außen & Post", "Briefkasten", "geleert, 6 Sendungen"), ("Außen & Post", "Garten & Wege", "begehbar"), ("Außen & Post", "Beleuchtung", "funktioniert"),
        };
        i = 0;
        foreach (var (g, bez, erg) in punkte) b1.PruefPunkte.Add(new PruefPunkt { Gruppe = g, Bezeichnung = bez, Ergebnis = erg, Reihenfolge = i++ });
        b1.Zaehlerstaende.AddRange([
            new Zaehlerstand { Art = "Strom", Wert = 18442, Einheit = "kWh", Veraenderung = 31 },
            new Zaehlerstand { Art = "Wasser", Wert = 1209.4m, Einheit = "m³", Veraenderung = 0.1m },
            new Zaehlerstand { Art = "Gas", Wert = 24871, Einheit = "m³", Veraenderung = 96 },
        ]);
        haus.Berichte.Add(b1);
        haus.Schluessel.Add(new SchluesselEintrag { Zeitpunkt = heute.AddDays(-30), Text = "Schlüsselübergabe: 2 Haustürschlüssel, 1 Garagenschlüssel, protokolliert" });

        var b2 = new Bericht
        {
            Nummer = 8, Beginn = heute.AddDays(-5).AddHours(9), Ende = heute.AddDays(-5).AddHours(9).AddMinutes(35),
            DurchgefuehrtVon = "Andrea Krüger", Witterung = "2 °C, Regen", InnenTemperatur = 15.0m, Luftfeuchte = 61,
            Status = BerichtStatus.MitHinweis, Veroeffentlicht = true, VeroeffentlichtAm = heute.AddDays(-5).AddHours(10),
        };
        b2.Fotos.Add(new BerichtFoto { Pfad = Foto("interior-640.webp"), Raum = "Wohnzimmer", AufgenommenAm = b2.Beginn.AddMinutes(5) });
        b2.PruefPunkte.Add(new PruefPunkt { Gruppe = "Gebäude", Bezeichnung = "Dach & Rinnen", Ergebnis = "Rinne Nordseite mit Laub belegt", Ok = false });
        b2.PruefPunkte.Add(new PruefPunkt { Gruppe = "Haustechnik", Bezeichnung = "Heizung / Frostschutz", Ergebnis = "aktiv, 15 °C", Reihenfolge = 1 });
        eltern.Berichte.Add(b2);
        eltern.Hinweise.Add(new Hinweis
        {
            Titel = "Dachrinne Nordseite", Art = HinweisArt.Empfehlung, Status = HinweisStatus.Offen,
            Text = "Dachrinne Nordseite mit Laub belegt. Reinigung vor dem nächsten Frost empfohlen.",
            AngebotBetrag = 185m, AngebotVon = "Dachtechnik Ruhr (fiktiv)", ErstelltAm = heute.AddDays(-5).AddHours(10),
        });
        eltern.Besuche.Add(new Besuch
        {
            GeplantAm = heute.AddDays(2).AddHours(9), Durch = "Andrea Krüger",
            Aufgaben = "Kontrollgang nach Plan\nHeizung vor Frostperiode prüfen\nPost mitnehmen und scannen",
        });
        eltern.Schluessel.Add(new SchluesselEintrag { Zeitpunkt = heute.AddDays(-8), Text = "Schlüssel an Sanitärbetrieb ausgegeben, Rückgabe am selben Tag bestätigt" });

        foreach (var (quelle, schluessel) in hochladen.DistinctBy(x => x.Schluessel))
        {
            if (!File.Exists(quelle)) continue;
            await using var f = File.OpenRead(quelle);
            await speicher.SpeichernAsync(f, schluessel, "image/webp");
        }
        db.Objekte.AddRange(haus, eltern);
        await db.SaveChangesAsync();
    }

    /// <summary>Wartung, Schlüsselbestand, Dokumente und weitere Berichte für die Demo-Objekte.</summary>
    private static async Task ErgaenzenAsync(PcDbContext db, IDateiSpeicher speicher)
    {
        var haus = await db.Objekte.Include(o => o.Berichte).ThenInclude(b => b.Fotos).Include(o => o.Hinweise)
            .FirstOrDefaultAsync(o => o.Ort == "Essen-Bredeney");
        var eltern = await db.Objekte.Include(o => o.Berichte).ThenInclude(b => b.Fotos).Include(o => o.Hinweise)
            .FirstOrDefaultAsync(o => o.Ort == "Velbert-Mitte");
        if (haus is null || eltern is null) return;
        var heute = DateTime.UtcNow.Date;
        haus.Kontrollrhythmus = "wöchentlich, dienstags";
        eltern.Kontrollrhythmus = "alle 14 Tage, freitags";

        // Weitere Berichte (Fotos aus dem ersten Bericht wiederverwenden)
        var fotos = haus.Berichte.SelectMany(b => b.Fotos).Select(f => (f.Pfad, f.Raum)).Distinct().ToList();
        Bericht Kopie(int nr, DateTime beginn, int dauer, int anzahlFotos, string wetter)
        {
            var b = new Bericht
            {
                Nummer = nr, Beginn = beginn, Ende = beginn.AddMinutes(dauer), DurchgefuehrtVon = "Andrea Krüger",
                Witterung = wetter, InnenTemperatur = 12.4m, Luftfeuchte = 57, Status = BerichtStatus.InOrdnung,
                Veroeffentlicht = true, VeroeffentlichtAm = beginn.AddMinutes(dauer + 6),
            };
            for (var i = 0; i < anzahlFotos && fotos.Count > 0; i++)
                b.Fotos.Add(new BerichtFoto { Pfad = fotos[i % fotos.Count].Pfad, Raum = fotos[i % fotos.Count].Raum, AufgenommenAm = beginn.AddMinutes(4 * i + 1), Reihenfolge = i });
            foreach (var (g, bez, erg, n) in new[] { ("Haustechnik", "Wasserhaupthahn", "geschlossen", 0), ("Haustechnik", "Heizung / Frostschutz", "aktiv, 12 °C", 1), ("Gebäude", "Fenster & Türen", "verschlossen", 2), ("Gebäude", "Feuchtigkeit Keller", "unauffällig", 3), ("Außen & Post", "Briefkasten", "geleert", 4) })
                b.PruefPunkte.Add(new PruefPunkt { Gruppe = g, Bezeichnung = bez, Ergebnis = erg, Reihenfolge = n });
            return b;
        }
        if (!haus.Berichte.Any(b => b.Nummer == 22)) haus.Berichte.Add(Kopie(22, heute.AddDays(-8).AddHours(13).AddMinutes(10), 40, 5, "6 °C, bewölkt"));
        if (!haus.Berichte.Any(b => b.Nummer == 21)) haus.Berichte.Add(Kopie(21, heute.AddDays(-15).AddHours(14), 45, 6, "3 °C, klar"));
        if (!eltern.Berichte.Any(b => b.Nummer == 7)) eltern.Berichte.Add(Kopie(7, heute.AddDays(-19).AddHours(8).AddMinutes(40), 40, 4, "5 °C, trocken"));
        if (!eltern.Berichte.Any(b => b.Nummer == 6)) eltern.Berichte.Add(Kopie(6, heute.AddDays(-33).AddHours(9), 35, 3, "8 °C, Regen"));

        // Hinweise
        var rinne = eltern.Hinweise.FirstOrDefault(h => h.Titel == "Dachrinne Nordseite");
        if (rinne is not null)
        {
            rinne.Titel = "Dachrinne Nordseite: Reinigung empfohlen";
            rinne.Text = "Die Dachrinne an der Nordseite ist mit Laub belegt. Vor der nächsten Frostperiode empfehlen wir eine Reinigung, damit sich kein Wasser staut.";
            rinne.ErstelltVon = "Andrea Krüger";
            rinne.AngebotAm = rinne.ErstelltAm.AddDays(1).AddHours(6);
            rinne.BerichtId = eltern.Berichte.FirstOrDefault(b => b.Nummer == 8)?.Id;
        }
        haus.Hinweise.Add(new Hinweis
        {
            Titel = "Feuchter Fleck an der Kellerwand", Art = HinweisArt.Beobachtung, Status = HinweisStatus.Offen, ErstelltVon = "Andrea Krüger",
            Text = "An der Kellerwand Nordost ist ein kleiner feuchter Fleck sichtbar. Wir messen bei den nächsten Besuchen und melden uns, falls er größer wird.",
            ErstelltAm = heute.AddDays(-15).AddHours(14).AddMinutes(30), BerichtId = haus.Berichte.FirstOrDefault(b => b.Nummer == 21)?.Id,
        });
        haus.Hinweise.Add(new Hinweis
        {
            Titel = "Fenster Gäste-WC schließt schwer", Art = HinweisArt.Empfehlung, Status = HinweisStatus.Erledigt, ErstelltVon = "Andrea Krüger",
            Text = "Der Fenstergriff im Gäste-WC lässt sich nur schwer schließen. Einstellung durch einen Fensterbauer empfohlen.",
            AngebotBetrag = 95m, AngebotVon = "Fensterbau Kemper (fiktiv)", ErstelltAm = heute.AddDays(-30), AngebotAm = heute.AddDays(-29),
            EntschiedenAm = heute.AddDays(-28), EntschiedenVon = "Martina Weber",
        });

        // Besuch Einfamilienhaus
        haus.Besuche.Add(new Besuch
        {
            GeplantAm = heute.AddDays(3).AddHours(9), Durch = "Andrea Krüger",
            Aufgaben = "Kontrollgang nach Plan\nHeizung vor Frostperiode prüfen\nPost mitnehmen und scannen",
        });

        // Anlagen und Intervalle
        string M(DateTime t) => t.ToString("MMMM yyyy", Sprache.De);
        var anlagen = new (Objekt O, string Name, string Art, string Intervall, string? Zuletzt, string? Naechste, AnlagenStatus S)[]
        {
            (haus, "Heizung", "heizung", "jährlich", M(heute.AddMonths(-11)), M(heute.AddDays(14)), AnlagenStatus.Planmaessig),
            (haus, "Dachrinnen", "wasser", "halbjährlich", M(heute.AddMonths(-8)), "jetzt fällig", AnlagenStatus.Faellig),
            (haus, "Rauchmelder", "rauch", "jährlich", M(heute.AddMonths(-11)), M(heute.AddDays(21)), AnlagenStatus.Planmaessig),
            (haus, "Wasser und Frostschutz", "haus", "bei jedem Besuch", heute.AddDays(-1).ToString("d. MMM", Sprache.De).TrimEnd('.'), "beim nächsten Besuch", AnlagenStatus.Planmaessig),
            (haus, "Schornsteinfeger", "kamin", "jährlich", M(heute.AddMonths(-4)), M(heute.AddMonths(8)), AnlagenStatus.Planmaessig),
            (haus, "Garten", "garten", "Frühjahr und Herbst", M(heute.AddMonths(-2)), "März", AnlagenStatus.InPlanung),
            (eltern, "Heizung", "heizung", "jährlich", M(heute.AddMonths(-6)), M(heute.AddMonths(6)), AnlagenStatus.Planmaessig),
            (eltern, "Dachrinnen", "wasser", "jährlich", M(heute.AddMonths(-13)), "Freigabe erbeten", AnlagenStatus.Faellig),
            (eltern, "Wasser und Frostschutz", "haus", "bei jedem Besuch", heute.AddDays(-1).ToString("d. MMM", Sprache.De).TrimEnd('.'), "beim nächsten Besuch", AnlagenStatus.Planmaessig),
        };
        var r = 0;
        foreach (var a in anlagen)
            a.O.Anlagen.Add(new Anlage { Name = a.Name, Art = a.Art, Intervall = a.Intervall, Zuletzt = a.Zuletzt, Naechste = a.Naechste, Status = a.S, Reihenfolge = r++ });

        haus.Wartungen.AddRange([
            new WartungsTermin { Titel = "Heizungswartung", Datum = heute.AddDays(14).AddHours(9), Text = "Fachbetrieb · wir öffnen und begleiten den Termin", Status = WartungsStatus.Bestaetigt },
            new WartungsTermin { Titel = "Rauchmelder prüfen", Datum = heute.AddDays(21).AddHours(10), Text = "jährlich · beim Kontrollgang", Status = WartungsStatus.Geplant },
            new WartungsTermin { Titel = "Garten: Frühjahrspflege", Datum = heute.AddMonths(3), Text = "Termin wird mit Ihnen abgestimmt", Status = WartungsStatus.InPlanung },
            new WartungsTermin { Titel = "Fenster Gäste-WC eingestellt", Datum = heute.AddDays(-21), Text = "Fachbetrieb · Nachweis in Dokumente", Status = WartungsStatus.Erledigt },
            new WartungsTermin { Titel = "Schornsteinfeger: Messung", Datum = heute.AddMonths(-4), Text = "Protokoll in Dokumente", Status = WartungsStatus.Erledigt },
        ]);
        eltern.Wartungen.AddRange([
            new WartungsTermin { Titel = "Heizung: Druck prüfen", Datum = heute.AddDays(9).AddHours(9), Text = "beim Kontrollgang", Status = WartungsStatus.Geplant },
            new WartungsTermin { Titel = "Heizungswartung", Datum = heute.AddMonths(-6), Text = "Wartungsnachweis in Dokumente", Status = WartungsStatus.Erledigt },
        ]);

        // Schlüsselbestand und Zutrittsprotokoll
        haus.SchluesselSaetze.AddRange([
            new SchluesselSatz { Bezeichnung = "Haustür", Anzahl = "2 Schlüssel", Status = SchluesselStatus.Verwahrt, Ort = "Im Schlüsseltresor BAUDORF", Reihenfolge = 0 },
            new SchluesselSatz { Bezeichnung = "Garage", Anzahl = "1 Schlüssel", Status = SchluesselStatus.Ausgegeben, Ort = "Ausgegeben an Sanitär Brandt (fiktiv), Rückgabe nach Abschluss der Arbeiten", Reihenfolge = 1 },
        ]);
        eltern.SchluesselSaetze.Add(new SchluesselSatz { Bezeichnung = "Haustür und Keller", Anzahl = "1 Schlüsselbund", Status = SchluesselStatus.Verwahrt, Ort = "Im Schlüsseltresor BAUDORF" });
        void Zutritt(Objekt o, DateTime t, string person, string anlass, string schluessel) =>
            o.Schluessel.Add(new SchluesselEintrag { Zeitpunkt = t, Person = person, Anlass = anlass, SchluesselName = schluessel, Text = $"{anlass}: {person}" });
        Zutritt(haus, heute.AddDays(-1).AddHours(8).AddMinutes(10), "Sanitär Brandt (fiktiv)", "Reparatur Außenwasserhahn", "Garage");
        Zutritt(haus, heute.AddDays(-1).AddHours(12).AddMinutes(32), "Andrea Krüger", "Kontrollgang", "Haustür");
        Zutritt(haus, heute.AddDays(-8).AddHours(12).AddMinutes(10), "Andrea Krüger", "Kontrollgang", "Haustür");
        Zutritt(eltern, heute.AddDays(-5).AddHours(8), "Andrea Krüger", "Kontrollgang", "Haustür und Keller");
        Zutritt(haus, heute.AddDays(-21).AddHours(10), "Fensterbau Kemper (fiktiv)", "Fenster Gäste-WC", "Haustür");

        // Dokumente (kleine Platzhalter-PDFs, nur lokal)
        async Task Dok(Objekt o, string titel, string kategorie, DateTime am)
        {
            var bytes = MiniPdf(titel);
            var pfad = $"demo/dokumente/{Guid.NewGuid():N}.pdf";
            await using var ms = new MemoryStream(bytes);
            await speicher.SpeichernAsync(ms, pfad, "application/pdf");
            o.Dokumente.Add(new Dokument { Titel = titel, Kategorie = kategorie, Pfad = pfad, Groesse = bytes.Length, ErstelltAm = am });
        }
        await Dok(eltern, "Angebot Dachrinne Nordseite", "Angebote", heute.AddDays(-4));
        await Dok(haus, "Wartungsnachweis Fenster", "Wartungsnachweise", heute.AddDays(-21));
        await Dok(haus, "Protokoll Schornsteinfeger", "Wartungsnachweise", heute.AddMonths(-4));
        await Dok(eltern, "Wartungsnachweis Heizung", "Wartungsnachweise", heute.AddMonths(-6));
        await Dok(eltern, "Schlüsselprotokoll Elternhaus", "Schlüsselprotokolle", heute.AddDays(-37));
        await Dok(eltern, "Objektaufnahme Elternhaus", "Protokolle", heute.AddDays(-37));
        await Dok(haus, "Objektaufnahme Einfamilienhaus", "Protokolle", heute.AddDays(-84));
        await Dok(haus, "Betreuungsvertrag Signature", "Verträge und Vollmachten", heute.AddDays(-84));
        await Dok(haus, "Vollmacht Weber", "Verträge und Vollmachten", heute.AddDays(-84));
        await db.SaveChangesAsync();

        if (rinne is not null)
        {
            rinne.AngebotDokumentId = eltern.Dokumente.FirstOrDefault(d => d.Kategorie == "Angebote")?.Id;
            await db.SaveChangesAsync();
        }
    }

    /// <summary>Minimales, gültiges einseitiges PDF mit einer Textzeile.</summary>
    private static byte[] MiniPdf(string text)
    {
        var t = new string(text.Select(c => c is '(' or ')' or '\\' || c > 126 ? ' ' : c).ToArray());
        var inhalt = $"BT /F1 18 Tf 72 760 Td (BAUDORF PROPERTY CARE) Tj 0 -32 Td /F1 13 Tf ({t}) Tj 0 -22 Td (Demo-Dokument) Tj ET";
        var objekte = new[]
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 5 0 R >> >> /Contents 4 0 R >>",
            $"<< /Length {inhalt.Length} >>\nstream\n{inhalt}\nendstream",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
        };
        var sb = new System.Text.StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        for (var i = 0; i < objekte.Length; i++)
        {
            offsets.Add(sb.Length);
            sb.Append($"{i + 1} 0 obj\n{objekte[i]}\nendobj\n");
        }
        var xref = sb.Length;
        sb.Append($"xref\n0 {objekte.Length + 1}\n0000000000 65535 f \n");
        foreach (var o in offsets) sb.Append($"{o:D10} 00000 n \n");
        sb.Append($"trailer\n<< /Size {objekte.Length + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return System.Text.Encoding.ASCII.GetBytes(sb.ToString());
    }
}
