package de.baudorf.crm.ui

import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.Text
import androidx.compose.material3.rememberModalBottomSheetState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import de.baudorf.crm.CrmApp
import de.baudorf.crm.R
import de.baudorf.crm.daten.Lauf
import de.baudorf.crm.daten.NeueVersion

/** Angebot am unteren Rand: was neu ist, laden, installieren. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun VersionBlatt(app: CrmApp) {
    val a = app.aktualisierung
    val zeigen by a.zeigen.collectAsStateWithLifecycle()
    val neu by a.neu.collectAsStateWithLifecycle()
    val lauf by a.lauf.collectAsStateWithLifecycle()
    val v = neu?.takeIf { zeigen } ?: return
    val laedt = lauf as? Lauf.Laedt
    // Während des Ladens nur zuklappen, es geht im Hintergrund weiter.
    val zu = { if (a.lauf.value is Lauf.Laedt) a.zeigen.value = false else a.spaeter() }
    ModalBottomSheet(zu, sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true), containerColor = Farben.Weiss) {
        Column(Modifier.navigationBarsPadding().padding(start = 16.dp, end = 16.dp, bottom = 16.dp)) {
            Row(horizontalArrangement = Arrangement.spacedBy(14.dp), verticalAlignment = Alignment.CenterVertically) {
                Box(Modifier.size(60.dp).background(Farben.Segment, RoundedCornerShape(14.dp)), Alignment.Center) { Image(painterResource(R.drawable.emblem), null, Modifier.size(36.dp)) }
                Column {
                    Text(if (laedt != null) stringResource(R.string.version_laedt, v.name) else stringResource(R.string.version_neu), Modifier.semantics { heading() }, style = Schrift.Name)
                    Text(if (laedt != null) geladen(laedt, v) else "${stringResource(R.string.version)} ${v.name} · ${v.groesse}", style = Schrift.Klein, color = Farben.Text)
                }
            }
            Column(Modifier.weight(1f, fill = false).verticalScroll(rememberScrollState()).padding(vertical = 14.dp)) { v.neuerungen.forEach { Neuerung(it, Modifier.padding(vertical = 5.dp)) } }
            if (laedt != null) {
                Balken(laedt, v)
                Knopf(stringResource(R.string.abbrechen), Modifier.fillMaxWidth().padding(top = 14.dp), dunkel = false) { a.abbrechen() }
            } else {
                (lauf as? Lauf.Fehler)?.let { FehlerText(it) }
                Knopf(stringResource(R.string.version_jetzt), Modifier.fillMaxWidth(), Symbole.Laden) { a.starten() }
                Knopf(stringResource(R.string.spaeter), Modifier.fillMaxWidth().padding(top = 10.dp), dunkel = false) { a.spaeter() }
            }
            Text(stringResource(if (laedt != null) R.string.version_weiter else R.string.version_hinweis), Modifier.fillMaxWidth().padding(top = 14.dp), style = Schrift.Klein, color = Farben.Text, textAlign = TextAlign.Center)
        }
    }
}

/** Das CRM nimmt diese Version nicht mehr an. */
@Composable
fun PflichtSeite(app: CrmApp) {
    val a = app.aktualisierung
    val neu by a.neu.collectAsStateWithLifecycle()
    val lauf by a.lauf.collectAsStateWithLifecycle()
    val v = neu
    val laedt = lauf as? Lauf.Laedt
    Column(Modifier.fillMaxSize().background(Farben.Grund).safeDrawingPadding().padding(horizontal = 20.dp), horizontalAlignment = Alignment.CenterHorizontally) {
        Column(Modifier.weight(1f).verticalScroll(rememberScrollState()), Arrangement.Center, Alignment.CenterHorizontally) {
            Image(painterResource(R.drawable.emblem), null, Modifier.size(64.dp))
            Text(stringResource(R.string.pflicht_titel), Modifier.padding(top = 24.dp, bottom = 8.dp).semantics { heading() }, style = Schrift.Name)
            Text(stringResource(R.string.pflicht_text), Modifier.padding(bottom = 22.dp), style = Schrift.Lauf, color = Farben.Text, textAlign = TextAlign.Center)
            if (v != null) Karte {
                v.neuerungen.forEachIndexed { i, text ->
                    if (i > 0) Trennlinie()
                    Neuerung(text, Modifier.padding(horizontal = 14.dp, vertical = 12.dp))
                }
            }
        }
        (lauf as? Lauf.Fehler)?.let { FehlerText(it) }
        when {
            v == null -> Knopf(stringResource(R.string.nochmal), Modifier.fillMaxWidth(), dunkel = false) { app.telefonMelden() }
            laedt != null -> { Balken(laedt, v); Spacer(Modifier.height(14.dp)); Knopf(stringResource(R.string.abbrechen), Modifier.fillMaxWidth(), dunkel = false) { a.abbrechen() } }
            else -> Knopf(stringResource(R.string.version_installieren, v.name), Modifier.fillMaxWidth(), Symbole.Laden) { a.starten() }
        }
        Text(
            if (v == null) "" else if (laedt != null) geladen(laedt, v) else stringResource(R.string.version_wlan, v.groesse),
            Modifier.padding(top = 12.dp, bottom = 24.dp), style = Schrift.Klein, color = Farben.Text, textAlign = TextAlign.Center,
        )
    }
}

@Composable
private fun Neuerung(text: String, modifier: Modifier) = Row(modifier, Arrangement.spacedBy(12.dp)) {
    Icon(Symbole.Haken, null, Modifier.padding(top = 1.dp).size(18.dp), tint = Farben.Gruen)
    Text(text, Modifier.weight(1f), style = Schrift.Lauf)
}

@Composable
private fun Balken(laedt: Lauf.Laedt, v: NeueVersion) = LinearProgressIndicator(
    { (laedt.bytes.toFloat() / v.bytes.coerceAtLeast(1)).coerceIn(0f, 1f) }, Modifier.fillMaxWidth().height(5.dp),
    color = Farben.Gold, trackColor = Farben.GoldFlaeche, gapSize = 0.dp, drawStopIndicator = {},
)

@Composable
private fun FehlerText(f: Lauf.Fehler) = Text(stringResource(f.text), Modifier.fillMaxWidth().padding(bottom = 12.dp), style = Schrift.Klein, color = Farben.Rot, textAlign = TextAlign.Center)

@Composable
private fun geladen(l: Lauf.Laedt, v: NeueVersion) = stringResource(R.string.version_geladen, (l.bytes / (1024 * 1024)).toInt(), v.groesse)
