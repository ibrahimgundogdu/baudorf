package de.baudorf.crm.ui

import android.os.Build
import androidx.activity.compose.BackHandler
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ColumnScope
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.RowScope
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.statusBarsPadding
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import de.baudorf.crm.BuildConfig
import de.baudorf.crm.CrmApp
import de.baudorf.crm.R
import de.baudorf.crm.daten.FreischaltenEingabe
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.launch

private const val STELLEN = 8

/** Erste Seite nach der Installation: ohne Code aus dem CRM geht die App nicht auf. */
@Composable
fun CodeSeite(app: CrmApp) {
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    var code by rememberSaveable { mutableStateOf("") }
    var fehler by remember { mutableStateOf<String?>(null) }
    var laedt by remember { mutableStateOf(false) }
    // Von der Sperre oder der Anmeldung hierher gekommen: dorthin zurück.
    val zurueck = app.telefon.vorher != null && !laedt
    BackHandler(zurueck) { app.telefon.weiter() }

    fun senden() {
        laedt = true
        scope.launch {
            try {
                val t = app.telefon
                val frei = app.api.freischalten(FreischaltenEingabe(code, t.vorher, t.modell(), Build.VERSION.RELEASE, BuildConfig.VERSION_NAME))
                app.ablehnung.value = null
                app.berichte.gehoert(frei.name)
                t.freigeschaltet(frei.schluessel, frei.name)
            } catch (e: CancellationException) {
                throw e
            } catch (e: Exception) {
                fehler = context.fehlerText(e)
            } finally {
                laedt = false
            }
        }
    }

    fun tippen(ziffer: Int) {
        if (laedt) return
        // Nach einem Fehler beginnt die nächste Ziffer von vorn.
        if (fehler != null || code.length >= STELLEN) code = ""
        fehler = null
        code += ziffer
        if (code.length == STELLEN) senden()
    }

    Column(Modifier.fillMaxSize().background(Farben.Tasten).navigationBarsPadding()) {
        Column(Modifier.weight(1f).fillMaxWidth().background(Farben.Grund).statusBarsPadding().padding(horizontal = 20.dp), horizontalAlignment = Alignment.CenterHorizontally) {
            Row(Modifier.fillMaxWidth().padding(top = 8.dp), verticalAlignment = Alignment.CenterVertically) {
                if (zurueck) SymbolKnopf(Symbole.PfeilLinks, stringResource(R.string.zurueck)) { app.telefon.weiter() }
                Spacer(Modifier.weight(1f))
                SprachWahl(app)
            }
            Column(Modifier.weight(1f).verticalScroll(rememberScrollState()).padding(vertical = 16.dp), Arrangement.Center, Alignment.CenterHorizontally) {
                Image(painterResource(R.drawable.emblem), null, Modifier.size(64.dp))
                Text(stringResource(R.string.code_titel), Modifier.padding(top = 24.dp, bottom = 8.dp).semantics { heading() }, style = Schrift.Name, textAlign = TextAlign.Center)
                Text(stringResource(R.string.code_text), Modifier.widthIn(max = 320.dp), style = Schrift.Lauf, color = Farben.Text, textAlign = TextAlign.Center)
                Kaestchen(code, fehler != null)
                Box(Modifier.semantics { liveRegion = LiveRegionMode.Polite }, Alignment.Center) {
                    if (laedt) CircularProgressIndicator(Modifier.size(20.dp), color = Farben.Gold, strokeWidth = 2.dp)
                    else Row(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalAlignment = Alignment.CenterVertically) {
                        if (fehler != null) Icon(Symbole.Achtung, null, Modifier.size(18.dp), tint = Farben.Rot)
                        Text(fehler ?: stringResource(R.string.code_gilt), style = Schrift.Klein, color = if (fehler != null) Farben.Rot else Farben.Text, textAlign = TextAlign.Center)
                    }
                }
            }
        }
        Column(Modifier.fillMaxWidth().padding(10.dp), Arrangement.spacedBy(8.dp)) {
            for (reihe in listOf(1..3, 4..6, 7..9)) Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) { reihe.forEach { Ziffer(it, ::tippen) } }
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                Spacer(Modifier.weight(1f))
                Ziffer(0, ::tippen)
                Taste({ if (!laedt) { fehler = null; code = code.dropLast(1) } }) { Icon(Symbole.Ruecktaste, stringResource(R.string.loeschen), Modifier.size(22.dp), tint = Farben.Tinte) }
            }
        }
    }
}

