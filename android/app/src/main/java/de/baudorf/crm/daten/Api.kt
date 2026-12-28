package de.baudorf.crm.daten

import de.baudorf.crm.BuildConfig
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import kotlinx.serialization.Serializable
import kotlinx.serialization.json.Json
import okhttp3.Cache
import okhttp3.HttpUrl.Companion.toHttpUrl
import okhttp3.MediaType.Companion.toMediaType
import okhttp3.OkHttpClient
import okhttp3.Request
import okhttp3.RequestBody.Companion.toRequestBody
import okhttp3.RequestBody
import okhttp3.RequestBody.Companion.asRequestBody
import okio.BufferedSink
import okio.source
import java.io.File
import java.io.IOException
import java.time.Duration

sealed class ApiFehler(ursache: Throwable? = null) : Exception(ursache) {
    class KeinNetz(ursache: Throwable? = null) : ApiFehler(ursache)
    class Abgemeldet : ApiFehler()
    class KeinZugriff : ApiFehler()
    class NichtGefunden : ApiFehler()

    /** Die Uhr des Geräts geht so falsch, dass die Anmeldung nicht geprüft werden kann. */
    class Uhrzeit : ApiFehler()

    /** Das CRM nimmt dieses Telefon oder diese Version so nicht an. @param stand code, gesperrt, person, abgemeldet oder update */
    class Telefon(val stand: String, val grund: String) : ApiFehler()

    /** @param grund fertiger Text des Servers in der gewählten Sprache */
    class Server(val code: Int, val grund: String?) : ApiFehler()
}

