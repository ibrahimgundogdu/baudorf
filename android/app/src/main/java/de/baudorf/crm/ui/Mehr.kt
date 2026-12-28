package de.baudorf.crm.ui

import androidx.activity.compose.BackHandler
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.DrawerState
import androidx.compose.material3.DrawerValue
import androidx.compose.material3.Icon
import androidx.compose.material3.ModalDrawerSheet
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import androidx.navigation.NavHostController
import de.baudorf.crm.BuildConfig
import de.baudorf.crm.CrmApp
import de.baudorf.crm.R
import de.baudorf.crm.daten.Ich
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.launch

@Composable
fun MehrSeite(app: CrmApp, nav: NavHostController, ich: Ich?) = Column(Modifier.fillMaxSize().verticalScroll(rememberScrollState()).padding(bottom = 24.dp)) {
    // Hier steht das Menü schon auf der Seite.
    CompositionLocalProvider(LocalMenue provides null) { SeitenTitel(stringResource(R.string.mehr)) }
    MenueInhalt(app, nav, ich, null) { it() }
}

/** Menü links: alle Seiten, auch die mit eigenem Reiter unten. */
@Composable
fun Seitenmenue(app: CrmApp, nav: NavHostController, ich: Ich?, stand: DrawerState, reiter: (Any) -> Unit, schliessen: () -> Unit) {
    // Erst beim Öffnen anmelden: die zuletzt angemeldete Stelle bekommt die Zurück-Taste, sonst wäre es die Seite dahinter.
    if (stand.isOpen) BackHandler(onBack = schliessen)
    ModalDrawerSheet(Modifier.fillMaxWidth(0.86f).widthIn(max = 360.dp), drawerShape = RoundedCornerShape(topEnd = 20.dp, bottomEnd = 20.dp), drawerContainerColor = Farben.Grund) {
        // Erst beim Öffnen laden, dann aber jedes Mal frisch.
        if (stand.isOpen || stand.targetValue == DrawerValue.Open || stand.isAnimationRunning) Column(Modifier.fillMaxHeight().verticalScroll(rememberScrollState()).padding(bottom = 16.dp)) {
            Kopfleiste(stringResource(R.string.menue), null) { SymbolKnopf(Symbole.Kreuz, stringResource(R.string.schliessen), onClick = schliessen) }
            MenueInhalt(app, nav, ich, reiter) { schliessen(); it() }
        }
    }
}

/**
 * @param reiter wechselt zu einem Reiter der Leiste unten. null: die Seite "Mehr", dort steht die Leiste direkt darunter.
 * @param geh führt den Wechsel aus, das Menü schließt sich vorher
 */
