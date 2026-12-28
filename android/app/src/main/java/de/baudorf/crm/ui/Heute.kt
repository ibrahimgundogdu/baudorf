package de.baudorf.crm.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxScope
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.selection.toggleable
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.FloatingActionButton
import androidx.compose.material3.FloatingActionButtonDefaults
import androidx.compose.material3.Icon
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.Text
import androidx.compose.material3.pulltorefresh.PullToRefreshBox
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextDecoration
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import androidx.navigation.NavHostController
import de.baudorf.crm.CrmApp
import de.baudorf.crm.R
import de.baudorf.crm.daten.Anfrage
import de.baudorf.crm.daten.Aufgabe
import de.baudorf.crm.daten.Marke
import de.baudorf.crm.daten.Termin
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.launch

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun HeuteSeite(app: CrmApp, nav: NavHostController) {
    val modell = ladeModell("heute") { app.api.heute() }
    val d = modell.daten
    val context = LocalContext.current
    val ungelesen by app.ungelesen.collectAsStateWithLifecycle()
    LaunchedEffect(d) { if (d != null) { app.neu.value = d.neu; app.ungelesen.value = d.ungelesen } }
    val abhaken = abhaken(app) { id, erledigt ->
        modell.daten = modell.daten?.let { h -> h.copy(aufgaben = h.aufgaben.map { if (it.id == id) it.copy(erledigt = erledigt) else it }, aufgabenOffen = h.aufgabenOffen + if (erledigt) -1 else 1) }
    }
    MitPlus(nav) {
        PullToRefreshBox(modell.laedt && d != null, modell::neuLaden, Modifier.fillMaxSize()) {
            LazyColumn(Modifier.fillMaxSize(), contentPadding = PaddingValues(bottom = 96.dp)) {
                item { SeitenTitel(stringResource(R.string.heute), d?.datum ?: " ") {
                    RundKnopf(Symbole.Kalender, stringResource(R.string.kalender)) { nav.navigate(ZielKalender) }
                    RundKnopf(Symbole.Glocke, stringResource(R.string.benachrichtigungen) + if (ungelesen > 0) ", " + stringResource(R.string.n_ungelesen, ungelesen) else "", ungelesen) { nav.navigate(ZielHinweise) }
                } }
                if (d == null) { item { Warten(modell.fehler, modell::neuLaden) }; return@LazyColumn }
                item { FehlerZeile(modell.fehler) }
                item { Box(Modifier.padding(Seitenrand)) { Abschnitt(stringResource(R.string.neue_anfragen), d.neu, stringResource(R.string.alle)) { nav.reiter(ZielEingang) } } }
                if (d.anfragen.isEmpty()) item { Karte(Modifier.padding(Seitenrand)) { Hinweis(stringResource(R.string.heute_leer)) } }
                items(d.anfragen, { "a${it.id}" }) { NeueAnfrage(it) { nav.navigate(ZielAnfrage(it.id)) } }
                if (d.termine.isNotEmpty()) {
                    item { Box(Modifier.padding(Seitenrand)) { Abschnitt(stringResource(R.string.termine), d.termine.size, stringResource(R.string.alle)) { nav.navigate(ZielKalender) } } }
                    item {
                        Karte(Modifier.padding(Seitenrand)) {
                            d.termine.forEachIndexed { i, t -> if (i > 0) Trennlinie(); TerminZeile(t) { nav.termin(t, context) } }
                        }
                    }
                }
                item { Box(Modifier.padding(Seitenrand)) { Abschnitt(stringResource(R.string.aufgaben), d.aufgabenOffen, stringResource(R.string.alle)) { nav.navigate(ZielAufgaben) } } }
                item {
                    Karte(Modifier.padding(Seitenrand)) {
                        if (d.aufgaben.isEmpty()) Hinweis(stringResource(R.string.aufgaben_leer))
                        d.aufgaben.forEachIndexed { i, a -> if (i > 0) Trennlinie(); AufgabenZeile(a) { abhaken(a, it) } }
                    }
                }
            }
        }
    }
}

