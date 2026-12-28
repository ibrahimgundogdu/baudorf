package de.baudorf.crm.daten

import android.content.Context
import android.net.ConnectivityManager
import android.net.Network
import android.net.NetworkCapabilities
import android.util.AtomicFile
import android.util.Log
import androidx.core.content.edit
import androidx.work.BackoffPolicy
import androidx.work.Constraints
import androidx.work.CoroutineWorker
import androidx.work.ExistingWorkPolicy
import androidx.work.NetworkType
import androidx.work.OneTimeWorkRequestBuilder
import androidx.work.WorkManager
import androidx.work.WorkerParameters
import de.baudorf.crm.CrmApp
import java.io.File
import java.util.UUID
import java.util.concurrent.TimeUnit
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.launch
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import kotlinx.coroutines.withContext
import kotlinx.serialization.Serializable
import kotlinx.serialization.json.Json

/** Änderung, die noch nicht im CRM ist. nr unterscheidet zwei Änderungen an derselben Stelle. */
@Serializable data class Offen(val nr: Long, val aenderung: Aenderung)

/** Foto oder Video, das noch auf dem Telefon liegt. @param fehler das CRM hat die Datei abgelehnt */
@Serializable data class Aufnahme(
    val clientId: String, val raum: String, val zeit: Long, val punktId: Int? = null, val video: Boolean = false, val dauer: Int = 0, val bytes: Long, val fehler: String? = null,
)

/** Angebot als PDF zu einem Hinweis. */
@Serializable data class Anhang(val hinweisId: String, val name: String, val datei: String, val bytes: Long)

/**
 * Ein begonnener Bericht: letzter Stand des CRM und alles, was danach auf dem Telefon dazukam.
 * @param abgelehnt Meldungen des CRM zu Änderungen, die es nicht angenommen hat
 * @param weg der Bericht wurde im CRM gelöscht
 */
@Serializable data class Entwurf(
    val server: Bericht, val offen: List<Offen> = emptyList(), val aufnahmen: List<Aufnahme> = emptyList(), val anhaenge: List<Anhang> = emptyList(),
    val abgelehnt: List<String> = emptyList(), val weg: Boolean = false,
) {
    /** So, wie die Person den Bericht sieht: mit allen Änderungen, auch den noch nicht gesendeten. */
    val sicht: Bericht by lazy {
        var b = offen.fold(server) { b, o -> b.mit(o.aenderung) }
        b = b.copy(
            fotos = (b.fotos + aufnahmen.map { Foto(0, it.clientId, it.raum, it.zeit, it.punktId, it.video, it.dauer) }).distinctBy { it.clientId ?: it.id },
            hinweise = b.hinweise.map { h -> anhaenge.find { it.hinweisId == h.clientId }?.let { h.copy(pdf = it.name) } ?: h },
        )
        b
    }
    val fertig: Boolean get() = offen.isEmpty() && aufnahmen.isEmpty() && anhaenge.isEmpty()
}

private fun Bericht.mit(a: Aenderung): Bericht = when (a.art) {
    "feld" -> when (a.name) {
        "Zusammenfassung" -> copy(zusammenfassung = a.wert)
        "InnenTemperatur" -> copy(innenTemperatur = a.wert)
        "Luftfeuchte" -> copy(luftfeuchte = a.wert)
        "Witterung" -> copy(witterung = a.wert)
        "DurchgefuehrtVon" -> copy(durchgefuehrtVon = a.wert.orEmpty())
        "Beginn" -> copy(beginn = a.wert ?: beginn)
        "Ende" -> copy(ende = a.wert)
        else -> this
    }
    "punkt" -> copy(punkte = punkte.map { if (it.id == a.id) it.copy(zustand = a.name ?: "offen", ergebnis = a.wert.orEmpty()) else it })
    "aufgabe" -> copy(aufgaben = aufgaben.map { if (it.id == a.id) it.copy(erledigt = a.wert == "true") else it })
    "zaehler" -> copy(zaehler = zaehler.map { if (it.art == a.name) it.copy(wert = a.wert) else it })
    "raum" -> copy(fotos = fotos.map { if (it.clientId == a.clientId) it.copy(raum = a.wert.orEmpty()) else it })
    "foto-weg" -> copy(fotos = fotos.filter { it.clientId != a.clientId })
    "hinweis" -> a.hinweis.let { h -> if (h == null) this else copy(hinweise = if (hinweise.any { it.clientId == h.clientId }) hinweise.map { if (it.clientId == h.clientId) h else it } else hinweise + h) }
    "hinweis-weg" -> copy(hinweise = hinweise.filter { it.clientId != a.clientId })
    else -> this
}

