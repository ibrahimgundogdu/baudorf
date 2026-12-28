package de.baudorf.crm.ui

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.dp
import androidx.navigation.NavHostController
import de.baudorf.crm.BuildConfig
import de.baudorf.crm.CrmApp
import de.baudorf.crm.R
import de.baudorf.crm.daten.Ich

@Composable
fun MehrSeite(app: CrmApp, nav: NavHostController, ich: Ich?) {
    val context = LocalContext.current
    val zahlen = ladeModell("zahlen") { app.api.zahlen() }.daten
    var frage by remember { mutableStateOf(false) }
    Column(Modifier.fillMaxSize().verticalScroll(rememberScrollState()).padding(bottom = 24.dp)) {
        SeitenTitel(stringResource(R.string.mehr))
        Column(Modifier.padding(horizontal = 16.dp)) {
            if (ich != null) Karte(onClick = { context.webseite("${BuildConfig.AUTH_URL}/Account/Manage") }) {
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
                MenueZeile(Symbole.Kalender, stringResource(R.string.kalender), heute(zahlen?.termine)) { nav.navigate(ZielKalender) }
                Trennlinie()
                MenueZeile(Symbole.Aktivitaet, stringResource(R.string.aktivitaeten), heute(zahlen?.aktivitaeten)) { nav.navigate(ZielAktivitaeten) }
                Trennlinie()
                MenueZeile(Symbole.Haken, stringResource(R.string.aufgaben), zahlen?.aufgaben?.takeIf { it > 0 }?.toString()) { nav.navigate(ZielAufgaben) }
                Trennlinie()
                MenueZeile(Symbole.Suche, stringResource(R.string.suchprofile)) { nav.navigate(ZielSuchprofile) }
                Trennlinie()
                MenueZeile(Symbole.Extern, stringResource(R.string.crm_im_browser)) { context.webseite(BuildConfig.CRM_URL) }
            }
            GruppenTitel(stringResource(R.string.app))
            Karte {
                if (app.hinweise.moeglich) {
                    MenueZeile(Symbole.Glocke, stringResource(R.string.benachrichtigungen), if (app.hinweise.erlaubt()) null else stringResource(R.string.aus)) { nav.navigate(ZielBenachrichtigungen) }
                    Trennlinie()
                }
                Row(Modifier.fillMaxWidth().padding(start = 16.dp, end = 10.dp, top = 7.dp, bottom = 7.dp), Arrangement.spacedBy(14.dp), Alignment.CenterVertically) {
                    Icon(Symbole.Welt, null, Modifier.size(20.dp), tint = Farben.Text)
                    Text(stringResource(R.string.sprache), Modifier.weight(1f), style = Schrift.Lauf)
                    SprachWahl(app)
                }
                Trennlinie()
                MenueZeile(Symbole.Abmelden, stringResource(R.string.abmelden), winkel = false) { frage = true }
            }
            Text("${stringResource(R.string.version)} ${BuildConfig.VERSION_NAME}", Modifier.padding(start = 4.dp, top = 14.dp), style = Schrift.Klein, color = Farben.Leise)
        }
    }
    if (frage) AlertDialog(
        { frage = false }, { TextButton({ frage = false; app.abmelden() }) { Text(stringResource(R.string.abmelden), color = Farben.Rot) } },
        dismissButton = { TextButton({ frage = false }) { Text(stringResource(R.string.abbrechen)) } },
        text = { Text(stringResource(R.string.abmelden_frage), style = Schrift.Lauf) }, containerColor = Farben.Weiss,
    )
}

@Composable
private fun heute(anzahl: Int?): String? = anzahl?.takeIf { it > 0 }?.let { stringResource(R.string.n_heute, it) }