/** Aufgabe sofort abhaken, bei Fehlern zurücknehmen, danach "Rückgängig" anbieten. */
@Composable
fun abhaken(app: CrmApp, anzeigen: (Int, Boolean) -> Unit): (Aufgabe, Boolean) -> Unit {
    val scope = rememberCoroutineScope()
    val meldung = LocalMeldung.current
    val context = LocalContext.current
    val text = stringResource(R.string.als_erledigt)
    fun setzen(a: Aufgabe, erledigt: Boolean) {
        anzeigen(a.id, erledigt)
        scope.launch {
            try {
                app.api.aufgabeErledigt(a.id, erledigt)
                if (erledigt) meldung(text) { setzen(a, false) }
            } catch (e: CancellationException) {
                throw e
            } catch (e: Exception) {
                anzeigen(a.id, !erledigt)
                meldung(context.fehlerText(e), null)
            }
        }
    }
    return ::setzen
}

@Composable
private fun NeueAnfrage(a: Anfrage, oeffnen: () -> Unit) {
    val context = LocalContext.current
    Karte(Modifier.padding(start = 16.dp, end = 16.dp, bottom = 10.dp), oeffnen) {
        Column(Modifier.padding(14.dp), Arrangement.spacedBy(12.dp)) {
            Row(horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                Avatar(a.initialen)
                Column(Modifier.weight(1f)) {
                    Row(Modifier.fillMaxWidth(), Arrangement.spacedBy(8.dp)) {
                        Text(a.name, Modifier.weight(1f), style = Schrift.Zeile, maxLines = 1, overflow = TextOverflow.Ellipsis)
                        Text(a.zeit, style = Schrift.Klein, color = Farben.Leise)
                    }
                    Text((a.marken.take(1).map { it.text } + a.text).joinToString(" · "), Modifier.padding(top = 2.dp), style = Schrift.Klein, color = Farben.Text, maxLines = 1, overflow = TextOverflow.Ellipsis)
                }
            }
            if (a.telefon != null) Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                Knopf(stringResource(R.string.anrufen), Modifier.weight(1f), Symbole.Telefon) { context.anrufen(a.telefon) }
                if (a.whatsApp != null) Knopf(stringResource(R.string.whatsapp), Modifier.weight(1f), Symbole.WhatsApp, dunkel = false) { context.whatsApp(a.whatsApp) }
            }
        }
    }
}

@Composable
private fun TerminZeile(t: Termin, oeffnen: () -> Unit) {
    Row(Modifier.fillMaxWidth().clickable(onClick = oeffnen).heightIn(min = 64.dp).padding(horizontal = 14.dp, vertical = 10.dp), Arrangement.spacedBy(12.dp), Alignment.CenterVertically) {
        SymbolFeld(if (t.art == "schluessel") Symbole.Schluessel else Symbole.Kalender)
        Column(Modifier.weight(1f)) {
            Text(t.titel, style = Schrift.Zeile, maxLines = 1, overflow = TextOverflow.Ellipsis, textDecoration = if (t.erledigt) TextDecoration.LineThrough else null)
            if (t.info != null) Text(t.info, style = Schrift.Klein, color = Farben.Text, maxLines = 1, overflow = TextOverflow.Ellipsis)
        }
        Schild(Marke(t.zeit, t.ton))
    }
}

@Composable
fun SymbolFeld(symbol: ImageVector, gold: Boolean = true) {
    Box(Modifier.size(40.dp).background(if (gold) Farben.GoldFlaeche else Farben.Segment, RoundedCornerShape(10.dp)), Alignment.Center) {
        Icon(symbol, null, Modifier.size(20.dp), tint = if (gold) Farben.Gold else Farben.Text)
    }
}