@Composable
private fun MenueInhalt(app: CrmApp, nav: NavHostController, ich: Ich?, reiter: ((Any) -> Unit)?, geh: (() -> Unit) -> Unit) {
    val context = LocalContext.current
    val zahlen = ladeModell("zahlen") { app.api.zahlen() }.daten
    val ungelesen by app.ungelesen.collectAsStateWithLifecycle()
    val anfragen by app.neu.collectAsStateWithLifecycle()
    val neu by app.aktualisierung.neu.collectAsStateWithLifecycle()
    val scope = rememberCoroutineScope()
    val meldung = LocalMeldung.current
    val aktuell = stringResource(R.string.version_aktuell, BuildConfig.VERSION_NAME)
    var sucht by remember { mutableStateOf(false) }
    var frage by remember { mutableStateOf(false) }
    fun seite(ziel: Any) = geh { nav.navigate(ziel) { launchSingleTop = true } }
    fun web(adresse: String) = geh { context.webseite(adresse) }
    Column(Modifier.padding(horizontal = 16.dp)) {
        if (ich != null) Karte(onClick = { web("${BuildConfig.AUTH_URL}/Account/Manage") }) {
            Row(Modifier.padding(14.dp), Arrangement.spacedBy(12.dp), Alignment.CenterVertically) {
                Avatar(ich.initialen)
                Column(Modifier.weight(1f)) {
                    Text(ich.name, style = Schrift.Zeile)
                    Text("${stringResource(R.string.baudorf_id)} · ${ich.rolle}", style = Schrift.Klein, color = Farben.Text)
                }
                Icon(Symbole.Winkel, null, Modifier.size(18.dp), tint = Farben.Leise)
            }
        }
        GruppenTitel(stringResource(R.string.app_name))
        Karte {
            if (reiter != null) {
                MenueZeile(Symbole.Haus, stringResource(R.string.heute)) { geh { reiter(ZielHeute) } }
                Trennlinie()
                MenueZeile(Symbole.Post, stringResource(R.string.eingang), anfragen.takeIf { it > 0 }?.let { stringResource(R.string.neu_zahl, it) }) { geh { reiter(ZielEingang) } }
                Trennlinie()
                MenueZeile(Symbole.Personen, stringResource(R.string.kontakte)) { geh { reiter(ZielKontakte) } }
                Trennlinie()
                MenueZeile(Symbole.Gebaeude, stringResource(R.string.objekte)) { geh { reiter(ZielObjekte) } }
                Trennlinie()
            }
            MenueZeile(Symbole.Kalender, stringResource(R.string.kalender), heute(zahlen?.termine)) { seite(ZielKalender) }
            Trennlinie()
            MenueZeile(Symbole.Aktivitaet, stringResource(R.string.aktivitaeten), heute(zahlen?.aktivitaeten)) { seite(ZielAktivitaeten) }
            Trennlinie()
            MenueZeile(Symbole.Haken, stringResource(R.string.aufgaben), zahlen?.aufgaben?.takeIf { it > 0 }?.toString()) { seite(ZielAufgaben) }
            Trennlinie()
            if (ich?.care == true) {
                MenueZeile(Symbole.Kamera, stringResource(R.string.besuchsberichte), zahlen?.let { app.berichte.wartend.takeIf { it > 0 } }?.let { pluralStringResource(R.plurals.n_warten, it, it) }) { seite(ZielBesuche) }
                Trennlinie()
            }
            MenueZeile(Symbole.Suche, stringResource(R.string.suchprofile)) { seite(ZielSuchprofile) }
            Trennlinie()
            MenueZeile(Symbole.Glocke, stringResource(R.string.benachrichtigungen), if (ungelesen > 0) "$ungelesen" else if (app.hinweise.moeglich && !app.hinweise.erlaubt()) stringResource(R.string.aus) else null) { seite(ZielHinweise) }
        }
        GruppenTitel(stringResource(R.string.im_browser))
        Karte {
            if (ich?.care == true) {
                MenueZeile(Symbole.Haus, stringResource(R.string.property_care)) { web("${BuildConfig.CRM_URL}/care") }
                Trennlinie()
            }
            MenueZeile(Symbole.Extern, stringResource(R.string.crm_im_browser)) { web(BuildConfig.CRM_URL) }
        }
        GruppenTitel(stringResource(R.string.app))
        Karte {
            Row(Modifier.fillMaxWidth().padding(start = 16.dp, end = 10.dp, top = 7.dp, bottom = 7.dp), Arrangement.spacedBy(14.dp), Alignment.CenterVertically) {
                Icon(Symbole.Welt, null, Modifier.size(20.dp), tint = Farben.Text)
                Text(stringResource(R.string.sprache), Modifier.weight(1f), style = Schrift.Lauf)
                SprachWahl(app)
            }
            Trennlinie()
            val v = neu
            if (v != null) MenueZeile(Symbole.Laden, stringResource(R.string.version_neu), v.name) { geh { app.aktualisierung.zeigen.value = true } }
            else MenueZeile(Symbole.Laden, stringResource(if (sucht) R.string.version_sucht else R.string.version_suchen), winkel = false) {
                if (!sucht) scope.launch {
                    sucht = true
                    try {
                        app.telefonStand(angemeldet = false)
                        // Gibt es eine, öffnet sich das Angebot von selbst.
                        if (app.aktualisierung.neu.value == null) geh { meldung(aktuell, null) } else geh { app.aktualisierung.zeigen.value = true }
                    } catch (e: CancellationException) {
                        throw e
                    } catch (e: Exception) {
                        geh { meldung(context.fehlerText(e), null) }
                    } finally {
                        sucht = false
                    }
                }
            }
            Trennlinie()
            MenueZeile(Symbole.Abmelden, stringResource(R.string.abmelden), winkel = false) { frage = true }
        }
        Text("${stringResource(R.string.version)} ${BuildConfig.VERSION_NAME}", Modifier.padding(start = 4.dp, top = 14.dp), style = Schrift.Klein, color = Farben.Leise)
    }
    if (frage) AlertDialog(
        { frage = false }, { TextButton({ frage = false; app.abmelden() }) { Text(stringResource(R.string.abmelden), color = Farben.Rot) } },
        dismissButton = { TextButton({ frage = false }) { Text(stringResource(R.string.abbrechen)) } },
        text = { Text(stringResource(R.string.abmelden_frage), style = Schrift.Lauf) }, containerColor = Farben.Weiss,
    )
}

@Composable
private fun heute(anzahl: Int?): String? = anzahl?.takeIf { it > 0 }?.let { stringResource(R.string.n_heute, it) }