/**
 * Berichte, die gerade entstehen. Alles landet zuerst auf dem Telefon und geht von dort ins CRM, sobald es Empfang gibt.
 * Der Stand wird nur auf dem Haupt-Thread geändert, gesendet wird immer nur von einer Stelle.
 */
class Berichte(private val app: CrmApp, private val scope: CoroutineScope) {
    private val json = Json { ignoreUnknownKeys = true; explicitNulls = false }
    // Android sichert diesen Ordner nicht.
    private val ordner = File(app.noBackupFilesDir, "berichte")
    private val gemerkt = app.getSharedPreferences("berichte", Context.MODE_PRIVATE)
    private val platte = Dispatchers.IO.limitedParallelism(1)
    private val sendet = Mutex()
    private var job: Job? = null

    private val _alle = MutableStateFlow<Map<Int, Entwurf>>(emptyMap())
    val alle = _alle.asStateFlow()

    /** Gelesen, was beim letzten Mal auf dem Telefon lag. */
    private val gelesen = CompletableDeferred<Unit>()

    /** Prozent je Aufnahme, die gerade hochlädt. */
    val fortschritt = MutableStateFlow<Map<String, Int>>(emptyMap())
    val nurWlan = MutableStateFlow(gemerkt.getBoolean(NUR_WLAN, true))
    val internet = MutableStateFlow(true)
    @Volatile private var ungetaktet = false

    init {
        scope.launch {
            _alle.value = withContext(platte) { lesen() }
            gelesen.complete(Unit)
            if (wartend > 0) anstossen()
        }
        val netz = app.getSystemService(ConnectivityManager::class.java)
        internet.value = netz.activeNetwork != null
        runCatching {
            netz.registerDefaultNetworkCallback(object : ConnectivityManager.NetworkCallback() {
                override fun onCapabilitiesChanged(network: Network, c: NetworkCapabilities) {
                    val da = c.hasCapability(NetworkCapabilities.NET_CAPABILITY_VALIDATED)
                    val frei = c.hasCapability(NetworkCapabilities.NET_CAPABILITY_NOT_METERED)
                    val besser = (da && !internet.value) || (frei && !ungetaktet)
                    ungetaktet = frei
                    internet.value = da
                    if (besser) scope.launch { if (wartend > 0) anstossen() }
                }
                override fun onLost(network: Network) { internet.value = false; ungetaktet = false }
            })
        }
    }

    /** Aufnahmen, die noch nur auf dem Telefon liegen. */
    val wartend: Int get() = _alle.value.values.sumOf { it.aufnahmen.size }

    /** Alles, was noch nicht im CRM ist. */
    private val unfertig: Boolean get() = _alle.value.values.any { !it.weg && !it.fertig }

    suspend fun bereit() = gelesen.await()

    fun ordner(bericht: Int) = File(ordner, "$bericht")

    /** Foto oder Standbild auf dem Telefon. Bleibt dort, bis der Bericht abgeschlossen ist. */
    fun bild(bericht: Int, clientId: String?): File? = clientId?.let { File(ordner(bericht), "$it.jpg") }
    fun video(bericht: Int, clientId: String) = File(ordner(bericht), "$clientId.mp4")

    private fun lesen(): Map<Int, Entwurf> = ordner.listFiles().orEmpty().mapNotNull { o ->
        try {
            json.decodeFromString<Entwurf>(AtomicFile(File(o, STAND)).readFully().decodeToString())
        } catch (e: Exception) {
            // Nicht löschen: vielleicht liegen noch Aufnahmen darin.
            Log.w("Berichte", "Stand ${o.name} nicht lesbar", e)
            null
        }
    }.associateBy { it.server.id }

    // ---------------- Stand ändern

    private fun aendern(bericht: Int, tun: (Entwurf) -> Entwurf) {
        val alt = _alle.value[bericht] ?: return
        val neu = tun(alt)
        if (neu != alt) ablegen(neu)
    }

    private fun ablegen(e: Entwurf) {
        _alle.value += e.server.id to e
        scope.launch(platte) {
            // Zwischenstände überspringen, der letzte zählt.
            if (_alle.value[e.server.id] !== e) return@launch
            val datei = AtomicFile(File(ordner(e.server.id).apply { mkdirs() }, STAND))
            val strom = datei.startWrite()
            try {
                strom.write(json.encodeToString(e).encodeToByteArray())
                datei.finishWrite(strom)
            } catch (x: Exception) {
                datei.failWrite(strom)
                Log.e("Berichte", "Stand ${e.server.id} nicht gespeichert", x)
            }
        }
    }