@Composable
fun AufgabenZeile(a: Aufgabe, setzen: (Boolean) -> Unit) {
    Row(
        Modifier.fillMaxWidth().toggleable(a.erledigt, role = Role.Checkbox, onValueChange = setzen).heightIn(min = 68.dp).padding(horizontal = 16.dp, vertical = 12.dp),
        Arrangement.spacedBy(12.dp), Alignment.CenterVertically,
    ) {
        Box(
            Modifier.size(24.dp).clip(CircleShape).background(if (a.erledigt) Farben.Gruen else Farben.Weiss).border(1.5.dp, if (a.erledigt) Farben.Gruen else Farben.KnopfRand, CircleShape),
            Alignment.Center,
        ) { if (a.erledigt) Icon(Symbole.Tick, null, Modifier.size(14.dp), tint = Farben.Weiss) }
        Column(Modifier.weight(1f)) {
            Text(a.titel, style = Schrift.Zeile, color = if (a.erledigt) Farben.Leise else Farben.Tinte, maxLines = 2, overflow = TextOverflow.Ellipsis, textDecoration = if (a.erledigt) TextDecoration.LineThrough else null)
            if (a.bezug != null) Text(a.bezug, style = Schrift.Klein, color = Farben.Text, maxLines = 1, overflow = TextOverflow.Ellipsis)
        }
        if (a.faellig != null) Schild(Marke(a.faellig, a.ton))
    }
}

@Composable
fun BoxScope.PlusKnopf(text: String, onClick: () -> Unit) = FloatingActionButton(
    onClick, Modifier.align(Alignment.BottomEnd).navigationBarsPadding().padding(16.dp).size(60.dp).semantics { contentDescription = text }, RoundedCornerShape(18.dp),
    containerColor = Farben.Tinte, contentColor = Farben.Weiss, elevation = FloatingActionButtonDefaults.elevation(4.dp),
) { Icon(Symbole.Plus, null, Modifier.size(24.dp)) }

/** Seite mit dem Plus-Knopf unten rechts und dem Blatt "Neu anlegen".
 * @param datum Tag, für den ein Termin oder eine Aufgabe vorgeschlagen wird, sonst heute. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun MitPlus(nav: NavHostController, datum: String? = null, inhalt: @Composable () -> Unit) {
    var offen by remember { mutableStateOf(false) }
    Box(Modifier.fillMaxSize()) {
        inhalt()
        PlusKnopf(stringResource(R.string.neu_anlegen)) { offen = true }
    }
    if (offen) ModalBottomSheet({ offen = false }, containerColor = Farben.Weiss) {
        @Composable
        fun Punkt(symbol: ImageVector, titel: Int, unter: Int, ziel: Any) = Row(
            Modifier.fillMaxWidth().clickable { offen = false; nav.navigate(ziel) }.padding(horizontal = 20.dp, vertical = 11.dp), Arrangement.spacedBy(14.dp), Alignment.CenterVertically,
        ) {
            SymbolFeld(symbol)
            Column {
                Text(stringResource(titel), style = Schrift.Zeile)
                Text(stringResource(unter), style = Schrift.Klein, color = Farben.Text)
            }
        }
        Column(Modifier.navigationBarsPadding().padding(bottom = 12.dp)) {
            Text(stringResource(R.string.neu_anlegen), Modifier.padding(start = 20.dp, bottom = 8.dp), style = Schrift.Name)
            Punkt(Symbole.Kalender, R.string.termin, R.string.termin_text, ZielTerminForm(datum = datum))
            Punkt(Symbole.Haken, R.string.aufgabe, R.string.aufgabe_text, ZielAufgabeNeu(datum = datum))
            Punkt(Symbole.Notiz, R.string.notiz, R.string.notiz_text, ZielEintragNeu(false))
            Punkt(Symbole.Telefon, R.string.anruf, R.string.anruf_text, ZielEintragNeu(true))
        }
    }
}
