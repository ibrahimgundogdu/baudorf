package de.baudorf.crm.daten

import android.content.Context
import android.os.Build
import android.provider.Settings
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.serialization.Serializable
import kotlinx.serialization.json.Json

/** Code: Eingabe des Codes. Fertig: gerade freigeschaltet, einmal bestätigen. */
enum class Zugang { Code, Fertig, Frei, Gesperrt }

/** Freischaltung dieses Telefons: der Schlüssel kommt einmal vom CRM, nachdem der Code eingegeben wurde. */
class Telefon(private val context: Context) {
    private val tresor = Tresor(context, "telefon")

    @Serializable
    private data class Ablage(val schluessel: String, val name: String, val gesperrt: Boolean = false)

    private var ablage: Ablage? = tresor.lesen()?.let { runCatching { Json.decodeFromString<Ablage>(it) }.getOrNull() }
    private val _zugang = MutableStateFlow(ruhe())
    val zugang = _zugang.asStateFlow()

    /** Geht bei jedem Aufruf mit. Nach einer Sperre nicht mehr. */
    val schluessel: String? get() = ablage?.takeIf { !it.gesperrt }?.schluessel

    /** Beim nächsten Code mitschicken, dann bleibt es im CRM dasselbe Telefon. */
    val vorher: String? get() = ablage?.schluessel
    val name: String get() = ablage?.name.orEmpty()

    fun freigeschaltet(schluessel: String, name: String) {
        ablegen(Ablage(schluessel, name))
        _zugang.value = Zugang.Fertig
    }

    fun weiter() { _zugang.value = ruhe() }

    fun neuerCode() { _zugang.value = Zugang.Code }

    fun sperren() {
        ablage?.let { ablegen(it.copy(gesperrt = true)) }
        _zugang.value = ruhe()
    }

    /** Das CRM kennt den Schlüssel nicht mehr. */
    fun vergessen() {
        ablage = null
        tresor.leeren()
        _zugang.value = Zugang.Code
    }

    /** Name, unter dem das Telefon im CRM steht, zum Beispiel "Samsung Galaxy S25 Ultra". */
    fun modell(): String {
        val marke = Build.MANUFACTURER.orEmpty().replaceFirstChar { it.uppercase() }
        val name = Settings.Global.getString(context.contentResolver, Settings.Global.DEVICE_NAME)?.trim()?.takeIf { it.isNotEmpty() } ?: Build.MODEL.orEmpty()
        // Selbst vergebene Namen wie "Büro-Telefon" bleiben, wie sie sind.
        return (if (name.startsWith("Galaxy")) "$marke $name" else name).take(80)
    }

    private fun ruhe() = ablage.let { if (it == null) Zugang.Code else if (it.gesperrt) Zugang.Gesperrt else Zugang.Frei }

    private fun ablegen(neu: Ablage) {
        tresor.schreiben(Json.encodeToString(neu))
        ablage = neu
    }
}
