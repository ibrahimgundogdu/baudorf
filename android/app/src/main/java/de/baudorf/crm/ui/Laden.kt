package de.baudorf.crm.ui

import android.content.Context
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.lifecycle.ViewModel
import androidx.lifecycle.compose.LifecycleResumeEffect
import androidx.lifecycle.viewModelScope
import androidx.lifecycle.viewmodel.compose.viewModel
import androidx.lifecycle.viewmodel.initializer
import androidx.lifecycle.viewmodel.viewModelFactory
import de.baudorf.crm.R
import de.baudorf.crm.daten.ApiFehler
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.Job
import kotlinx.coroutines.launch

/** Lädt einen Datensatz und behält ihn beim Drehen und beim Zurückkehren. Alte Daten bleiben stehen, bis neue da sind. */
class LadeModell<T : Any>(private val laden: suspend () -> T) : ViewModel() {
    var daten by mutableStateOf<T?>(null)
    var fehler by mutableStateOf<Exception?>(null)
        private set
    var laedt by mutableStateOf(false)
        private set
    private var lauf = 0
    private var job: Job? = null

    fun neuLaden() {
        val nr = ++lauf
        job?.cancel()
        job = viewModelScope.launch {
            laedt = true
            try {
                daten = laden()
                fehler = null
            } catch (e: CancellationException) {
                throw e
            } catch (e: Exception) {
                fehler = e
            } finally {
                if (nr == lauf) laedt = false
            }
        }
    }
}

/** Modell zur Seite, wird bei jeder Rückkehr auf die Seite still aufgefrischt. */
@Suppress("UNCHECKED_CAST")
@Composable
fun <T : Any> ladeModell(schluessel: String, laden: suspend () -> T): LadeModell<T> {
    val modell = viewModel(LadeModell::class, key = schluessel, factory = viewModelFactory { initializer { LadeModell(laden) } }) as LadeModell<T>
    LifecycleResumeEffect(modell) {
        modell.neuLaden()
        onPauseOrDispose { }
    }
    return modell
}

/** Eine Seite einer langen Liste. */
class Blatt<K, Z>(val kopf: K, val zeilen: List<Z>, val mehr: Boolean)

/** Lange Liste mit Filter, die beim Scrollen nachlädt. */
class ListenModell<F, K : Any, Z>(start: F, private val laden: suspend (F, Int) -> Blatt<K, Z>) : ViewModel() {
    var filter by mutableStateOf(start)
        private set
    var kopf by mutableStateOf<K?>(null)
        private set
    var zeilen by mutableStateOf<List<Z>>(emptyList())
    var mehr by mutableStateOf(false)
        private set
    var fehler by mutableStateOf<Exception?>(null)
        private set
    var laedt by mutableStateOf(false)
        private set
    private var seiten = 1
    private var lauf = 0
    private var job: Job? = null

    fun filtern(neu: F, warten: Long = 0) {
        if (neu == filter) return
        filter = neu
        seiten = 1
        holen(warten)
    }

    /** Dieselbe Menge noch einmal, damit die Stelle in der Liste erhalten bleibt. */
    fun neuLaden() = holen(0)

    fun nachladen() {
        if (laedt || !mehr || fehler != null) return
        val nr = ++lauf
        job = viewModelScope.launch {
            versuchen(nr) {
                val blatt = laden(filter, seiten + 1)
                seiten++
                zeilen = zeilen + blatt.zeilen
                mehr = blatt.mehr
            }
        }
    }

    private fun holen(warten: Long) {
        val nr = ++lauf
        job?.cancel()
        job = viewModelScope.launch {
            if (warten > 0) kotlinx.coroutines.delay(warten)
            versuchen(nr) {
                val erstes = laden(filter, 1)
                val alle = erstes.zeilen.toMutableList()
                var weiter = erstes.mehr
                var geladen = 1
                while (weiter && geladen < seiten) {
                    val blatt = laden(filter, ++geladen)
                    alle += blatt.zeilen
                    weiter = blatt.mehr
                }
                kopf = erstes.kopf
                zeilen = alle
                mehr = weiter
                seiten = geladen
            }
        }
    }

    private suspend fun versuchen(nr: Int, block: suspend () -> Unit) {
        laedt = true
        try {
            block()
            fehler = null
        } catch (e: CancellationException) {
            throw e
        } catch (e: Exception) {
            fehler = e
        } finally {
            if (nr == lauf) laedt = false
        }
    }
}

@Suppress("UNCHECKED_CAST")
@Composable
fun <F, K : Any, Z> listenModell(schluessel: String, start: F, laden: suspend (F, Int) -> Blatt<K, Z>): ListenModell<F, K, Z> {
    val modell = viewModel(ListenModell::class, key = schluessel, factory = viewModelFactory { initializer { ListenModell(start, laden) } }) as ListenModell<F, K, Z>
    LifecycleResumeEffect(modell) {
        modell.neuLaden()
        onPauseOrDispose { }
    }
    return modell
}

/** Verständlicher Text zu einem Fehler. */
fun Context.fehlerText(e: Exception): String = when (e) {
    is ApiFehler.KeinNetz -> getString(R.string.kein_netz)
    is ApiFehler.KeinZugriff -> getString(R.string.kein_zugriff)
    is ApiFehler.NichtGefunden -> getString(R.string.nicht_gefunden)
    is ApiFehler.Abgemeldet -> getString(R.string.abgemeldet)
    is ApiFehler.Uhrzeit -> getString(R.string.uhrzeit_falsch)
    is ApiFehler.Telefon -> e.grund.ifEmpty { getString(R.string.fehler) }
    is ApiFehler.Server -> e.grund ?: getString(R.string.fehler)
    else -> getString(R.string.fehler)
}
