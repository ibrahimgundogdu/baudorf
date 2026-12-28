namespace Baudorf.Crm.Services.App;

// Antworten für die Android-App. Texte sind fertig formatiert und übersetzt (Accept-Language),
// gespeicherte Werte wie der Status bleiben deutsch, damit die App damit arbeiten kann.

/// <summary>Farbiges Schild. Ton: gray, blue, green, amber, gold, violet oder red.</summary>
public sealed record AppMarke(string Text, string Ton, bool Punkt = false);

public sealed record AppIch(string Name, string Vorname, string Initialen, string Rolle, bool Bearbeiten, bool Care, int Neu, int Ungelesen);

public sealed record AppAnfrage(int Id, string Name, string Initialen, string Zeit, string Text, string Status, bool Neu,
    List<AppMarke> Marken, string? Telefon, string? WhatsApp);

public sealed record AppAufgabe(int Id, string Titel, string? Bezug, string? Faellig, string Ton, bool Erledigt, string? Zustaendig);

public sealed record AppTermin(string Art, int Id, string Titel, string? Info, string Zeit, string Ton, bool Erledigt, bool Ganztags, bool Erinnert, string? Link);

public sealed record AppTag(DateOnly Datum, List<AppTermin> Eintraege);

/// <summary>Ein Termin oder eine Aufgabe. Eingabe enthält die Rohwerte zum Bearbeiten.</summary>
public sealed record AppTerminDetail(int Id, bool Aufgabe, string Titel, string Zeit, List<AppMarke> Marken, bool Erledigt,
    int? KontaktId, string? KontaktName, string? Telefon, int? ObjektId, string? ObjektName, string? ObjektInfo, string? Ort, string? Route,
    bool ErinnerungVorbei, string? Zustaendig, string? Serie, int Folgende, bool Loeschbar, string? Notiz, AppTerminEingabe Eingabe);

/// <summary>Haupt = im Terminformular immer sichtbar.</summary>
public sealed record AppArt(int Id, string Name, bool Haupt);

public sealed record AppHeute(string Datum, int Neu, List<AppAnfrage> Anfragen, List<AppTermin> Termine, int AufgabenOffen, List<AppAufgabe> Aufgaben, int Ungelesen);

public sealed record AppAnfragen(int Offen, int Neu, bool Care, bool Mehr, List<AppAnfrage> Zeilen);

/// <summary>Art: telefon, email, web oder karte, wenn die App den Wert öffnen kann.</summary>
public sealed record AppFeld(string Name, string Wert, string? Art = null);

public sealed record AppAnfrageDetail(int Id, string Name, string Initialen, string Untertitel, string Status, List<AppMarke> Marken,
    string? Warnung, string? Betreff, string Nachricht, List<AppFeld> Felder, List<AppFeld> Angaben, string? Telefon, string? WhatsApp, string? Email,
    string AntwortBetreff, string? Link, int? KontaktId, string? KontaktName, bool KontaktNeu, string? Notiz, string? Zustaendig);

public sealed record AppGruppe<T>(string Titel, List<T> Zeilen);

public sealed record AppAufgaben(int Meine, int Alle, List<AppGruppe<AppAufgabe>> Gruppen);

public sealed record AppAuswahl(int Id, string Name, int Anzahl);

public sealed record AppKontakt(int Id, string Name, string Initialen, string? Info, AppMarke? Marke, string? Telefon);

public sealed record AppKontakte(int Gesamt, bool Mehr, List<AppAuswahl> Rollen, List<AppKontakt> Zeilen);

public sealed record AppVerlauf(string Art, string Titel, string? Text, string? Wer, string Zeit);

public sealed record AppVerweis(int Id, string Name, string? Info, AppMarke? Marke, string? Telefon = null, string? Bild = null);

public sealed record AppKontaktDetail(int Id, string Name, string Initialen, string? Untertitel, List<AppMarke> Marken, string? Warnung,
    string? Telefon, string? WhatsApp, string? Email, List<AppVerlauf> Verlauf, List<AppFeld> Details, List<AppVerweis> Objekte, List<AppGruppe<AppFeld>> Suche,
    List<AppGruppe<AppFeld>> Angaben, List<string> Merkmale, List<AppVerweis> Personen, List<AppVerweis> Vorgaenge);

public sealed record AppObjekt(int Id, string Name, string? Info, string Preis, string? Flaeche, AppMarke? Status, int Interessenten, string? Adresse, string? Bild);

public sealed record AppObjekte(int Gesamt, List<AppAuswahl> Status, List<AppObjekt> Zeilen);

public sealed record AppObjektDetail(int Id, string Name, string Adresse, bool KarteMoeglich, List<AppMarke> Marken, List<AppFeld> Zahlen,
    List<AppVerweis> Beteiligte, List<AppVerweis> Interessenten, string? Beschreibung, List<AppVerlauf> Verlauf,
    List<string> Fotos, List<AppGruppe<AppFeld>> Angaben, List<AppFeld> Texte, List<string> Merkmale, string? Website, string? Video);

// Eingaben
public sealed record AppStatusEingabe(string? Status);
public sealed record AppNotizEingabe(string? Notiz);
public sealed record AppErledigtEingabe(bool Erledigt);
public sealed record AppAufgabeEingabe(string? Titel, DateOnly? Datum, TimeOnly? Uhrzeit, int? KontaktId, int? ObjektId, string? Zustaendig);
public sealed record AppEintragEingabe(string? Text, bool Anruf, int? KontaktId, int? ObjektId);
public sealed record AppTerminEingabe(int? Id, bool Aufgabe, int? KategorieId, string? Titel, DateOnly? Datum, TimeOnly? Von, TimeOnly? Bis,
    int? KontaktId, int? ObjektId, int? DealId, string? Ort, string? Zustaendig, int[]? Erinnerungen, string? Notiz, string? Wiederholung, DateOnly? WiederholungBis);
