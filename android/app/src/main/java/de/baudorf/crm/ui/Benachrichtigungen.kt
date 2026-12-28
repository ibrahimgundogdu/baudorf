package de.baudorf.crm.ui

import android.Manifest
import android.content.Context
import android.content.Intent
import android.os.Build
import android.provider.Settings
import androidx.activity.compose.BackHandler
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.selection.toggleable
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.Switch
import androidx.compose.material3.SwitchDefaults
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.LifecycleResumeEffect
import androidx.navigation.NavHostController
import de.baudorf.crm.CrmApp
import de.baudorf.crm.R
import de.baudorf.crm.daten.HinweisWahl
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.launch

/** Fragt Android nach der Erlaubnis. Lehnt das System ohne Rückfrage ab, hilft nur noch die Seite in den Einstellungen. */
@Composable
private fun erlaubnisFrage(app: CrmApp, einstellungen: Boolean, fertig: () -> Unit): () -> Unit {
    val context = LocalContext.current
    val frage = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { ja ->
        if (!ja && einstellungen) context.hinweisEinstellungen()
        if (ja) app.geraetMelden()
        fertig()
    }
    return { if (Build.VERSION.SDK_INT >= 33) frage.launch(Manifest.permission.POST_NOTIFICATIONS) else { context.hinweisEinstellungen(); fertig() } }
}

private fun Context.hinweisEinstellungen() = startActivity(Intent(Settings.ACTION_APP_NOTIFICATION_SETTINGS).putExtra(Settings.EXTRA_APP_PACKAGE, packageName))

/** Einmal nach der ersten Anmeldung. */
@Composable
fun ErlaubenSeite(app: CrmApp) {
    val erlauben = erlaubnisFrage(app, false) { app.hinweise.gefragt() }
    BackHandler { app.hinweise.gefragt() }
    Column(Modifier.fillMaxSize().background(Farben.Grund).safeDrawingPadding().padding(horizontal = 20.dp)) {
        Column(Modifier.weight(1f).verticalScroll(rememberScrollState()).padding(top = 48.dp, bottom = 16.dp)) {
            Text(stringResource(R.string.hinweise_titel), Modifier.semantics { heading() }, style = Schrift.Titel)
            Text(stringResource(R.string.hinweise_text), Modifier.padding(top = 6.dp, bottom = 10.dp), style = Schrift.Lauf, color = Farben.Text)
            Punkt(Symbole.Post, R.string.neue_anfragen, R.string.hinweise_anfragen_text)
            Punkt(Symbole.Kalender, R.string.kanal_termine, R.string.hinweise_termine_text)
            Punkt(Symbole.Haken, R.string.uebersicht_morgen, R.string.hinweise_morgen_text)
            Punkt(Symbole.Schloss, R.string.ohne_kundendaten, R.string.ohne_kundendaten_text)
        }
        Knopf(stringResource(R.string.erlauben), Modifier.fillMaxWidth(), Symbole.Glocke, onClick = erlauben)
        Knopf(stringResource(R.string.spaeter), Modifier.fillMaxWidth().padding(top = 10.dp, bottom = 24.dp), dunkel = false) { app.hinweise.gefragt() }
    }
}

@Composable
private fun Punkt(symbol: ImageVector, titel: Int, text: Int) = Row(Modifier.fillMaxWidth().padding(vertical = 12.dp), Arrangement.spacedBy(14.dp), Alignment.CenterVertically) {
    SymbolFeld(symbol)
    Column {
        Text(stringResource(titel), style = Schrift.Zeile)
        Text(stringResource(text), style = Schrift.Klein, color = Farben.Text)
    }
}

