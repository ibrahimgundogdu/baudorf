package de.baudorf.crm.daten

import kotlinx.serialization.Serializable

// Gegenstück zu src/Baudorf.Crm/Services/App/AppModelle.cs

const val STATUS_NEU = "Neu"
const val STATUS_IN_BEARBEITUNG = "In Bearbeitung"
const val STATUS_ERLEDIGT = "Erledigt"

@Serializable data class Marke(val text: String, val ton: String, val punkt: Boolean = false)
@Serializable data class Feld(val name: String, val wert: String)
@Serializable data class Auswahl(val id: Int, val name: String, val anzahl: Int)
@Serializable data class Gruppe<T>(val titel: String, val zeilen: List<T>)

@Serializable data class Ich(val name: String, val vorname: String, val initialen: String, val rolle: String, val bearbeiten: Boolean, val care: Boolean, val neu: Int)

@Serializable data class Anfrage(
    val id: Int, val name: String, val initialen: String, val zeit: String, val text: String, val status: String, val neu: Boolean,
    val marken: List<Marke>, val telefon: String? = null, val whatsApp: String? = null,
)

@Serializable data class Aufgabe(
    val id: Int, val titel: String, val bezug: String? = null, val faellig: String? = null, val ton: String, val erledigt: Boolean, val zustaendig: String? = null,
)

@Serializable data class Termin(val art: String, val id: Int, val titel: String, val info: String? = null, val zeit: String, val ton: String, val erledigt: Boolean)

@Serializable data class Heute(
    val datum: String, val neu: Int, val anfragen: List<Anfrage>, val termine: List<Termin>, val aufgabenOffen: Int, val aufgaben: List<Aufgabe>,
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
@Serializable data class Verweis(val id: Int, val name: String, val info: String? = null, val marke: Marke? = null, val telefon: String? = null)

@Serializable data class KontaktDetail(
    val id: Int, val name: String, val initialen: String, val untertitel: String? = null, val marken: List<Marke>, val warnung: String? = null,
    val telefon: String? = null, val whatsApp: String? = null, val email: String? = null,
    val verlauf: List<Verlauf>, val details: List<Feld>, val objekte: List<Verweis>, val suche: List<Gruppe<Feld>>,
)

@Serializable data class Objekt(
    val id: Int, val name: String, val info: String? = null, val preis: String, val flaeche: String? = null, val status: Marke? = null, val interessenten: Int,
)
@Serializable data class Objekte(val gesamt: Int, val status: List<Auswahl>, val zeilen: List<Objekt>)

@Serializable data class ObjektDetail(
    val id: Int, val name: String, val adresse: String, val karteMoeglich: Boolean, val marken: List<Marke>, val zahlen: List<Feld>,
    val beteiligte: List<Verweis>, val interessenten: List<Verweis>, val beschreibung: String? = null, val verlauf: List<Verlauf>,
)

@Serializable data class StatusEingabe(val status: String)
@Serializable data class NotizEingabe(val notiz: String)
@Serializable data class ErledigtEingabe(val erledigt: Boolean)
@Serializable data class AufgabeEingabe(
    val titel: String, val datum: String? = null, val uhrzeit: String? = null, val kontaktId: Int? = null, val objektId: Int? = null, val zustaendig: String? = null,
)
@Serializable data class EintragEingabe(val text: String, val anruf: Boolean, val kontaktId: Int? = null, val objektId: Int? = null)
