package de.baudorf.crm

import android.content.Intent
import android.os.Build
import android.os.Bundle
import android.view.WindowManager
import androidx.activity.SystemBarStyle
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.appcompat.app.AppCompatActivity
import androidx.compose.runtime.getValue
import androidx.compose.runtime.saveable.rememberSaveableStateHolder
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import androidx.lifecycle.lifecycleScope
import androidx.lifecycle.repeatOnLifecycle
import de.baudorf.crm.daten.Zugang
import de.baudorf.crm.hinweise.Hinweise
import de.baudorf.crm.ui.AnmeldenSeite
import de.baudorf.crm.ui.CodeSeite
import de.baudorf.crm.ui.CrmDesign
import de.baudorf.crm.ui.EntsperrenSeite
import de.baudorf.crm.ui.ErlaubenSeite
import de.baudorf.crm.ui.FreigeschaltetSeite
import de.baudorf.crm.ui.GesperrtSeite
import de.baudorf.crm.ui.Hauptteil
import de.baudorf.crm.ui.PflichtSeite
import kotlinx.coroutines.launch

class MainActivity : AppCompatActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        val hell = SystemBarStyle.light(android.graphics.Color.TRANSPARENT, android.graphics.Color.TRANSPARENT)
        enableEdgeToEdge(hell, hell)
        super.onCreate(savedInstanceState)
        // In der Übersicht der offenen Apps sollen keine Kundendaten zu sehen sein.
        if (Build.VERSION.SDK_INT >= 33) setRecentsScreenshotEnabled(false)
        else if (!BuildConfig.DEBUG) window.setFlags(WindowManager.LayoutParams.FLAG_SECURE, WindowManager.LayoutParams.FLAG_SECURE)

        val app = application as CrmApp
        if (savedInstanceState == null) hinweis(intent)
        // Android fragt, ob die neue Version installiert werden darf. Das geht nur, solange die App vorn ist.
        lifecycleScope.launch {
            repeatOnLifecycle(Lifecycle.State.RESUMED) {
                app.aktualisierung.frage.collect { if (it != null) { app.aktualisierung.frage.value = null; startActivity(it) } }
            }
        }
        setContent {
            CrmDesign {
                val zugang by app.telefon.zugang.collectAsStateWithLifecycle()
                val pflicht by app.aktualisierung.pflicht.collectAsStateWithLifecycle()
                val angemeldet by app.anmeldung.angemeldet.collectAsStateWithLifecycle()
                val fragen by app.hinweise.fragen.collectAsStateWithLifecycle()
                val entsperrt by app.entsperrt.collectAsStateWithLifecycle()
                // Merkt sich die offene Seite, während die Sperre davor steht.
                val halter = rememberSaveableStateHolder()
                if (zugang != Zugang.Frei || !angemeldet) halter.removeState("haupt")
                when {
                    zugang == Zugang.Code -> CodeSeite(app)
                    zugang == Zugang.Gesperrt -> GesperrtSeite(app)
                    zugang == Zugang.Fertig -> FreigeschaltetSeite(app)
                    !angemeldet -> AnmeldenSeite(app)
                    pflicht -> PflichtSeite(app)
                    !entsperrt -> EntsperrenSeite(app, this)
                    fragen -> ErlaubenSeite(app)
                    else -> halter.SaveableStateProvider("haupt") { Hauptteil(app) }
                }
            }
        }
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        hinweis(intent)
    }

    private fun hinweis(intent: Intent?) {
        // Aus der Übersicht der letzten Apps kommt derselbe Aufruf noch einmal, der ist schon erledigt.
        if (intent == null || intent.flags and Intent.FLAG_ACTIVITY_LAUNCHED_FROM_HISTORY != 0) return
        Hinweise.daten(intent).takeIf { "typ" in it }?.let { (application as CrmApp).oeffnen.value = it }
    }
}
