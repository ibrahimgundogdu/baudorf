package de.baudorf.crm.daten

import kotlinx.serialization.Serializable

// Gegenstück zu src/Baudorf.Crm/Services/App/AppModelle.cs

const val STATUS_NEU = "Neu"
const val STATUS_IN_BEARBEITUNG = "In Bearbeitung"
const val STATUS_ERLEDIGT = "Erledigt"

@Serializable data class Marke(val text: String, val ton: String, val punkt: Boolean = false)
@Serializable data class Feld(val name: String, val wert: String, val art: String? = null)
@Serializable data class Auswahl(val id: Int, val name: String, val anzahl: Int)
@Serializable data class Gruppe<T>(val titel: String, val zeilen: List<T>)

@Serializable data class Ich(val name: String, val vorname: String, val initialen: String, val rolle: String, val bearbeiten: Boolean, val care: Boolean, val neu: Int, val ungelesen: Int = 0)

@Serializable data class Anfrage(
    val id: Int, val name: String, val initialen: String, val zeit: String, val text: String, val status: String, val neu: Boolean,
    val marken: List<Marke>, val telefon: String? = null, val whatsApp: String? = null,
)

@Serializable data class Aufgabe(
    val id: Int, val titel: String, val bezug: String? = null, val faellig: String? = null, val ton: String, val erledigt: Boolean, val zustaendig: String? = null,
)

/** @param link Seite im CRM für Einträge aus Property Care, die App hat dafür noch keine eigene. */
@Serializable data class Termin(
    val art: String, val id: Int, val titel: String, val info: String? = null, val zeit: String, val ton: String, val erledigt: Boolean,
    val ganztags: Boolean = false, val erinnert: Boolean = false, val link: String? = null,
)
@Serializable data class Tag(val datum: String, val eintraege: List<Termin>)
@Serializable data class TerminArt(val id: Int, val name: String, val haupt: Boolean)

@Serializable data class TerminDetail(
    val id: Int, val aufgabe: Boolean, val titel: String, val zeit: String, val marken: List<Marke>, val erledigt: Boolean,
    val kontaktId: Int? = null, val kontaktName: String? = null, val telefon: String? = null,
    val objektId: Int? = null, val objektName: String? = null, val objektInfo: String? = null, val ort: String? = null, val route: String? = null,
    val erinnerungVorbei: Boolean, val zustaendig: String? = null, val serie: String? = null, val folgende: Int, val loeschbar: Boolean, val notiz: String? = null,
    val eingabe: TerminEingabe,
)

@Serializable data class Heute(
    val datum: String, val neu: Int, val anfragen: List<Anfrage>, val termine: List<Termin>, val aufgabenOffen: Int, val aufgaben: List<Aufgabe>, val ungelesen: Int = 0,
)

@Serializable data class Anfragen(val offen: Int, val neu: Int, val care: Boolean, val mehr: Boolean, val zeilen: List<Anfrage>)

@Serializable data class AnfrageDetail(
    val id: Int, val name: String, val initialen: String, val untertitel: String, val status: String, val marken: List<Marke>,
    val warnung: String? = null, val betreff: String? = null, val nachricht: String, val felder: List<Feld>, val angaben: List<Feld>,
    val telefon: String? = null, val whatsApp: String? = null, val email: String? = null, val antwortBetreff: String, val link: String? = null,
    val kontaktId: Int? = null, val kontaktName: String? = null, val kontaktNeu: Boolean, val notiz: String? = null, val zustaendig: String? = null,
)

@Serializable data class Aufgaben(val meine: Int, val alle: Int, val gruppen: List<Gruppe<Aufgabe>>)

@Serializable data class Kontakt(val id: Int, val name: String, val initialen: String, val info: String? = null, val marke: Marke? = null, val telefon: String? = null)
@Serializable data class Kontakte(val gesamt: Int, val mehr: Boolean, val rollen: List<Auswahl>, val zeilen: List<Kontakt>)

@Serializable data class Verlauf(val art: String, val titel: String, val text: String? = null, val wer: String? = null, val zeit: String)
@Serializable data class Verweis(val id: Int, val name: String, val info: String? = null, val marke: Marke? = null, val telefon: String? = null, val bild: String? = null)

