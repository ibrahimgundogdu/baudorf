package de.baudorf.crm.daten

import android.app.PendingIntent
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.pm.PackageInstaller
import android.os.Build
import androidx.core.content.IntentCompat
import androidx.core.content.edit
import de.baudorf.crm.BuildConfig
import de.baudorf.crm.CrmApp
import de.baudorf.crm.R
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.launch
import kotlinx.coroutines.runInterruptible
import okhttp3.OkHttpClient
import okhttp3.Request
import java.io.File
import java.io.IOException
import java.security.DigestInputStream
import java.security.MessageDigest
import java.time.Duration

/** Stand der Aktualisierung, die gerade läuft. */
sealed interface Lauf {
    data object Ruhe : Lauf
    data class Laedt(val bytes: Long) : Lauf

    /** Geladen, Android fragt nach der Erlaubnis. */
    data object Fragt : Lauf
    data class Fehler(val text: Int) : Lauf
}

/**
 * Neue Versionen kommen vom CRM, nicht aus dem Play Store. Android installiert sie nur, wenn sie mit
 * demselben Schlüssel signiert sind wie diese App, und fragt vorher.
 */
class Aktualisierung(private val app: CrmApp, netz: OkHttpClient, private val scope: CoroutineScope) {
    // Eine große Datei darf länger dauern als ein normaler Aufruf.
    private val netz = netz.newBuilder().callTimeout(Duration.ZERO).readTimeout(Duration.ofSeconds(30)).build()
    private val gemerkt = app.getSharedPreferences("aktualisierung", Context.MODE_PRIVATE)
    private val ordner = File(app.cacheDir, "aktualisierung")
    private val aufraeumen = scope.launch(Dispatchers.IO) { ordner.deleteRecursively() }
    private var job: Job? = null
    @Volatile private var sitzung = -1

    private val _neu = MutableStateFlow<NeueVersion?>(null)
    val neu = _neu.asStateFlow()

    /** Diese Version ist zu alt, ohne Aktualisierung geht es nicht weiter. */
    private val _pflicht = MutableStateFlow(false)
    val pflicht = _pflicht.asStateFlow()

    /** Das Angebot am unteren Rand ist offen. */
    val zeigen = MutableStateFlow(false)
    private val _lauf = MutableStateFlow<Lauf>(Lauf.Ruhe)
    val lauf = _lauf.asStateFlow()

    /** Frage von Android, die geöffnet wird, sobald die App im Vordergrund ist. */
    val frage = MutableStateFlow<Intent?>(null)

    fun stand(s: TelefonStand) {
        _neu.value = s.neu
        _pflicht.value = s.pflicht
        if (s.neu == null) zeigen.value = false
        else if (!s.pflicht && !verschoben(s.neu.code)) zeigen.value = true
    }

    fun verlangt() { _pflicht.value = true }

    /** Blatt geschlossen. Dieselbe Version erst morgen wieder anbieten, im Menü steht sie weiterhin. */
    fun spaeter() {
        zeigen.value = false
        _neu.value?.let { gemerkt.edit { putInt(CODE, it.code).putLong(ZEIT, System.currentTimeMillis()) } }
        if (_lauf.value is Lauf.Fehler) _lauf.value = Lauf.Ruhe
    }

    private fun verschoben(code: Int) = gemerkt.getInt(CODE, 0) == code && System.currentTimeMillis() - gemerkt.getLong(ZEIT, 0) in 0..PAUSE

    fun starten() {
        val v = _neu.value ?: return
        if (job?.isActive == true) return
        val vorher = job
        _lauf.value = Lauf.Laedt(0)
        job = scope.launch {
            try {
                // Erst muss ein abgebrochener Versuch wirklich zu Ende sein.
                vorher?.join()
                _lauf.value = Lauf.Laedt(0)
                aufraeumen.join()
                val datei = File(ordner, "${v.code}.apk")
                runInterruptible(Dispatchers.IO) { if (!datei.exists() || pruefsumme(datei) != v.sha256) laden(v, datei) }
                _lauf.value = Lauf.Fragt
                runInterruptible(Dispatchers.IO) { installieren(datei) }
            } catch (e: CancellationException) {
                _lauf.value = Lauf.Ruhe
                throw e
            } catch (_: FalscheDatei) {
                _lauf.value = Lauf.Fehler(R.string.version_fehler)
            } catch (_: IOException) {
                _lauf.value = Lauf.Fehler(R.string.version_kein_netz)
            } catch (_: Exception) {
                _lauf.value = Lauf.Fehler(R.string.version_fehler)
            }
        }
    }

