package de.baudorf.crm.hinweise

import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import com.google.firebase.messaging.FirebaseMessagingService
import com.google.firebase.messaging.RemoteMessage
import de.baudorf.crm.CrmApp
import de.baudorf.crm.daten.Zugang

/** Nachrichten von Firebase, auch wenn die App geschlossen ist. */
class Empfang : FirebaseMessagingService() {
    override fun onMessageReceived(message: RemoteMessage) {
        val app = application as CrmApp
        if (app.telefon.zugang.value == Zugang.Gesperrt || !app.anmeldung.angemeldet.value) return app.hinweise.abmelden()
        app.hinweise.zeigen(message.data)
        // Bis zum nächsten Laden mitzählen, danach gilt die Zahl vom Server.
        app.ungelesen.value += 1
        if (message.data["typ"] in listOf(Hinweise.ANFRAGE, Hinweise.WIDERRUF)) app.neu.value += 1
    }

    override fun onNewToken(token: String) = (application as CrmApp).geraetMelden()
}

/** "Später erinnern": erst verschieben, dann vom Wecker geweckt noch einmal zeigen. */
class Spaeter : BroadcastReceiver() {
    override fun onReceive(context: Context, intent: Intent) {
        val app = context.applicationContext as CrmApp
        val daten = Hinweise.daten(intent)
        when (intent.action) {
            VERSCHIEBEN -> app.hinweise.verschieben(daten)
            ZEIGEN -> if (app.anmeldung.angemeldet.value) app.hinweise.zeigen(daten)
        }
    }

    companion object {
        const val VERSCHIEBEN = "de.baudorf.crm.VERSCHIEBEN"
        const val ZEIGEN = "de.baudorf.crm.ZEIGEN"
    }
}