@Composable
fun BenachrichtigungenSeite(app: CrmApp, nav: NavHostController) {
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    val meldung = LocalMeldung.current
    var erlaubt by remember { mutableStateOf(app.hinweise.erlaubt()) }
    var menue by remember { mutableStateOf(false) }
    var lauf by remember { mutableIntStateOf(0) }
    val modell = ladeModell("hinweise$erlaubt") { app.hinweise.melden() ?: throw CancellationException() }
    LifecycleResumeEffect(Unit) {
        erlaubt = app.hinweise.erlaubt()
        onPauseOrDispose { }
    }
    val gesendet = stringResource(R.string.probe_gesendet)
    val stand = modell.daten
    fun setzen(neu: HinweisWahl) {
        val alt = modell.daten ?: return
        val nr = ++lauf
        modell.daten = alt.copy(einstellungen = neu)
        scope.launch {
            try {
                app.hinweise.melden(neu)
            } catch (e: CancellationException) {
                throw e
            } catch (e: Exception) {
                meldung(context.fehlerText(e), null)
                if (nr == lauf) modell.neuLaden()
            }
        }
    }
    Column(Modifier.fillMaxSize()) {
        Kopfleiste(stringResource(R.string.benachrichtigungen), { nav.popBackStack() }) {
            if (erlaubt && stand != null) Box {
                SymbolKnopf(Symbole.Mehr, stringResource(R.string.weitere)) { menue = true }
                DropdownMenu(menue, { menue = false }, containerColor = Farben.Weiss) {
                    DropdownMenuItem({ Text(stringResource(R.string.probe_senden), style = Schrift.Lauf) }, {
                        menue = false
                        scope.launch {
                            try {
                                app.hinweise.probe()
                                meldung(gesendet, null)
                            } catch (e: CancellationException) {
                                throw e
                            } catch (e: Exception) {
                                meldung(context.fehlerText(e), null)
                            }
                        }
                    })
                    DropdownMenuItem({ Text(stringResource(R.string.ton_einstellen), style = Schrift.Lauf) }, { menue = false; context.hinweisEinstellungen() })
                }
            }
        }
        Column(Modifier.weight(1f).verticalScroll(rememberScrollState()).navigationBarsPadding().padding(start = 16.dp, end = 16.dp, bottom = 24.dp)) {
            when {
                !erlaubt -> {
                    val erlauben = erlaubnisFrage(app, true) { erlaubt = app.hinweise.erlaubt() }
                    Karte(Modifier.padding(top = 8.dp)) {
                        Column(Modifier.padding(16.dp)) {
                            Text(stringResource(R.string.hinweise_aus), style = Schrift.Zeile)
                            Text(stringResource(R.string.hinweise_aus_text), Modifier.padding(top = 4.dp, bottom = 16.dp), style = Schrift.Klein, color = Farben.Text)
                            Knopf(stringResource(R.string.erlauben), Modifier.fillMaxWidth(), Symbole.Glocke, onClick = erlauben)
                        }
                    }
                }
                stand == null -> Warten(modell.fehler) { modell.neuLaden() }
                else -> {
                    val e = stand.einstellungen
                    if (!stand.aktiv) Text(stringResource(R.string.hinweise_server), Modifier.padding(4.dp), style = Schrift.Klein, color = Farben.ton("amber").first)
                    GruppenTitel(stringResource(R.string.anfragen))
                    Karte {
                        Schalter(R.string.baudorf_de, R.string.web_text, e.web) { setzen(e.copy(web = it)) }
                        if (stand.care) { Trennlinie(); Schalter(R.string.property_care, R.string.care_text, e.propertyCare) { setzen(e.copy(propertyCare = it)) } }
                        Trennlinie()
                        Schalter(R.string.widerrufe, R.string.immer_sofort, e.widerrufe) { setzen(e.copy(widerrufe = it)) }
                    }
                    GruppenTitel(stringResource(R.string.mein_tag))
                    Karte {
                        Schalter(R.string.uebersicht_morgen, R.string.um_acht, e.morgen) { setzen(e.copy(morgen = it)) }
                        Trennlinie()
                        Schalter(R.string.faellige_aufgaben, null, e.aufgaben, e.morgen) { setzen(e.copy(aufgaben = it)) }
                        if (stand.care) { Trennlinie(); Schalter(R.string.besuche_wartung, null, e.besuche, e.morgen) { setzen(e.copy(besuche = it)) } }
                    }
                    GruppenTitel(stringResource(R.string.ruhe))
                    Karte {
                        Schalter(R.string.nachtruhe, R.string.nachtruhe_text, e.nachtruhe) { setzen(e.copy(nachtruhe = it)) }
                        Trennlinie()
                        Schalter(R.string.sonntag_stumm, null, e.sonntag) { setzen(e.copy(sonntag = it)) }
                    }
                    Text(stringResource(R.string.ruhe_text), Modifier.padding(start = 4.dp, end = 4.dp, top = 14.dp), style = Schrift.Klein, color = Farben.Leise)
                    Text(stringResource(R.string.nie_namen), Modifier.padding(start = 4.dp, end = 4.dp, top = 8.dp), style = Schrift.Klein, color = Farben.Leise)
                }
            }
        }
    }
}

@Composable
private fun Schalter(titel: Int, text: Int?, an: Boolean, aktiv: Boolean = true, aendern: (Boolean) -> Unit) = Row(
    Modifier.fillMaxWidth().toggleable(an, enabled = aktiv, role = Role.Switch, onValueChange = aendern).heightIn(min = 56.dp).padding(horizontal = 16.dp, vertical = 8.dp),
    Arrangement.spacedBy(12.dp), Alignment.CenterVertically,
) {
    Column(Modifier.weight(1f)) {
        Text(stringResource(titel), style = Schrift.Lauf, color = if (aktiv) Farben.Tinte else Farben.Leise)
        if (text != null) Text(stringResource(text), style = Schrift.Klein, color = Farben.Text)
    }
    Umschalter(an, aktiv)
}

@Composable
internal fun Umschalter(an: Boolean, aktiv: Boolean = true) =
    Switch(an, null, enabled = aktiv, colors = SwitchDefaults.colors(checkedTrackColor = Farben.Tinte, uncheckedTrackColor = Farben.Segment, uncheckedThumbColor = Farben.Leise, uncheckedBorderColor = Farben.KnopfRand))
