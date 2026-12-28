package de.baudorf.crm.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.itemsIndexed
import androidx.compose.foundation.lazy.rememberLazyListState
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Text
import androidx.compose.material3.pulltorefresh.PullToRefreshBox
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.navigation.NavHostController
import de.baudorf.crm.CrmApp
import de.baudorf.crm.R
import de.baudorf.crm.daten.Kontakt
import de.baudorf.crm.daten.Kontakte
import de.baudorf.crm.daten.Verlauf
import de.baudorf.crm.daten.Verweis

private data class KontaktFilter(val q: String = "", val rolle: Int? = null)

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun KontakteSeite(app: CrmApp, nav: NavHostController) {
    val modell = listenModell<KontaktFilter, Kontakte, Kontakt>("kontakte", KontaktFilter()) { f, seite -> app.api.kontakte(f.q, f.rolle, seite).let { Blatt(it, it.zeilen, it.mehr) } }
    val kopf = modell.kopf
    val context = LocalContext.current
    var suche by rememberSaveable { mutableStateOf(modell.filter.q) }
    LaunchedEffect(suche) { modell.filtern(modell.filter.copy(q = suche.trim()), warten = 300) }
    MitPlus(nav) {
        Column(Modifier.fillMaxSize()) {
            SeitenTitel(stringResource(R.string.kontakte))
            Eingabe(suche, { suche = it }, stringResource(R.string.suche_kontakte), Modifier.padding(horizontal = 16.dp), Symbole.Suche, suche = true, maxLaenge = 100)
            if (kopf != null) ChipLeiste {
                Chip(stringResource(R.string.alle), modell.filter.rolle == null) { modell.filtern(modell.filter.copy(rolle = null)) }
                kopf.rollen.forEach { r -> Chip(r.name, modell.filter.rolle == r.id) { modell.filtern(modell.filter.copy(rolle = r.id)) } }
            }
            FehlerZeile(modell.fehler.takeIf { kopf != null })
            PullToRefreshBox(modell.laedt && kopf != null, modell::neuLaden, Modifier.fillMaxSize()) {
                val liste = rememberLazyListState()
                var letzter by rememberSaveable { mutableStateOf("") }
                LaunchedEffect(modell.filter) { modell.filter.toString().let { if (letzter.isNotEmpty() && letzter != it) liste.scrollToItem(0); letzter = it } }
                LazyColumn(Modifier.fillMaxSize(), liste, PaddingValues(start = 16.dp, end = 16.dp, bottom = 96.dp)) {
                    if (kopf == null) { item { Warten(modell.fehler, modell::neuLaden) }; return@LazyColumn }
                    if (modell.zeilen.isEmpty() && !modell.laedt) item { Hinweis(stringResource(R.string.nichts_gefunden)) }
                    itemsIndexed(modell.zeilen, { _, k -> k.id }) { i, k ->
                        val erste = i == 0 || buchstabe(modell.zeilen[i - 1]) != buchstabe(k)
                        val letzte = i == modell.zeilen.lastIndex || buchstabe(modell.zeilen[i + 1]) != buchstabe(k)
                        if (erste) Text(buchstabe(k), Modifier.padding(start = 4.dp, top = 14.dp, bottom = 6.dp), style = Schrift.Mini, color = Farben.Leise)
                        KartenTeil(erste, letzte, { nav.navigate(ZielKontakt(k.id)) }) {
                            Avatar(k.initialen)
                            Column(Modifier.weight(1f).padding(horizontal = 12.dp, vertical = 11.dp)) {
                                Text(k.name, style = Schrift.Zeile, maxLines = 1, overflow = TextOverflow.Ellipsis)
                                if (k.info != null) Text(k.info, style = Schrift.Klein, color = Farben.Text, maxLines = 1, overflow = TextOverflow.Ellipsis)
                            }
                            if (k.marke != null) Schild(k.marke, Modifier.widthIn(max = 110.dp).padding(end = if (k.telefon == null) 14.dp else 0.dp))
                            if (k.telefon != null) SymbolKnopf(Symbole.Telefon, "${stringResource(R.string.anrufen)}: ${k.name}", Farben.Gold) { context.anrufen(k.telefon) }
                        }
                    }
                    if (modell.mehr) item { LaunchedEffect(modell.zeilen.size) { modell.nachladen() }; Hinweis("…") }
                }
            }
        }
    }
}

