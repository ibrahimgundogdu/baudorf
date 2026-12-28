package de.baudorf.crm.hinweise

import android.Manifest
import android.app.AlarmManager
import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.os.Build
import android.os.Bundle
import androidx.core.app.NotificationChannelCompat
import androidx.core.app.NotificationCompat
import androidx.core.app.NotificationManagerCompat
import androidx.core.content.ContextCompat
import androidx.core.content.edit
import androidx.core.net.toUri
import com.google.firebase.FirebaseApp
import com.google.firebase.FirebaseOptions
import com.google.firebase.messaging.FirebaseMessaging
import de.baudorf.crm.BuildConfig
import de.baudorf.crm.CrmApp
import de.baudorf.crm.MainActivity
import de.baudorf.crm.R
import de.baudorf.crm.daten.GelesenEingabe
import de.baudorf.crm.daten.GeraetEingabe
import de.baudorf.crm.daten.GeraetStand
import de.baudorf.crm.daten.HinweisWahl
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.suspendCancellableCoroutine
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import java.time.Duration
import java.time.LocalDate
import java.time.LocalDateTime
import java.time.LocalTime
import java.time.ZoneId
import java.time.format.DateTimeFormatter
import java.util.Locale
import kotlin.coroutines.resume
import kotlin.coroutines.resumeWithException

/**
 * Benachrichtigungen. Vom Server kommen nur Art, Nummer und Uhrzeit, den Text bildet die App.
 * Weil keine Namen darin stehen, darf er auch auf dem Sperrbildschirm erscheinen.
 */
class Hinweise(private val app: CrmApp) {
    private val gemerkt = app.getSharedPreferences("hinweise", Context.MODE_PRIVATE)
    private val verwaltung = NotificationManagerCompat.from(app)
    private val sperre = Mutex()

    /** false, wenn die App ohne google-services.json gebaut wurde. */
    val moeglich = BuildConfig.FCM_APP.isNotEmpty()

    /** Die Seite "Sofort Wissen, Wenn Sich Jemand Meldet" steht noch aus. */
    val fragen by lazy { MutableStateFlow(moeglich && !erlaubt() && !gemerkt.getBoolean(GEFRAGT, false)) }

    init {
        if (moeglich) FirebaseApp.initializeApp(
            app, FirebaseOptions.Builder().setApplicationId(BuildConfig.FCM_APP).setApiKey(BuildConfig.FCM_KEY).setProjectId(BuildConfig.FCM_PROJEKT).setGcmSenderId(BuildConfig.FCM_SENDER).build(),
        )
    }

    fun erlaubt() = verwaltung.areNotificationsEnabled()

    fun gefragt() {
        gemerkt.edit { putBoolean(GEFRAGT, true) }
        fragen.value = false
    }

    /** Dieses Telefon beim CRM anmelden und die Einstellungen holen oder speichern. null, wenn Benachrichtigungen aus sind. */
    suspend fun melden(wahl: HinweisWahl? = null): GeraetStand? = sperre.withLock {
        if (!moeglich || !erlaubt()) return null
        val token = token()
        val vorher = gemerkt.getString(TOKEN, null)
        val stand = app.api.geraet(GeraetEingabe(token, vorher?.takeIf { it != token }, wahl))
        gemerkt.edit { putString(TOKEN, token) }
        stand
    }

    suspend fun probe() = app.api.geraetProbe(GeraetEingabe(token()))

    /** Nach der Abmeldung ist die Adresse ungültig, der Server löscht das Telefon beim nächsten Versuch. */
    fun abmelden() {
        verwaltung.cancelAll()
        gemerkt.edit { remove(TOKEN) }
        if (moeglich) runCatching { FirebaseMessaging.getInstance().deleteToken() }
    }

    private suspend fun token(): String = suspendCancellableCoroutine { weiter ->
        FirebaseMessaging.getInstance().token.addOnCompleteListener {
            val wert = if (it.isSuccessful) it.result else null
            if (wert != null) weiter.resume(wert) else weiter.resumeWithException(it.exception ?: IllegalStateException("Kein Token"))
        }
    }

    // ---------------- Anzeigen

