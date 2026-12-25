using Baudorf.PropertyCare.Services;
using Microsoft.EntityFrameworkCore;

namespace Baudorf.PropertyCare.Data;

/// <summary>
/// NUR Entwicklung: fiktive Beispielobjekte, damit der Kundenbereich lokal getestet werden kann.
/// Freigabe für die E-Mail aus "Demo:Email" (lokaler Testnutzer in Baudorf ID).
/// </summary>
public static class DemoDaten
{
    public static async Task AnlegenAsync(PcDbContext db, Dateiablage ablage, IWebHostEnvironment env, string? email)
    {
        if (await db.Objekte.AnyAsync()) return;

        string Foto(string name)
        {
            var quelle = Path.Combine(env.WebRootPath, "img", name);
            var rel = $"demo/{name}";
            var ziel = ablage.Absolut(rel)!;
            Directory.CreateDirectory(Path.GetDirectoryName(ziel)!);
            if (File.Exists(quelle)) File.Copy(quelle, ziel, overwrite: true);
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

        db.Objekte.AddRange(haus, eltern);
        await db.SaveChangesAsync();
    }
}