/** Überschrift in der Liste: Anfangsbuchstabe ohne Umlaut, alles andere unter #. */
private fun buchstabe(k: Kontakt): String {
    val z = java.text.Normalizer.normalize(k.name.trim(), java.text.Normalizer.Form.NFD).firstOrNull() ?: return "#"
    return if (z.isLetter()) z.uppercase() else "#"
}

@Composable
fun KontaktSeite(app: CrmApp, nav: NavHostController, id: Int) {
    val modell = ladeModell("kontakt$id") { app.api.kontakt(id) }
    val d = modell.daten
    val context = LocalContext.current
    var reiter by rememberSaveable { mutableIntStateOf(0) }
    Column(Modifier.fillMaxSize()) {
        Kopfleiste(stringResource(R.string.kontakt), { nav.popBackStack() })
        if (d == null) { Warten(modell.fehler, modell::neuLaden); return }
        FehlerZeile(modell.fehler)
        Column(Modifier.weight(1f).verticalScroll(rememberScrollState()).navigationBarsPadding().padding(start = 16.dp, end = 16.dp, bottom = 24.dp), Arrangement.spacedBy(14.dp)) {
            Personenkopf(d.initialen, d.name, d.untertitel, d.marken)
            d.warnung?.let { Warnung(it) }
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                if (d.telefon != null) Kachel(stringResource(R.string.anrufen), Symbole.Telefon, dunkel = true) { context.anrufen(d.telefon) }
                if (d.whatsApp != null) Kachel(stringResource(R.string.whatsapp), Symbole.WhatsApp) { context.whatsApp(d.whatsApp) }
                if (d.email != null) Kachel(stringResource(R.string.email), Symbole.Post) { context.mailen(d.email) }
                Kachel(stringResource(R.string.notiz), Symbole.Notiz) { nav.navigate(ZielEintragNeu(false, kontaktId = d.id, bezug = d.name)) }
                Kachel(stringResource(R.string.aufgabe), Symbole.Haken) { nav.navigate(ZielAufgabeNeu(kontaktId = d.id, bezug = d.name)) }
            }
            Umschalter(listOf(R.string.details, R.string.verlauf, R.string.sucht).map { stringResource(it) }, reiter) { reiter = it }
            when (reiter) {
                1 -> VerlaufKarte(d.verlauf)
                0 -> {
                    if (d.angaben.isEmpty()) Karte { if (d.details.isEmpty()) Hinweis(stringResource(R.string.details_leer)) else Felder(d.details) }
                    d.angaben.forEach { AngabenKarte(it) }
                    if (d.merkmale.isNotEmpty()) Column { GruppenTitel(stringResource(R.string.investiert_in)); Merkmale(d.merkmale) }
                    if (d.objekte.isNotEmpty()) Column { Abschnitt(stringResource(R.string.objekte), d.objekte.size); VerweisKarte(d.objekte, app) { nav.navigate(ZielObjekt(it)) } }
                    if (d.vorgaenge.isNotEmpty()) Column { Abschnitt(stringResource(R.string.vorgaenge), d.vorgaenge.size); VerweisKarte(d.vorgaenge, app) { nav.navigate(ZielObjekt(it)) } }
                    if (d.personen.isNotEmpty()) Column { Abschnitt(stringResource(R.string.personen_firmen), d.personen.size); VerweisKarte(d.personen) { nav.navigate(ZielKontakt(it)) } }
                }
                else -> {
                    if (d.suche.isEmpty()) Karte { Hinweis(stringResource(R.string.sucht_leer)) }
                    d.suche.forEach { s ->
                        Karte {
                            Text(s.titel, Modifier.padding(start = 16.dp, top = 14.dp, end = 16.dp), style = Schrift.Zeile)
                            Felder(s.zeilen)
                        }
                    }
                }
            }
        }
    }
}

