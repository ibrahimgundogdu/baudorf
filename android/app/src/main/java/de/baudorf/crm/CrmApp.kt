package de.baudorf.crm

import android.app.Application
import android.os.Build
import android.os.SystemClock
import androidx.appcompat.app.AppCompatDelegate
import androidx.lifecycle.DefaultLifecycleObserver
import androidx.lifecycle.LifecycleOwner
import androidx.lifecycle.ProcessLifecycleOwner
import de.baudorf.crm.daten.Aktualisierung
import de.baudorf.crm.daten.Anmeldung
import de.baudorf.crm.daten.Api
import de.baudorf.crm.daten.ApiFehler
import de.baudorf.crm.daten.Berichte
import de.baudorf.crm.daten.GelesenEingabe
import de.baudorf.crm.daten.Telefon
import de.baudorf.crm.daten.TelefonEingabe
import de.baudorf.crm.daten.Zugang
import de.baudorf.crm.hinweise.Hinweise
import de.baudorf.crm.ui.AktivFilter
import de.baudorf.crm.ui.bilderVergessen
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.launch
import okhttp3.OkHttpClient
import java.io.File
import java.time.Duration
import java.util.Locale

class CrmApp : Application() {
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.Main)
    private val netz by lazy {
        OkHttpClient.Builder().callTimeout(Duration.ofSeconds(30)).followRedirects(false)
            .addInterceptor { it.proceed(it.request().newBuilder().header("User-Agent", GERAET).build()) }
            .build()
    }
    val anmeldung by lazy { Anmeldung(this, netz, scope) }
    val telefon by lazy { Telefon(this) }
    val api by lazy { Api(netz, anmeldung, telefon, ::sprache, File(cacheDir, "fotos"), ::abgelehnt) }
    val berichte by lazy { Berichte(this, scope) }
    val aktualisierung by lazy { Aktualisierung(this, netz, scope) }

    /** Warum das CRM die Person abgemeldet hat, für die Anmeldeseite. */
    val ablehnung = MutableStateFlow<ApiFehler.Telefon?>(null)
    lateinit var hinweise: Hinweise
        private set

    /** Beim Antippen eines Hinweises: diese Seite öffnen, sobald die App entsperrt ist. */
    val oeffnen = MutableStateFlow<Map<String, String>?>(null)

    /** Anzahl neuer Anfragen für das Abzeichen in der Leiste. */
    val neu = MutableStateFlow(0)

    /** Ungelesene Benachrichtigungen für die Zahl an der Glocke. */
    val ungelesen = MutableStateFlow(0)

    /** Filter der Aktivitäten, bis er zurückgesetzt oder die App beendet wird. Enthält Namen, deshalb nicht gespeichert. */
    internal var aktivFilter = AktivFilter()

    /** Die App fragt nach jedem Start und nach zwei Minuten im Hintergrund nach Fingerabdruck oder PIN. */
    val entsperrt = MutableStateFlow(false)

    override fun onCreate() {
        super.onCreate()
        hinweise = Hinweise(this)
        // Bei jedem Öffnen melden: das CRM zeigt, wann das Telefon zuletzt benutzt wurde, und sagt, ob es eine neue Version gibt.
        scope.launch { entsperrt.collect { if (it) telefonMelden() } }
        ProcessLifecycleOwner.get().lifecycle.addObserver(object : DefaultLifecycleObserver {
            private var weg = 0L
            override fun onStop(owner: LifecycleOwner) { weg = SystemClock.elapsedRealtime() }
            override fun onStart(owner: LifecycleOwner) {
                if (weg > 0 && SystemClock.elapsedRealtime() - weg > SPERRE_NACH) entsperrt.value = false
            }
        })
    }

    /** Im Hintergrund anmelden. Klappt es nicht, versucht es der nächste Start noch einmal. */
    fun geraetMelden() {
        if (anmeldung.angemeldet.value && telefon.zugang.value == Zugang.Frei) scope.launch { runCatching { hinweise.melden() } }
    }

    fun telefonMelden() {
        if (!anmeldung.angemeldet.value || telefon.zugang.value != Zugang.Frei) return
        scope.launch { runCatching { telefonStand(angemeldet = false) } }
    }

    /** @param angemeldet gerade mit Baudorf ID angemeldet, sonst nur geöffnet */
    suspend fun telefonStand(angemeldet: Boolean) {
        berichte.bereit()
        aktualisierung.stand(api.telefon(TelefonEingabe(telefon.modell(), Build.VERSION.RELEASE, BuildConfig.VERSION_NAME, hinweise.moeglich && hinweise.erlaubt(), berichte.wartend, !angemeldet, angemeldet)))
    }

    private fun abgelehnt(fehler: ApiFehler.Telefon) {
        when (fehler.stand) {
            "update" -> { aktualisierung.verlangt(); if (aktualisierung.neu.value == null) telefonMelden() }
            "gesperrt" -> { abmelden(); telefon.sperren(); berichte.allesLoeschen() }
            "code" -> { abmelden(); telefon.vergessen() }
            "person", "abgemeldet" -> { abmelden(); ablehnung.value = fehler }
        }
    }

    /** Als gelesen merken, null = alle. Ohne Netz bleibt der Hinweis ungelesen, das ist kein Grund für eine Fehlermeldung. */
    fun gelesen(eingabe: GelesenEingabe?) {
        hinweise.entfernen(eingabe)
        scope.launch { runCatching { ungelesen.value = api.gelesen(eingabe) } }
    }

    /** Arbeit, die auch zu Ende läuft, wenn ihre Seite geschlossen wird. */
    fun imHintergrund(tun: suspend () -> Unit) { scope.launch { tun() } }

    fun abmelden() {
        bilderVergessen()
        hinweise.abmelden()
        oeffnen.value = null
        anmeldung.abmelden()
        neu.value = 0
        ungelesen.value = 0
        aktivFilter = AktivFilter()
        entsperrt.value = false
    }

    /** "de" oder "en": gewählte Sprache, sonst die des Geräts. */
    fun sprache(): String = if ((AppCompatDelegate.getApplicationLocales()[0] ?: Locale.getDefault()).language == "de") "de" else "en"

    private companion object {
        const val SPERRE_NACH = 2 * 60 * 1000L

        /** Steht im Protokoll des CRM neben jeder Änderung. */
        val GERAET = "BaudorfCRM/${BuildConfig.VERSION_NAME} (${Build.MODEL.filter { it in ' '..'~' && it !in "()" }.take(50)}, Android ${Build.VERSION.RELEASE})"
    }
}