    fun zeigen(daten: Map<String, String>) {
        if (!erlaubt() || (Build.VERSION.SDK_INT >= 33 && ContextCompat.checkSelfPermission(app, Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED)) return
        val typ = daten["typ"] ?: return
        val (titel, text) = text(typ, daten) ?: return
        kanaeleAnlegen()
        val leise = daten["leise"] == "1"
        val kanal = when {
            leise -> LEISE
            typ == TERMIN -> TERMINE
            typ == MORGEN -> TAG
            typ == WIDERRUF -> WIDERRUFE
            else -> ANFRAGEN
        }
        val marke = marke(daten)
        val oeffnen = oeffnen(daten, marke)
        val bau = NotificationCompat.Builder(app, kanal).setSmallIcon(R.drawable.ic_hinweis).setColor(GOLD)
            .setContentTitle(titel).setContentText(text).setContentIntent(oeffnen).setAutoCancel(true)
            .setVisibility(NotificationCompat.VISIBILITY_PUBLIC).setPriority(if (leise) NotificationCompat.PRIORITY_LOW else NotificationCompat.PRIORITY_HIGH)
            .setCategory(if (typ == TERMIN) NotificationCompat.CATEGORY_REMINDER else NotificationCompat.CATEGORY_MESSAGE)
        if (typ == ANFRAGE || typ == WIDERRUF || typ == TERMIN) {
            bau.addAction(0, app.getString(R.string.oeffnen), oeffnen)
            bau.addAction(0, app.getString(if (typ == TERMIN) R.string.in_15_minuten else R.string.in_1_stunde), spaeter(daten, marke, Spaeter.VERSCHIEBEN))
        }
        verwaltung.notify(marke, 1, bau.build())
    }

    /** In der App gelesen: dann braucht es den Hinweis oben auf dem Telefon nicht mehr. */
    fun entfernen(eingabe: GelesenEingabe?) {
        if (eingabe == null) verwaltung.cancelAll()
        else if (eingabe.zielId != null) (if (eingabe.ziel == TERMIN) listOf(TERMIN) else listOf(ANFRAGE, WIDERRUF)).forEach { verwaltung.cancel("$it/${eingabe.zielId}", 1) }
    }

    /** "2 Termine, 1 Aufgabe", null wenn nichts ansteht. */
    fun tagText(d: Map<String, String>): String? = listOf("termine" to R.plurals.n_termine, "aufgaben" to R.plurals.n_aufgaben, "besuche" to R.plurals.n_besuche)
        .mapNotNull { (feld, wort) -> d[feld]?.toIntOrNull()?.takeIf { it > 0 }?.let { app.resources.getQuantityString(wort, it, it) } }
        .takeIf { it.isNotEmpty() }?.joinToString(", ")

    /** Antippen von "erinnern": Hinweis weg und später noch einmal zeigen. */
    fun verschieben(daten: Map<String, String>) {
        val marke = marke(daten)
        verwaltung.cancel(marke, 1)
        val wann = System.currentTimeMillis() + (if (daten["typ"] == TERMIN) Duration.ofMinutes(15) else Duration.ofHours(1)).toMillis()
        // Ungefähr reicht: dafür braucht es keine Sonderberechtigung für genaue Wecker.
        app.getSystemService(AlarmManager::class.java).setAndAllowWhileIdle(AlarmManager.RTC_WAKEUP, wann, spaeter(daten + ("leise" to "0"), marke, Spaeter.ZEIGEN))
    }

    private fun marke(daten: Map<String, String>) = "${daten["typ"]}/${daten["id"] ?: daten["tag"] ?: "0"}"

    private fun oeffnen(daten: Map<String, String>, marke: String) = PendingIntent.getActivity(
        app, 0, Intent(app, MainActivity::class.java).setData("hinweis:$marke".toUri()).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK).putExtras(daten.bundle()),
        PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE,
    )

    private fun spaeter(daten: Map<String, String>, marke: String, aktion: String) = PendingIntent.getBroadcast(
        app, 0, Intent(app, Spaeter::class.java).setAction(aktion).setData("hinweis:$marke".toUri()).putExtras(daten.bundle()),
        PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE,
    )