public sealed record AppVerschiebenEingabe(DateOnly Datum, TimeOnly? Uhrzeit);
public sealed record AppLoeschenEingabe(bool Folgende);

// ---------------- Aktivitäten

public sealed record AppAnzahl(int Anzahl);
public sealed record AppZahlen(int Termine, int Aktivitaeten, int Aufgaben);

/// <summary>Art: "", notiz, telefonat, termin, aufgabe oder aenderung. Mit Kontakt oder Objekt auch dessen Änderungen.</summary>
public sealed record AppChronikFilter(string? Art, string? Person, DateOnly? Von, DateOnly? Bis, string? Q, int? KontaktId, int? ObjektId);

/// <summary>TerminId: Termine und Aufgaben haben in der App eine eigene Seite.</summary>
public sealed record AppAktivitaet(string Id, string Art, string Ton, string Tag, string Titel, string? Text, string Von, string Uhr, int? TerminId);
public sealed record AppAktivitaeten(bool Mehr, List<AppAktivitaet> Zeilen);

/// <summary>Ohne Alt steht nur der Wert da (angelegt oder gelöscht).</summary>
public sealed record AppWechsel(string Name, string? Alt, string Neu);
public sealed record AppQuelle(string Name, string? Info);
/// <summary>Ziel: Seite der App (kontakt, objekt, anfrage, suchprofil, termin, eintrag). Sonst Link ins CRM, falls es eine Seite gibt.</summary>
public sealed record AppDatensatz(string Name, string Info, string? Ziel, int Id, string? Link);

/// <summary>Notiz, Telefonat, Anfrage oder Änderung. AendernId nur, wenn die Person den Eintrag bearbeiten darf.</summary>
public sealed record AppEintrag(string Id, string Art, string Kopf, string Titel, string Wer, List<AppMarke> Marken, string TextTitel, string? Text, List<AppWechsel> Felder, AppQuelle? Quelle,
    int? KontaktId, string? KontaktName, string? Telefon, int? ObjektId, string? ObjektName, string? ObjektInfo, AppDatensatz? Datensatz, string? Angelegt,
    int? AendernId, AppEintragEingabe? Eingabe);

// ---------------- Suchprofile

public sealed record AppSuchprofil(int Id, int KontaktId, string Name, string Initialen, string Lage, string? Info, AppMarke Marke);
public sealed record AppSuchprofile(int Gesamt, bool Mehr, List<AppAuswahl> Preise, List<AppAuswahl> Klassen, List<AppSuchprofil> Zeilen);

/// <summary>Beträge als Ziffern mit Komma ("500000", "18,5"). Umkreis null = nur der Ort, Vermarktungsart null = beides.</summary>
public sealed record AppSuchprofilEingabe(int? Id, int? KontaktId, bool Aktiv, string? Vermarktungsart, List<string>? Orte, int? Umkreis, string? KaufpreisVon, string? KaufpreisBis,
    string? FlaecheVon, string? FlaecheBis, string? FaktorVon, string? FaktorBis, List<int>? MerkmalIds, List<int>? ObjektartIds, string? Bezeichnung, string? Notiz);
public sealed record AppSuchprofilFormular(AppSuchprofilEingabe Eingabe, string? KontaktName, List<int> Umkreise, List<AppAuswahl> Klassen, List<AppAuswahl> Strategien,
    List<AppAuswahl> Objektarten, bool Loeschbar, string? Angelegt);

public sealed record AppTreffer(int ObjektId, string Name, string Info, AppMarke Marke, bool Passt, string Grund);
public sealed record AppVorschau(string Titel, string Kurz, bool Gut, string? Hinweis, List<AppTreffer> Passend, List<AppTreffer> Daneben, List<string> Unbekannt);
public sealed record AppOrt(string Name, string Zusatz);
public sealed record AppOrte(List<AppOrt> Treffer, List<AppOrt> Regionen);

// ---------------- Benachrichtigungen

public sealed record AppHinweise(bool Web, bool PropertyCare, bool Widerrufe, bool Morgen, bool Aufgaben, bool Besuche, bool Nachtruhe, bool Sonntag);
public sealed record AppGeraetEingabe(string? Token, string? Vorher, AppHinweise? Einstellungen);
/// <param name="Aktiv">false: der Server kann noch keine Nachrichten senden.</param>
public sealed record AppGeraetStand(bool Aktiv, bool Care, AppHinweise Einstellungen);

/// <summary>Titel und Text fehlen bei der Übersicht am Morgen und der Testnachricht, die bildet die App selbst.</summary>
/// <param name="ZielId">null, wenn es nichts (mehr) zu öffnen gibt</param>
public sealed record AppHinweisZeile(long Id, string Typ, int? ZielId, string Tag, string Uhr, string? Titel, string? Text, bool Gelesen, Dictionary<string, string>? Daten);
public sealed record AppHinweisListe(int Ungelesen, bool Mehr, List<AppHinweisZeile> Zeilen);
/// <param name="Ziel">"anfrage" oder "termin", zusammen mit ZielId statt Id</param>
public sealed record AppGelesenEingabe(long? Id, string? Ziel, int? ZielId);