@Composable
private fun Kaestchen(code: String, falsch: Boolean) {
    val ansage = stringResource(R.string.code_stand, code.length, STELLEN)
    Row(Modifier.padding(vertical = 22.dp).widthIn(max = 372.dp).clearAndSetSemantics { contentDescription = ansage }, Arrangement.spacedBy(6.dp), Alignment.CenterVertically) {
        for (i in 0 until STELLEN) {
            if (i == STELLEN / 2) Text("·", style = Schrift.Abschnitt, color = Farben.Leise)
            val hier = !falsch && i == code.length
            val form = RoundedCornerShape(9.dp)
            Box(
                Modifier.weight(1f).height(50.dp).background(Farben.Weiss, form)
                    .border(if (hier) 1.5.dp else 1.dp, if (falsch) Farben.Rot else if (hier) Farben.Tinte else Farben.KnopfRand, form),
                Alignment.Center,
            ) { Text(code.getOrNull(i)?.toString().orEmpty(), style = Schrift.Name, color = if (falsch) Farben.Rot else Farben.Tinte) }
        }
    }
}

@Composable
private fun RowScope.Ziffer(zahl: Int, tippen: (Int) -> Unit) = Taste({ tippen(zahl) }) { Text("$zahl", style = Schrift.Name) }

@Composable
private fun RowScope.Taste(onClick: () -> Unit, inhalt: @Composable () -> Unit) =
    Box(Modifier.weight(1f).height(50.dp).clip(RoundedCornerShape(10.dp)).background(Farben.Weiss).clickable(role = Role.Button, onClick = onClick), Alignment.Center) { inhalt() }

@Composable
fun FreigeschaltetSeite(app: CrmApp) {
    // Wer von der alten Version kommt, ist schon angemeldet.
    if (app.anmeldung.angemeldet.value) return MeldungSeite(Symbole.Tick, Farben.ton("green"), stringResource(R.string.frei_titel), stringResource(R.string.frei_text, app.telefon.name)) {
        Knopf(stringResource(R.string.weiter), Modifier.fillMaxWidth()) { app.telefon.weiter() }
    }
    val anmelden = rememberAnmelden(app) { app.telefon.weiter() }
    BackHandler { app.telefon.weiter() }
    MeldungSeite(Symbole.Tick, Farben.ton("green"), stringResource(R.string.frei_titel), stringResource(R.string.frei_text, app.telefon.name) + " " + stringResource(R.string.frei_anmelden)) {
        anmelden.fehler?.let { Text(it, Modifier.fillMaxWidth().padding(bottom = 16.dp), style = Schrift.Klein, color = Farben.Rot, textAlign = TextAlign.Center) }
        Knopf(stringResource(R.string.anmelden_knopf), Modifier.fillMaxWidth(), Symbole.Schluessel, laedt = anmelden.laedt, onClick = anmelden.starten)
    }
}

@Composable
fun GesperrtSeite(app: CrmApp) = MeldungSeite(Symbole.Schloss, Farben.Rot to Farben.RotFlaeche, stringResource(R.string.gesperrt_titel), stringResource(R.string.gesperrt_text)) {
    Knopf(stringResource(R.string.neuer_code), Modifier.fillMaxWidth()) { app.telefon.neuerCode() }
}

@Composable
private fun MeldungSeite(symbol: ImageVector, farben: Pair<Color, Color>, titel: String, text: String, knoepfe: @Composable ColumnScope.() -> Unit) {
    Column(Modifier.fillMaxSize().background(Farben.Grund).safeDrawingPadding().padding(horizontal = 20.dp)) {
        Column(Modifier.weight(1f).fillMaxWidth().verticalScroll(rememberScrollState()), Arrangement.Center, Alignment.CenterHorizontally) {
            Box(Modifier.size(72.dp).background(farben.second, CircleShape), Alignment.Center) { Icon(symbol, null, Modifier.size(30.dp), tint = farben.first) }
            Text(titel, Modifier.padding(top = 24.dp, bottom = 8.dp).semantics { heading() }, style = Schrift.Name, textAlign = TextAlign.Center)
            Text(text, Modifier.widthIn(max = 350.dp), style = Schrift.Lauf, color = Farben.Text, textAlign = TextAlign.Center)
        }
        knoepfe()
        Spacer(Modifier.height(24.dp))
    }
}