    private fun text(typ: String, d: Map<String, String>): Pair<String, String>? = when (typ) {
        ANFRAGE -> app.getString(R.string.hinweis_anfrage, d["quelle"].orEmpty()) to app.getString(R.string.hinweis_entsperren)
        WIDERRUF -> app.getString(R.string.hinweis_widerruf, d["quelle"].orEmpty()) to app.getString(R.string.hinweis_entsperren)
        PROBE -> app.getString(R.string.hinweis_probe) to app.getString(R.string.hinweis_probe_text)
        MORGEN -> tagText(d)?.let { app.getString(R.string.hinweis_heute, it) to app.getString(R.string.hinweis_tag) }
        TERMIN -> runCatching { terminText(d["art"] == "aufgabe", LocalDate.parse(d["tag"]), d["uhr"]?.let(LocalTime::parse)) }.getOrNull()
        else -> null
    }

    private fun terminText(aufgabe: Boolean, tag: LocalDate, uhr: LocalTime?): Pair<String, String> {
        val jetzt = LocalDateTime.now(ZoneId.of("Europe/Berlin"))
        val minuten = uhr?.let { Math.round(Duration.between(jetzt, tag.atTime(it)).seconds / 60.0) }
        val art = app.getString(if (aufgabe) R.string.aufgabe else R.string.termin)
        val wann = when {
            minuten != null && minuten in -5..1 -> app.getString(R.string.wann_jetzt)
            minuten != null && minuten in 2..57 -> app.getString(R.string.wann_minuten, minuten.toInt())
            minuten != null && minuten in 58..62 -> app.getString(R.string.wann_stunde)
            tag == jetzt.toLocalDate() -> app.getString(R.string.wann_heute)
            tag == jetzt.toLocalDate().plusDays(1) -> app.getString(R.string.wann_morgen)
            else -> app.getString(R.string.wann_am, tag.format(DateTimeFormatter.ofPattern(if (app.sprache() == "de") "d. MMMM" else "d MMMM", if (app.sprache() == "de") Locale.GERMANY else Locale.UK)))
        }
        val lesen = app.getString(R.string.hinweis_entsperren)
        return "$art $wann" to if (uhr == null) lesen else app.getString(R.string.hinweis_uhr, uhr.format(DateTimeFormatter.ofPattern("HH:mm")), lesen)
    }

    /** Mehrfach aufrufen schadet nicht und hält die Namen in der gewählten Sprache. */
    private fun kanaeleAnlegen() = verwaltung.createNotificationChannelsCompat(
        listOf(
            Triple(ANFRAGEN, R.string.anfragen, NotificationManagerCompat.IMPORTANCE_HIGH),
            Triple(WIDERRUFE, R.string.widerrufe, NotificationManagerCompat.IMPORTANCE_HIGH),
            Triple(TERMINE, R.string.kanal_termine, NotificationManagerCompat.IMPORTANCE_HIGH),
            Triple(TAG, R.string.uebersicht_morgen, NotificationManagerCompat.IMPORTANCE_DEFAULT),
            Triple(LEISE, R.string.kanal_leise, NotificationManagerCompat.IMPORTANCE_LOW),
        ).map { (id, name, wichtig) -> NotificationChannelCompat.Builder(id, wichtig).setName(app.getString(name)).build() },
    )

    companion object {
        const val ANFRAGE = "anfrage"
        const val WIDERRUF = "widerruf"
        const val TERMIN = "termin"
        const val MORGEN = "morgen"
        const val PROBE = "probe"
        private const val ANFRAGEN = "anfragen"
        private const val WIDERRUFE = "widerrufe"
        private const val TERMINE = "termine"
        private const val TAG = "tag"
        private const val LEISE = "leise"
        private const val GEFRAGT = "gefragt"
        private const val TOKEN = "token"
        private const val GOLD = 0xFF96773A.toInt()
        private val FELDER = listOf("typ", "id", "quelle", "art", "tag", "uhr", "leise", "termine", "aufgaben", "besuche", "hinweis")

        fun daten(intent: Intent?): Map<String, String> = FELDER.mapNotNull { f -> intent?.getStringExtra(f)?.let { f to it } }.toMap()
        private fun Map<String, String>.bundle() = Bundle().also { b -> forEach { (name, wert) -> b.putString(name, wert) } }
    }
}