@Composable
private fun Umschalter(texte: List<String>, gewaehlt: Int, waehlen: (Int) -> Unit) {
    Row(Modifier.fillMaxWidth().background(Farben.Segment, RoundedCornerShape(12.dp)).padding(4.dp)) {
        texte.forEachIndexed { i, text ->
            Box(
                Modifier.weight(1f).clip(RoundedCornerShape(9.dp)).background(if (i == gewaehlt) Farben.Weiss else Farben.Segment).selectable(i == gewaehlt, role = Role.Tab) { waehlen(i) }.heightIn(min = 40.dp).padding(4.dp),
                Alignment.Center,
            ) { Text(text, style = Schrift.KleinFett, color = if (i == gewaehlt) Farben.Tinte else Farben.Text, maxLines = 1) }
        }
    }
}

@Composable
fun VerlaufKarte(verlauf: List<Verlauf>) = Karte {
    if (verlauf.isEmpty()) Hinweis(stringResource(R.string.verlauf_leer))
    verlauf.forEachIndexed { i, v ->
        if (i > 0) Trennlinie()
        Row(Modifier.fillMaxWidth().padding(14.dp), Arrangement.spacedBy(12.dp)) {
            SymbolFeld(
                when (v.art) { "anruf" -> Symbole.Telefon; "eingang" -> Symbole.Post; "aufgabe" -> Symbole.Haken; "termin" -> Symbole.Kalender; "aenderung" -> Symbole.Stift; else -> Symbole.Notiz }, gold = false,
            )
            Column(Modifier.weight(1f)) {
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    Text(v.titel, Modifier.weight(1f), style = Schrift.Zeile)
                    Text(v.zeit, style = Schrift.Klein, color = Farben.Leise)
                }
                if (v.text != null) Text(v.text, Modifier.padding(top = 2.dp), style = Schrift.Klein, color = Farben.Text, maxLines = 8, overflow = TextOverflow.Ellipsis)
                if (v.wer != null) Text(v.wer, Modifier.padding(top = 2.dp), style = Schrift.Mini, color = Farben.Leise)
            }
        }
    }
}

/** @param app gesetzt = die Zeilen sind Objekte, mit Foto wenn es eines gibt */
@Composable
fun VerweisKarte(zeilen: List<Verweis>, app: CrmApp? = null, oeffnen: (Int) -> Unit) = Karte {
    val context = LocalContext.current
    zeilen.forEachIndexed { i, v ->
        if (i > 0) Trennlinie()
        Row(Modifier.fillMaxWidth().clickable(enabled = v.id > 0) { oeffnen(v.id) }.heightIn(min = 64.dp).padding(start = 14.dp), verticalAlignment = Alignment.CenterVertically) {
            if (app != null && v.bild != null) Bild(app, null, v.bild, Modifier.size(40.dp).clip(RoundedCornerShape(10.dp)), 300) else SymbolFeld(if (app != null) Symbole.Gebaeude else Symbole.Person)
            Column(Modifier.weight(1f).padding(horizontal = 12.dp, vertical = 11.dp)) {
                Text(v.name, style = Schrift.Zeile, maxLines = 1, overflow = TextOverflow.Ellipsis)
                if (v.info != null) Text(v.info, style = Schrift.Klein, color = Farben.Text, maxLines = 1, overflow = TextOverflow.Ellipsis)
            }
            if (v.marke != null) Schild(v.marke, Modifier.padding(end = if (v.telefon == null) 14.dp else 0.dp))
            if (v.telefon != null) SymbolKnopf(Symbole.Telefon, "${stringResource(R.string.anrufen)}: ${v.name}", Farben.Gold) { context.anrufen(v.telefon) }
        }
    }
}