/** Schnittstelle des CRM unter /api/app. Texte kommen fertig übersetzt vom Server. */
class Api(
    private val netz: OkHttpClient, private val anmeldung: Anmeldung, private val telefon: Telefon,
    private val sprache: () -> String, bilder: File, private val abgelehnt: (ApiFehler.Telefon) -> Unit,
) {
    val json = Json { ignoreUnknownKeys = true; explicitNulls = false }

    // Fotos und Videos dürfen länger dauern als ein normaler Aufruf.
    private val langsam = netz.newBuilder().callTimeout(Duration.ZERO).readTimeout(Duration.ofMinutes(2)).writeTimeout(Duration.ofSeconds(60)).build()

    /** Fotos von baudorf.de: ohne Anmeldung, dafür auf dem Telefon zwischengespeichert. */
    private val website = netz.newBuilder().followRedirects(true).cache(Cache(bilder, 60L * 1024 * 1024)).build()

    /** Noch ohne Anmeldung: der Code ist der Nachweis. */
    suspend fun freischalten(eingabe: FreischaltenEingabe): Freigeschaltet {
        val anfrage = Request.Builder().url("${BuildConfig.CRM_URL}/api/app/freischalten").post(json.encodeToString(eingabe).toRequestBody(JSON)).koepfe(null).build()
        val (code, daten) = ausfuehren(anfrage, netz)
        val text = daten.decodeToString()
        if (code !in 200..299) throw ApiFehler.Server(code, grund(text)?.grund)
        return json.decodeFromString(text)
    }

    suspend fun telefon(eingabe: TelefonEingabe): TelefonStand = senden("telefon", eingabe)

    suspend fun ich(): Ich = holen("ich")
    suspend fun heute(): Heute = holen("heute")

    suspend fun eingang(filter: String, seite: Int = 1): Anfragen = holen("eingang", "filter" to filter, "seite" to "$seite")
    suspend fun anfrage(id: Int): AnfrageDetail = holen("eingang/$id")
    suspend fun anfrageStatus(id: Int, status: String): AnfrageDetail = senden("eingang/$id/status", StatusEingabe(status))
    suspend fun anfrageNotiz(id: Int, notiz: String): AnfrageDetail = senden("eingang/$id/notiz", NotizEingabe(notiz))

    suspend fun aufgaben(filter: String): Aufgaben = holen("aufgaben", "filter" to filter)
    suspend fun aufgabeErledigt(id: Int, erledigt: Boolean) { abrufen("aufgaben/$id/erledigt", json.encodeToString(ErledigtEingabe(erledigt))) }
    suspend fun aufgabeNeu(eingabe: AufgabeEingabe) { abrufen("aufgaben", json.encodeToString(eingabe)) }
    suspend fun eintragNeu(eingabe: EintragEingabe) { abrufen("eintraege", json.encodeToString(eingabe)) }
    suspend fun eintrag(id: String): Eintrag = holen("aktivitaeten/$id")
    suspend fun eintragAendern(id: Int, eingabe: EintragEingabe) { abrufen("eintraege/$id", json.encodeToString(eingabe)) }
    suspend fun eintragLoeschen(id: Int) { abrufen("eintraege/$id/loeschen", "{}") }
    suspend fun personen(): List<String> = holen("personen")

    suspend fun kalender(von: String, tage: Int, person: String): List<Tag> = holen("kalender", "von" to von, "tage" to "$tage", "person" to person)
    suspend fun termin(id: Int): TerminDetail = holen("kalender/$id")
    suspend fun terminArten(): List<TerminArt> = holen("kalender/arten")
    suspend fun terminSpeichern(eingabe: TerminEingabe) { abrufen("kalender", json.encodeToString(eingabe)) }
    suspend fun terminVerschieben(id: Int, datum: String, uhrzeit: String?) { abrufen("kalender/$id/verschieben", json.encodeToString(VerschiebenEingabe(datum, uhrzeit))) }
    suspend fun terminErledigt(id: Int, erledigt: Boolean) { abrufen("kalender/$id/erledigt", json.encodeToString(ErledigtEingabe(erledigt))) }
    suspend fun terminLoeschen(id: Int, folgende: Boolean) { abrufen("kalender/$id/loeschen", json.encodeToString(LoeschenEingabe(folgende))) }

    suspend fun kontakte(q: String, rolle: Int?, seite: Int = 1): Kontakte = holen("kontakte", "q" to q, "rolle" to rolle?.toString(), "seite" to "$seite")
    suspend fun kontakt(id: Int): KontaktDetail = holen("kontakte/$id")
    suspend fun objekte(q: String, status: Int?): Objekte = holen("objekte", "q" to q, "status" to status?.toString())
    suspend fun objekt(id: Int): ObjektDetail = holen("objekte/$id")

    suspend fun zahlen(): Zahlen = holen("zahlen")
    suspend fun aktivitaeten(seite: Int, vararg filter: Pair<String, String?>): Aktivitaeten = holen("aktivitaeten", "seite" to "$seite", *filter)
    suspend fun aktivitaetenAnzahl(vararg filter: Pair<String, String?>): Int = holen<Anzahl>("aktivitaeten/anzahl", *filter).anzahl
    suspend fun aktivitaetenPersonen(): List<String> = holen("aktivitaeten/personen")

    suspend fun suchprofile(tab: String, q: String, preis: Int?, klasse: Int?, seite: Int = 1): Suchprofile =
        holen("suchprofile", "tab" to tab, "q" to q, "preis" to preis?.toString(), "merkmal" to klasse?.toString(), "seite" to "$seite")
    suspend fun suchprofil(id: Int?): SuchprofilFormular = holen("suchprofile/${id ?: "neu"}")
    suspend fun suchprofilSpeichern(eingabe: SuchprofilEingabe) { abrufen("suchprofile", json.encodeToString(eingabe)) }
    suspend fun suchprofilVorschau(eingabe: SuchprofilEingabe): Vorschau = senden("suchprofile/vorschau", eingabe)
    suspend fun suchprofilLoeschen(id: Int) { abrufen("suchprofile/$id/loeschen", "{}") }
    suspend fun geraet(eingabe: GeraetEingabe): GeraetStand = senden("geraet", eingabe)
    suspend fun geraetProbe(eingabe: GeraetEingabe) { abrufen("geraet/probe", json.encodeToString(eingabe)) }
    suspend fun hinweise(ungelesen: Boolean, seite: Int): HinweisListe = holen("hinweise", "ungelesen" to "$ungelesen", "seite" to "$seite")

    /** null = alle. Antwort ist, was noch ungelesen ist. */
    suspend fun gelesen(eingabe: GelesenEingabe?): Int =
        json.decodeFromString<Anzahl>(if (eingabe == null) abrufen("hinweise/alle-gelesen", "{}") else abrufen("hinweise/gelesen", json.encodeToString(eingabe))).anzahl

    // Besuche und Berichte von Property Care
    suspend fun besuche(): Besuche = holen("care/besuche")
    suspend fun besuch(besuchId: Int?, objektId: Int?): Besuch = holen(if (besuchId != null) "care/besuche/$besuchId" else "care/objekte/$objektId")
    suspend fun besuchStarten(id: Int): Bericht = senden("care/besuche/$id/starten", emptyMap<String, String>())
    suspend fun ohneTerminStarten(objektId: Int): Bericht = senden("care/objekte/$objektId/starten", emptyMap<String, String>())
    suspend fun bericht(id: Int): Bericht = holen("care/berichte/$id")
    suspend fun berichtAendern(id: Int, a: Aenderung): Bericht = senden("care/berichte/$id/aenderung", a)
    suspend fun berichtVeroeffentlichen(id: Int, eingabe: VeroeffentlichenEingabe): Veroeffentlicht = senden("care/berichte/$id/veroeffentlichen", eingabe)
    suspend fun schluesselZurueck(id: Int) { abrufen("care/schluessel/$id/zurueck", "{}") }
    suspend fun angebotHochladen(bericht: Int, a: Anhang, datei: File) {
        rufen("care/berichte/$bericht/angebot", datei.asRequestBody(BYTES), langsam, "clientId" to a.hinweisId, "name" to a.name)
    }

    /** Bei einem Video steht das Standbild am Anfang, danach folgt das Video selbst. */
    suspend fun aufnahmeHochladen(bericht: Int, a: Aufnahme, bild: File, video: File?, fortschritt: (Int) -> Unit): Int = json.decodeFromString<Nummer>(
        rufen(
            "care/berichte/$bericht/aufnahme", Dateien(listOfNotNull(bild, video), fortschritt), langsam, "clientId" to a.clientId, "zeit" to "${a.zeit}", "raum" to a.raum, "punkt" to a.punktId?.toString(),
            "dauer" to if (video != null) "${a.dauer}" else null, "standbild" to if (video != null) "${bild.length()}" else null,
        ).decodeToString(),
    ).id

    /** Bild aus dem CRM, zum Beispiel "care/foto/12", oder mit voller Adresse von baudorf.de. Dorthin geht das Token nie mit. */
    suspend fun bild(pfad: String): ByteArray {
        if (!pfad.startsWith("https://")) return rufen(pfad, null, langsam)
        val (code, daten) = ausfuehren(Request.Builder().url(pfad).build(), website)
        if (code !in 200..299) throw ApiFehler.Server(code, null)
        return daten
    }

    suspend fun orte(q: String): Orte = holen("orte", "q" to q)

    private suspend inline fun <reified T> holen(pfad: String, vararg werte: Pair<String, String?>): T = json.decodeFromString(abrufen(pfad, null, *werte))
    private suspend inline fun <reified E, reified T> senden(pfad: String, eingabe: E): T = json.decodeFromString(abrufen(pfad, json.encodeToString(eingabe)))

    private suspend fun abrufen(pfad: String, daten: String?, vararg werte: Pair<String, String?>): String = rufen(pfad, daten?.toRequestBody(JSON), netz, *werte).decodeToString()

    private suspend fun rufen(pfad: String, inhalt: RequestBody?, netz: OkHttpClient, vararg werte: Pair<String, String?>): ByteArray {
        val url = "${BuildConfig.CRM_URL}/api/app/$pfad".toHttpUrl().newBuilder()
            .apply { werte.forEach { (name, wert) -> if (!wert.isNullOrBlank()) addQueryParameter(name, wert) } }.build()
        for (versuch in 0..1) {
            // Abgelehntes Token (z. B. nach einer Rollenänderung): einmal frisch holen, dann aufgeben.
            val token = anmeldung.token(erneuern = versuch > 0)
            val schluessel = telefon.schluessel
            val anfrage = Request.Builder().url(url).koepfe(schluessel)
                .header("Authorization", "Bearer $token")
                .apply { if (inhalt != null) post(inhalt) }.build()
            val (code, daten) = ausfuehren(anfrage, netz)
            when (code) {
                in 200..299 -> return daten
                401 -> continue
                403 -> throw ApiFehler.KeinZugriff()
                404 -> throw ApiFehler.NichtGefunden()
                423 -> {
                    val g = grund(daten.decodeToString())
                    val fehler = ApiFehler.Telefon(g?.stand.orEmpty(), g?.grund.orEmpty())
                    // Späte Antwort auf einen Schlüssel, der inzwischen ersetzt ist: nicht mehr darauf hören.
                    if (schluessel == telefon.schluessel) withContext(Dispatchers.Main.immediate) { abgelehnt(fehler) }
                    throw fehler
                }
                else -> throw ApiFehler.Server(code, grund(daten.decodeToString())?.grund)
            }
        }
        throw ApiFehler.KeinZugriff()
    }

    private suspend fun ausfuehren(anfrage: Request, netz: OkHttpClient): Pair<Int, ByteArray> = withContext(Dispatchers.IO) {
        try {
            netz.newCall(anfrage).execute().use { it.code to it.body.bytes() }
        } catch (e: IOException) {
            throw ApiFehler.KeinNetz(e)
        }
    }

    private fun Request.Builder.koepfe(schluessel: String?) = header("Accept-Language", sprache()).header("X-Baudorf-Version", "${BuildConfig.VERSION_CODE}")
        .apply { if (schluessel != null) header("X-Baudorf-Telefon", schluessel) }

    private fun grund(text: String) = runCatching { json.decodeFromString<Grund>(text) }.getOrNull()

    @Serializable
    private data class Grund(val grund: String, val stand: String? = null)

    @Serializable
    private data class Nummer(val id: Int)

    /** Mehrere Dateien hintereinander, mit Fortschritt in Prozent. */
    private class Dateien(private val dateien: List<File>, private val fortschritt: (Int) -> Unit) : RequestBody() {
        private val gesamt = dateien.sumOf { it.length() }
        override fun contentType() = BYTES
        override fun contentLength() = gesamt
        override fun writeTo(sink: BufferedSink) {
            var fertig = 0L
            dateien.forEach { datei ->
                datei.source().use { quelle ->
                    while (true) {
                        val n = quelle.read(sink.buffer, 64 * 1024)
                        if (n < 0) break
                        sink.emitCompleteSegments()
                        fertig += n
                        fortschritt((fertig * 100 / gesamt).toInt())
                    }
                }
            }
        }
    }

    private companion object {
        val BYTES = "application/octet-stream".toMediaType()
        val JSON = "application/json; charset=utf-8".toMediaType()
    }
}
