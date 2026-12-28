package de.baudorf.crm.daten

import kotlinx.serialization.Serializable

/** @param id je nach Liste die des Berichts, des Besuchs oder des Objekts */
@Serializable data class BesuchZeile(val id: Int, val name: String, val info: String, val zeit: String? = null)
@Serializable data class Besuche(val entwuerfe: List<BesuchZeile>, val geplant: List<BesuchZeile>, val objekte: List<BesuchZeile>)

@Serializable data class Angabe(val name: String, val wert: String)
/** @param id null: ohne Termin */
@Serializable data class Besuch(
    val id: Int? = null, val objektId: Int, val name: String, val adresse: String, val bild: Boolean, val wann: String? = null, val durch: String? = null, val schluessel: List<Angabe>,
    val wunsch: String? = null, val aufgaben: List<String>, val berichtId: Int? = null, val veroeffentlicht: Boolean = false,
)

@Serializable data class BesuchAufgabe(val id: Int, val text: String, val erledigt: Boolean)
/** @param zustand offen, ok oder mangel. @param inOrdnung Text, der beim Abhaken im Bericht steht. @param nameDe so steht der Punkt im Bericht */
@Serializable data class Punkt(val id: Int, val gruppe: String, val name: String, val zustand: String, val ergebnis: String, val inOrdnung: String, val nameDe: String)
@Serializable data class Zaehler(val art: String, val name: String, val einheit: String, val wert: String? = null, val zuletzt: Double? = null, val ueblich: Double? = null)
@Serializable data class Raum(val wert: String, val name: String)
/** @param id 0, solange die Aufnahme nur auf dem Telefon liegt */
@Serializable data class Foto(val id: Int, val clientId: String? = null, val raum: String, val zeit: Long, val punktId: Int? = null, val video: Boolean = false, val dauer: Int = 0)
@Serializable data class Empfaenger(val id: Int, val name: String)
@Serializable data class Kundenhinweis(val clientId: String, val titel: String, val text: String, val empfehlung: Boolean, val betrag: String? = null, val von: String? = null, val pdf: String? = null, val punktId: Int? = null)

/** beginnMs in Millisekunden seit 1970, Datum und Uhrzeiten in deutscher Ortszeit. */
@Serializable data class Bericht(
    val id: Int, val nummer: Int, val objektId: Int, val name: String, val bild: Boolean, val veroeffentlicht: Boolean, val beginnMs: Long, val datum: String, val beginn: String, val ende: String? = null,
    val zusammenfassung: String? = null, val innenTemperatur: String? = null, val luftfeuchte: String? = null, val witterung: String? = null, val durchgefuehrtVon: String, val wunsch: String? = null,
    val aufgaben: List<BesuchAufgabe>, val punkte: List<Punkt>, val zaehler: List<Zaehler>, val hinweise: List<Kundenhinweis>, val raeume: List<Raum>, val fotos: List<Foto>, val empfaenger: List<Empfaenger>,
)

/** Eine einzelne Änderung am Entwurf. art: feld, punkt, aufgabe, zaehler, raum, foto-weg, hinweis oder hinweis-weg. */
@Serializable data class Aenderung(val art: String, val name: String? = null, val wert: String? = null, val id: Int? = null, val clientId: String? = null, val hinweis: Kundenhinweis? = null) {
    /** Gleiche Stelle im Bericht: die neuere Änderung ersetzt die ältere. */
    val stelle: String get() = "${art.removeSuffix("-weg").replace("raum", "foto")}:${id ?: clientId ?: hinweis?.clientId ?: name}"
}

@Serializable data class VeroeffentlichenEingabe(val empfaenger: List<Int>)
@Serializable data class SchluesselZurueck(val id: Int, val name: String, val ort: String)
/** @param war war schon veröffentlicht, die Antwort beim ersten Mal kam nicht an */
@Serializable data class Veroeffentlicht(val benachrichtigt: List<String>, val fehlgeschlagen: List<String>, val war: Boolean, val naechster: String? = null, val schluessel: List<SchluesselZurueck>)