    fun abbrechen() {
        job?.cancel()
        // Vor dem ersten Schritt abgebrochen läuft gar nichts mehr an, was den Stand zurücksetzen könnte.
        _lauf.value = Lauf.Ruhe
    }

    private class FalscheDatei : Exception()

    private fun laden(v: NeueVersion, ziel: File) {
        if (!v.pfad.startsWith("/app/")) throw FalscheDatei()
        ordner.deleteRecursively()
        ordner.mkdirs()
        val summe = MessageDigest.getInstance("SHA-256")
        netz.newCall(Request.Builder().url(BuildConfig.CRM_URL + v.pfad).build()).execute().use { antwort ->
            if (!antwort.isSuccessful) throw IOException("HTTP ${antwort.code}")
            antwort.body.byteStream().use { von ->
                ziel.outputStream().use { nach ->
                    val teil = ByteArray(64 * 1024)
                    var fertig = 0L
                    while (true) {
                        val n = von.read(teil)
                        if (n < 0) break
                        if (Thread.interrupted()) throw InterruptedException()
                        fertig += n
                        if (fertig > v.bytes) throw FalscheDatei()
                        summe.update(teil, 0, n)
                        nach.write(teil, 0, n)
                        _lauf.value = Lauf.Laedt(fertig)
                    }
                }
            }
        }
        if (summe.digest().hex() != v.sha256) {
            ziel.delete()
            throw FalscheDatei()
        }
    }

    private fun pruefsumme(datei: File): String {
        val summe = MessageDigest.getInstance("SHA-256")
        DigestInputStream(datei.inputStream(), summe).use { val teil = ByteArray(64 * 1024); while (it.read(teil) >= 0) Unit }
        return summe.digest().hex()
    }

    private fun installieren(datei: File) {
        val dienst = app.packageManager.packageInstaller
        sitzung = -1
        dienst.mySessions.forEach { runCatching { dienst.abandonSession(it.sessionId) } }
        val nr = dienst.createSession(PackageInstaller.SessionParams(PackageInstaller.SessionParams.MODE_FULL_INSTALL).apply {
            setAppPackageName(app.packageName)
            setSize(datei.length())
        })
        sitzung = nr
        dienst.openSession(nr).use { s ->
            s.openWrite("app", 0, datei.length()).use { nach ->
                datei.inputStream().use { it.copyTo(nach) }
                s.fsync(nach)
            }
            // Android trägt das Ergebnis in diesen Aufruf ein, deshalb muss er änderbar sein. Er zeigt fest auf unseren Empfänger.
            val aenderbar = if (Build.VERSION.SDK_INT >= 31) PendingIntent.FLAG_MUTABLE else 0
            s.commit(PendingIntent.getBroadcast(app, nr, Intent(app, Installation::class.java), PendingIntent.FLAG_UPDATE_CURRENT or aenderbar).intentSender)
        }
    }

    /** Antwort von Android. Bei Erfolg startet Android die neue Version, diese hier endet. */
    internal fun ergebnis(intent: Intent) {
        if (intent.getIntExtra(PackageInstaller.EXTRA_SESSION_ID, -2) != sitzung) return
        when (intent.getIntExtra(PackageInstaller.EXTRA_STATUS, PackageInstaller.STATUS_FAILURE)) {
            PackageInstaller.STATUS_PENDING_USER_ACTION -> frage.value = IntentCompat.getParcelableExtra(intent, Intent.EXTRA_INTENT, Intent::class.java)
            PackageInstaller.STATUS_SUCCESS, PackageInstaller.STATUS_FAILURE_ABORTED -> _lauf.value = Lauf.Ruhe
            PackageInstaller.STATUS_FAILURE_STORAGE -> _lauf.value = Lauf.Fehler(R.string.version_speicher)
            PackageInstaller.STATUS_FAILURE_BLOCKED -> _lauf.value = Lauf.Fehler(R.string.version_verhindert)
            else -> _lauf.value = Lauf.Fehler(R.string.version_fehler)
        }
    }

    private companion object {
        const val CODE = "code"
        const val ZEIT = "zeit"
        const val PAUSE = 24 * 60 * 60 * 1000L
        fun ByteArray.hex() = joinToString("") { "%02x".format(it) }
    }
}

class Installation : BroadcastReceiver() {
    override fun onReceive(context: Context, intent: Intent) = (context.applicationContext as CrmApp).aktualisierung.ergebnis(intent)
}