@Serializable data class KontaktDetail(
    val id: Int, val name: String, val initialen: String, val untertitel: String? = null, val marken: List<Marke>, val warnung: String? = null,
    val telefon: String? = null, val whatsApp: String? = null, val email: String? = null,
    val verlauf: List<Verlauf>, val details: List<Feld>, val objekte: List<Verweis>, val suche: List<Gruppe<Feld>>,
    val angaben: List<Gruppe<Feld>> = emptyList(), val merkmale: List<String> = emptyList(), val personen: List<Verweis> = emptyList(), val vorgaenge: List<Verweis> = emptyList(),
)

@Serializable data class Objekt(
    val id: Int, val name: String, val info: String? = null, val preis: String, val flaeche: String? = null, val status: Marke? = null, val interessenten: Int, val adresse: String? = null, val bild: String? = null,
)
@Serializable data class Objekte(val gesamt: Int, val status: List<Auswahl>, val zeilen: List<Objekt>)

@Serializable data class ObjektDetail(
    val id: Int, val name: String, val adresse: String, val karteMoeglich: Boolean, val marken: List<Marke>, val zahlen: List<Feld>,
    val beteiligte: List<Verweis>, val interessenten: List<Verweis>, val beschreibung: String? = null, val verlauf: List<Verlauf>,
    /** Fotos liegen öffentlich auf baudorf.de, deshalb volle Adressen. */
    val fotos: List<String> = emptyList(), val angaben: List<Gruppe<Feld>> = emptyList(), val texte: List<Feld> = emptyList(), val merkmale: List<String> = emptyList(),
    val website: String? = null, val video: String? = null,
)

@Serializable data class StatusEingabe(val status: String)
@Serializable data class NotizEingabe(val notiz: String)
@Serializable data class ErledigtEingabe(val erledigt: Boolean)
@Serializable data class AufgabeEingabe(
    val titel: String, val datum: String? = null, val uhrzeit: String? = null, val kontaktId: Int? = null, val objektId: Int? = null, val zustaendig: String? = null,
)
/** Uhrzeiten als HH:mm(:ss), Datum als JJJJ-MM-TT. Ohne id entsteht ein neuer Eintrag. */
@Serializable data class TerminEingabe(
    val id: Int? = null, val aufgabe: Boolean = false, val kategorieId: Int? = null, val titel: String? = null,
    val datum: String? = null, val von: String? = null, val bis: String? = null, val kontaktId: Int? = null, val objektId: Int? = null, val dealId: Int? = null,
    val ort: String? = null, val zustaendig: String? = null, val erinnerungen: List<Int> = emptyList(), val notiz: String? = null,
    val wiederholung: String? = null, val wiederholungBis: String? = null,
)
@Serializable data class VerschiebenEingabe(val datum: String, val uhrzeit: String?)
@Serializable data class LoeschenEingabe(val folgende: Boolean)
@Serializable data class EintragEingabe(val text: String, val anruf: Boolean, val kontaktId: Int? = null, val objektId: Int? = null)

// ---------------- Aktivitäten

@Serializable data class Anzahl(val anzahl: Int)
@Serializable data class Zahlen(val termine: Int, val aktivitaeten: Int, val aufgaben: Int)

/** @param terminId Termine und Aufgaben haben ihre eigene Seite. */
@Serializable data class Aktivitaet(val id: String, val art: String, val ton: String, val tag: String, val titel: String, val text: String? = null, val von: String, val uhr: String, val terminId: Int? = null)
@Serializable data class Aktivitaeten(val mehr: Boolean, val zeilen: List<Aktivitaet>)

/** Ohne alt steht nur der Wert da (angelegt oder gelöscht). */
@Serializable data class Wechsel(val name: String, val alt: String? = null, val neu: String)
@Serializable data class Quelle(val name: String, val info: String? = null)
@Serializable data class Datensatz(val name: String, val info: String, val ziel: String? = null, val id: Int, val link: String? = null)

@Serializable data class Eintrag(
    val id: String, val art: String, val kopf: String, val titel: String, val wer: String, val marken: List<Marke>, val textTitel: String, val text: String? = null,
    val felder: List<Wechsel>, val quelle: Quelle? = null, val kontaktId: Int? = null, val kontaktName: String? = null, val telefon: String? = null,
    val objektId: Int? = null, val objektName: String? = null, val objektInfo: String? = null, val datensatz: Datensatz? = null, val angelegt: String? = null,
    val aendernId: Int? = null, val eingabe: EintragEingabe? = null,
)

