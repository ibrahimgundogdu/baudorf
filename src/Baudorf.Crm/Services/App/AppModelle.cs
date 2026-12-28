namespace Baudorf.Crm.Services.App;

// Antworten für die Android-App. Texte sind fertig formatiert und übersetzt (Accept-Language),
// gespeicherte Werte wie der Status bleiben deutsch, damit die App damit arbeiten kann.

/// <summary>Farbiges Schild. Ton: gray, blue, green, amber, gold, violet oder red.</summary>
public sealed record AppMarke(string Text, string Ton, bool Punkt = false);

public sealed record AppIch(string Name, string Vorname, string Initialen, string Rolle, bool Bearbeiten, bool Care, int Neu);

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

public sealed record AppHeute(string Datum, int Neu, List<AppAnfrage> Anfragen, List<AppTermin> Termine, int AufgabenOffen, List<AppAufgabe> Aufgaben);

public sealed record AppAnfragen(int Offen, int Neu, bool Care, bool Mehr, List<AppAnfrage> Zeilen);

public sealed record AppFeld(string Name, string Wert);

public sealed record AppAnfrageDetail(int Id, string Name, string Initialen, string Untertitel, string Status, List<AppMarke> Marken,
    string? Warnung, string? Betreff, string Nachricht, List<AppFeld> Felder, List<AppFeld> Angaben, string? Telefon, string? WhatsApp, string? Email,
    string AntwortBetreff, string? Link, int? KontaktId, string? KontaktName, bool KontaktNeu, string? Notiz, string? Zustaendig);

public sealed record AppGruppe<T>(string Titel, List<T> Zeilen);

public sealed record AppAufgaben(int Meine, int Alle, List<AppGruppe<AppAufgabe>> Gruppen);

public sealed record AppAuswahl(int Id, string Name, int Anzahl);

public sealed record AppKontakt(int Id, string Name, string Initialen, string? Info, AppMarke? Marke, string? Telefon);

public sealed record AppKontakte(int Gesamt, bool Mehr, List<AppAuswahl> Rollen, List<AppKontakt> Zeilen);

public sealed record AppVerlauf(string Art, string Titel, string? Text, string? Wer, string Zeit);

public sealed record AppVerweis(int Id, string Name, string? Info, AppMarke? Marke, string? Telefon = null);

public sealed record AppKontaktDetail(int Id, string Name, string Initialen, string? Untertitel, List<AppMarke> Marken, string? Warnung,
    string? Telefon, string? WhatsApp, string? Email, List<AppVerlauf> Verlauf, List<AppFeld> Details, List<AppVerweis> Objekte, List<AppGruppe<AppFeld>> Suche);

public sealed record AppObjekt(int Id, string Name, string? Info, string Preis, string? Flaeche, AppMarke? Status, int Interessenten, string? Adresse);

public sealed record AppObjekte(int Gesamt, List<AppAuswahl> Status, List<AppObjekt> Zeilen);

public sealed record AppObjektDetail(int Id, string Name, string Adresse, bool KarteMoeglich, List<AppMarke> Marken, List<AppFeld> Zahlen,
    List<AppVerweis> Beteiligte, List<AppVerweis> Interessenten, string? Beschreibung, List<AppVerlauf> Verlauf);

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
