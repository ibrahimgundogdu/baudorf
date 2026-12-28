package de.baudorf.crm

import android.os.Build
import android.os.Bundle
import android.view.WindowManager
import androidx.activity.SystemBarStyle
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.appcompat.app.AppCompatActivity
import androidx.compose.runtime.getValue
import androidx.compose.runtime.saveable.rememberSaveableStateHolder
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import de.baudorf.crm.ui.AnmeldenSeite
import de.baudorf.crm.ui.CrmDesign
import de.baudorf.crm.ui.EntsperrenSeite
import de.baudorf.crm.ui.Hauptteil

class MainActivity : AppCompatActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        val hell = SystemBarStyle.light(android.graphics.Color.TRANSPARENT, android.graphics.Color.TRANSPARENT)
        enableEdgeToEdge(hell, hell)
        super.onCreate(savedInstanceState)
        // In der Übersicht der offenen Apps sollen keine Kundendaten zu sehen sein.
        if (Build.VERSION.SDK_INT >= 33) setRecentsScreenshotEnabled(false)
        else if (!BuildConfig.DEBUG) window.setFlags(WindowManager.LayoutParams.FLAG_SECURE, WindowManager.LayoutParams.FLAG_SECURE)

        val app = application as CrmApp
        setContent {
            CrmDesign {
                val angemeldet by app.anmeldung.angemeldet.collectAsStateWithLifecycle()
                val entsperrt by app.entsperrt.collectAsStateWithLifecycle()
                // Merkt sich die offene Seite, während die Sperre davor steht.
                val halter = rememberSaveableStateHolder()
                when {
                    !angemeldet -> { halter.removeState("haupt"); AnmeldenSeite(app) }
                    !entsperrt -> EntsperrenSeite(app, this)
                    else -> halter.SaveableStateProvider("haupt") { Hauptteil(app) }
                }
            }
        }
    }
}