    private fun entfernen(bericht: Int) {
        _alle.value -= bericht
        scope.launch(platte) { if (bericht !in _alle.value) ordner(bericht).deleteRecursively() }
    }

    /** Neuer Stand vom CRM, die eigenen Änderungen bleiben. */
    private fun uebernehmen(b: Bericht) = ablegen(_alle.value[b.id]?.copy(server = b, weg = false) ?: Entwurf(b))

    fun aendern(bericht: Int, a: Aenderung) {
        aendern(bericht) { e ->
            val wartet = e.aufnahmen.any { it.clientId == a.clientId }
            when {
                // Noch nicht gesendet: direkt an der Aufnahme ändern.
                a.art == "raum" && wartet -> e.copy(aufnahmen = e.aufnahmen.map { if (it.clientId == a.clientId) it.copy(raum = a.wert.orEmpty()) else it })
                a.art == "foto-weg" && wartet -> e.copy(aufnahmen = e.aufnahmen.filter { it.clientId != a.clientId })
                else -> e.copy(
                    offen = e.offen.filter { it.aenderung.stelle != a.stelle } + Offen(System.nanoTime(), a),
                    anhaenge = if (a.art == "hinweis-weg" || (a.art == "hinweis" && a.hinweis?.empfehlung == false)) e.anhaenge.filter { it.hinweisId != (a.clientId ?: a.hinweis?.clientId) } else e.anhaenge,
                )
            }
        }
        if (a.art == "foto-weg" && a.clientId != null) scope.launch(platte) { bild(bericht, a.clientId)?.delete(); video(bericht, a.clientId).delete() }
        anstossen()
    }

    /** Die Datei liegt schon als clientId.jpg (und .mp4) im Ordner des Berichts. */
    fun aufnehmen(bericht: Int, a: Aufnahme) {
        aendern(bericht) { it.copy(aufnahmen = it.aufnahmen + a) }
        anstossen()
    }

    fun anhaengen(bericht: Int, a: Anhang) {
        aendern(bericht) { e -> e.copy(anhaenge = e.anhaenge.filter { it.hinweisId != a.hinweisId } + a) }
        anstossen()
    }

    fun gelesen(bericht: Int) = aendern(bericht) { it.copy(abgelehnt = emptyList()) }

    fun nurWlan(an: Boolean) {
        nurWlan.value = an
        gemerkt.edit { putBoolean(NUR_WLAN, an) }
        WorkManager.getInstance(app).cancelUniqueWork(ARBEIT_VIDEOS)
        anstossen()
    }

    /** Neuer Versuch auf Knopfdruck, auch für abgelehnte Dateien. */
    fun nochmal() {
        _alle.value.values.forEach { e -> if (e.aufnahmen.any { it.fehler != null }) aendern(e.server.id) { x -> x.copy(aufnahmen = x.aufnahmen.map { it.copy(fehler = null) }) } }
        anstossen()
    }

    fun verwerfen(bericht: Int) = entfernen(bericht)

    // ---------------- Vom CRM holen

    suspend fun besuche(): Besuche {
        bereit()
        val b = app.api.besuche()
        // Im Büro veröffentlicht oder gelöscht und hier nichts mehr offen: auf dem Telefon aufräumen.
        val da = b.entwuerfe.map { it.id }.toSet()
        _alle.value.values.filter { it.server.id !in da && it.fertig && (it.server.veroeffentlicht || it.abgelehnt.isEmpty()) }.forEach { entfernen(it.server.id) }
        return b
    }

    suspend fun starten(besuchId: Int?, objektId: Int): Int {
        bereit()
        val b = if (besuchId != null) app.api.besuchStarten(besuchId) else app.api.ohneTerminStarten(objektId)
        uebernehmen(b)
        return b.id
    }

    /** Frischer Stand. Wartet, bis gerade laufende Änderungen durch sind, sonst käme ein älterer Stand zurück. */
    suspend fun auffrischen(bericht: Int) {
        bereit()
        sendet.withLock {
            try {
                uebernehmen(app.api.bericht(bericht))
            } catch (e: ApiFehler.NichtGefunden) {
                geloescht(bericht)
                throw e
            }
        }
    }

    private fun geloescht(bericht: Int) {
        val e = _alle.value[bericht] ?: return
        if (e.fertig) entfernen(bericht) else aendern(bericht) { it.copy(weg = true) }
    }