// ---------------- Suchprofile

@Serializable data class Suchprofil(val id: Int, val kontaktId: Int, val name: String, val initialen: String, val lage: String, val info: String? = null, val marke: Marke)
@Serializable data class Suchprofile(val gesamt: Int, val mehr: Boolean, val preise: List<Auswahl>, val klassen: List<Auswahl>, val zeilen: List<Suchprofil>)

/** Beträge als Ziffern mit Komma. umkreis null = nur der Ort, vermarktungsart null = beides. */
@Serializable data class SuchprofilEingabe(
    val id: Int? = null, val kontaktId: Int? = null, val aktiv: Boolean, val vermarktungsart: String? = null, val orte: List<String> = emptyList(), val umkreis: Int? = null,
    val kaufpreisVon: String? = null, val kaufpreisBis: String? = null, val flaecheVon: String? = null, val flaecheBis: String? = null, val faktorVon: String? = null, val faktorBis: String? = null,
    val merkmalIds: List<Int> = emptyList(), val objektartIds: List<Int> = emptyList(), val bezeichnung: String? = null, val notiz: String? = null,
)
@Serializable data class SuchprofilFormular(
    val eingabe: SuchprofilEingabe, val kontaktName: String? = null, val umkreise: List<Int>, val klassen: List<Auswahl>, val strategien: List<Auswahl>, val objektarten: List<Auswahl>,
    val loeschbar: Boolean, val angelegt: String? = null,
)
@Serializable data class Treffer(val objektId: Int, val name: String, val info: String, val marke: Marke, val passt: Boolean, val grund: String)
@Serializable data class Vorschau(val titel: String, val kurz: String, val gut: Boolean, val hinweis: String? = null, val passend: List<Treffer>, val daneben: List<Treffer>, val unbekannt: List<String>)
@Serializable data class Ort(val name: String, val zusatz: String)
@Serializable data class Orte(val treffer: List<Ort>, val regionen: List<Ort>)

@Serializable data class HinweisWahl(
    val web: Boolean, val propertyCare: Boolean, val widerrufe: Boolean, val morgen: Boolean, val aufgaben: Boolean, val besuche: Boolean, val nachtruhe: Boolean, val sonntag: Boolean,
)
/** @param vorher frühere Adresse des Geräts, damit die Einstellungen mitkommen */
@Serializable data class GeraetEingabe(val token: String, val vorher: String? = null, val einstellungen: HinweisWahl? = null)
@Serializable data class GeraetStand(val aktiv: Boolean, val care: Boolean, val einstellungen: HinweisWahl)

/** titel und text fehlen bei der Übersicht am Morgen und der Testnachricht. zielId null: nichts (mehr) zu öffnen. */
@Serializable data class HinweisZeile(val id: Long, val typ: String, val zielId: Int? = null, val tag: String, val uhr: String, val titel: String? = null, val text: String? = null, val gelesen: Boolean, val daten: Map<String, String>? = null)
@Serializable data class HinweisListe(val ungelesen: Int, val mehr: Boolean, val zeilen: List<HinweisZeile>)
/** Ein Hinweis über id, oder alle zu einem ziel ("anfrage", "termin") mit zielId. */
@Serializable data class GelesenEingabe(val id: Long? = null, val ziel: String? = null, val zielId: Int? = null)

@Serializable data class FreischaltenEingabe(val code: String, val vorher: String?, val modell: String, val android: String, val version: String)
@Serializable data class Freigeschaltet(val schluessel: String, val name: String)
/** @param wartend Aufnahmen, die noch nicht gesendet sind */
@Serializable data class TelefonEingabe(val modell: String, val android: String, val version: String, val mitteilungen: Boolean, val wartend: Int, val geoeffnet: Boolean, val angemeldet: Boolean)
/** @param groesse fertiger Text, zum Beispiel "5 MB" */
@Serializable data class NeueVersion(val code: Int, val name: String, val groesse: String, val bytes: Long, val sha256: String, val pfad: String, val neuerungen: List<String> = emptyList())
@Serializable data class TelefonStand(val pflicht: Boolean, val neu: NeueVersion? = null)