    suspend fun veroeffentlichen(bericht: Int, empfaenger: List<Int>): Veroeffentlicht {
        // Erst müssen alle Angaben im CRM sein. Aufnahmen dürfen später nachkommen.
        sendet.withLock { aenderungenSenden(bericht) }
        val e = _alle.value[bericht]
        if (e != null && (e.abgelehnt.isNotEmpty() || e.offen.isNotEmpty())) throw ApiFehler.Server(400, e.abgelehnt.firstOrNull())
        return sendet.withLock {
            val v = app.api.berichtVeroeffentlichen(bericht, VeroeffentlichenEingabe(empfaenger))
            aendern(bericht) { it.copy(server = it.server.copy(veroeffentlicht = true)) }
            if (_alle.value[bericht]?.fertig == true) entfernen(bericht)
            v
        }
    }

    // ---------------- Ins CRM senden

    /** Bald senden, solange die App läuft. Android übernimmt, wenn sie beendet wird oder erst später Empfang da ist. */
    fun anstossen() {
        job?.cancel()
        job = scope.launch {
            delay(600)
            // Einmal begonnen, läuft es zu Ende. Eine neue Änderung stößt den nächsten Durchgang an.
            scope.launch { senden() }
            if (unfertig) planen()
        }
    }

    private fun planen() {
        fun arbeit(name: String, netz: NetworkType) = WorkManager.getInstance(app).enqueueUniqueWork(
            name, ExistingWorkPolicy.KEEP,
            OneTimeWorkRequestBuilder<Sender>().setConstraints(Constraints.Builder().setRequiredNetworkType(netz).build())
                .setBackoffCriteria(BackoffPolicy.EXPONENTIAL, 30, TimeUnit.SECONDS).build(),
        )
        arbeit(ARBEIT, NetworkType.CONNECTED)
        if (nurWlan.value && _alle.value.values.any { e -> e.aufnahmen.any { it.video } }) arbeit(ARBEIT_VIDEOS, NetworkType.UNMETERED)
    }

    private fun videosErlaubt() = !nurWlan.value || app.getSystemService(ConnectivityManager::class.java).let { n ->
        n.getNetworkCapabilities(n.activeNetwork)?.hasCapability(NetworkCapabilities.NET_CAPABILITY_NOT_METERED) == true
    }

    /** true: alles gesendet, was gerade gesendet werden darf. false: später noch einmal versuchen. */
    suspend fun senden(): Boolean {
        bereit()
        if (!unfertig) return true
        if (!app.anmeldung.angemeldet.value || app.telefon.zugang.value != Zugang.Frei) return true
        return sendet.withLock {
            try {
                // Zuerst die Angaben, dann Fotos, Videos zum Schluss.
                for (id in _alle.value.keys.toList()) aenderungenSenden(id)
                for (id in _alle.value.keys.toList()) aufnahmenSenden(id, videos = false)
                for (id in _alle.value.keys.toList()) aufnahmenSenden(id, videos = true)
                true
            } catch (e: CancellationException) {
                throw e
            } catch (e: ApiFehler) {
                Log.i("Berichte", "Senden unterbrochen: ${e.javaClass.simpleName}")
                false
            }
        }
    }

    private suspend fun aenderungenSenden(bericht: Int) {
        while (true) {
            val e = _alle.value[bericht]?.takeIf { !it.weg } ?: return
            val o = e.offen.firstOrNull() ?: break
            try {
                val b = app.api.berichtAendern(bericht, o.aenderung)
                aendern(bericht) { it.copy(server = b, offen = it.offen.filter { x -> x.nr != o.nr }) }
            } catch (_: ApiFehler.NichtGefunden) {
                return geloescht(bericht)
            } catch (x: ApiFehler.Server) {
                if (x.code !in 400..499 || x.code == 429 || x.code == 408) throw x
                aendern(bericht) { it.copy(offen = it.offen.filter { y -> y.nr != o.nr }, abgelehnt = (it.abgelehnt + (x.grund ?: "${o.aenderung.name ?: o.aenderung.art}: ${x.code}")).distinct()) }
            }
        }
        while (true) {
            val e = _alle.value[bericht]?.takeIf { !it.weg } ?: return
            val a = e.anhaenge.firstOrNull() ?: return
            val datei = File(ordner(bericht), a.datei)
            fun erledigt(grund: String?) {
                aendern(bericht) { it.copy(anhaenge = it.anhaenge - a, abgelehnt = if (grund == null) it.abgelehnt else (it.abgelehnt + grund).distinct()) }
                scope.launch(platte) { datei.delete() }
            }
            try {
                if (datei.exists()) app.api.angebotHochladen(bericht, a, datei)
                erledigt(null)
                uebernehmen(app.api.bericht(bericht))
            } catch (_: ApiFehler.NichtGefunden) {
                erledigt(null)
            } catch (x: ApiFehler.Server) {
                if (x.code !in 400..499 || x.code == 429 || x.code == 408) throw x
                erledigt(x.grund ?: a.name)
            }
        }
    }

    private suspend fun aufnahmenSenden(bericht: Int, videos: Boolean) {
        while (true) {
            // Vor jedem Video neu prüfen, das WLAN kann inzwischen weg sein.
            if (videos && !videosErlaubt()) return
            val e = _alle.value[bericht]?.takeIf { !it.weg } ?: return
            val a = e.aufnahmen.firstOrNull { it.video == videos && it.fehler == null } ?: return
            val bild = bild(bericht, a.clientId)!!
            val video = if (a.video) video(bericht, a.clientId) else null
            try {
                if (!bild.exists() || video?.exists() == false) {
                    // Datei fehlt (Speicher von Hand geleert): da ist nichts mehr zu senden.
                    aendern(bericht) { it.copy(aufnahmen = it.aufnahmen.filter { x -> x.clientId != a.clientId }) }
                    continue
                }
                val id = app.api.aufnahmeHochladen(bericht, a, bild, video) { p -> if (fortschritt.value[a.clientId] != p) fortschritt.update { it + (a.clientId to p) } }
                gesendet(bericht, a, id)
            } catch (_: ApiFehler.NichtGefunden) {
                return geloescht(bericht)
            } catch (x: ApiFehler.Server) {
                if (x.code !in 400..499 || x.code == 429 || x.code == 408) throw x
                aendern(bericht) { it.copy(aufnahmen = it.aufnahmen.map { y -> if (y.clientId == a.clientId) y.copy(fehler = x.grund ?: "${x.code}") else y }) }
            } finally {
                fortschritt.update { it - a.clientId }
            }
        }
    }

    private fun gesendet(bericht: Int, a: Aufnahme, id: Int) {
        var nachtrag: Aenderung? = null
        aendern(bericht) { e ->
            val jetzt = e.aufnahmen.find { it.clientId == a.clientId }
            // Während des Hochladens umbenannt oder gelöscht: das CRM weiß davon noch nichts.
            nachtrag = if (jetzt == null) Aenderung("foto-weg", clientId = a.clientId) else if (jetzt.raum != a.raum) Aenderung("raum", clientId = a.clientId, wert = jetzt.raum) else null
            e.copy(
                server = e.server.copy(fotos = e.server.fotos.filter { it.clientId != a.clientId } + Foto(id, a.clientId, a.raum, a.zeit, a.punktId, a.video, a.dauer)),
                aufnahmen = e.aufnahmen.filter { it.clientId != a.clientId },
            )
        }
        // Das Bild bleibt für die Anzeige ohne Empfang, das Video braucht zu viel Platz.
        if (a.video) scope.launch(platte) { video(bericht, a.clientId).delete() }
        nachtrag?.let { aendern(bericht, it) }
        _alle.value[bericht]?.let { if (it.server.veroeffentlicht && it.fertig) entfernen(bericht) }
    }

    // ---------------- Zugang

    /** Das Telefon gehört jetzt dieser Person. War es vorher eine andere, verschwinden deren Daten. */
    fun gehoert(person: String) {
        val vorher = gemerkt.getString(PERSON, null)
        if (vorher != null && vorher != person) allesLoeschen()
        gemerkt.edit { putString(PERSON, person) }
    }

    /** Gesperrtes Telefon: nichts bleibt darauf, auch nichts, was noch nicht gesendet ist. */
    fun allesLoeschen() {
        job?.cancel()
        runCatching { WorkManager.getInstance(app).run { cancelUniqueWork(ARBEIT); cancelUniqueWork(ARBEIT_VIDEOS) } }
        _alle.value = emptyMap()
        scope.launch(platte) { ordner.deleteRecursively() }
    }

    companion object {
        private const val STAND = "stand.json"
        private const val NUR_WLAN = "nur_wlan"
        private const val PERSON = "person"
        private const val ARBEIT = "berichte"
        private const val ARBEIT_VIDEOS = "berichte-videos"
        fun neueId() = UUID.randomUUID().toString()
    }
}

/** Sendet weiter, wenn die App nicht mehr offen ist. Android startet ihn, sobald Empfang da ist. */
class Sender(context: Context, werte: WorkerParameters) : CoroutineWorker(context, werte) {
    override suspend fun doWork(): Result {
        val fertig = withContext(Dispatchers.Main) { (applicationContext as CrmApp).berichte.senden() }
        return if (fertig || runAttemptCount >= 12) Result.success() else Result.retry()
    }
}
