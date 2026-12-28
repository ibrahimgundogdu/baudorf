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
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.itemsIndexed
import androidx.compose.foundation.lazy.rememberLazyListState
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.selection.SelectionContainer
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.pulltorefresh.PullToRefreshBox
import androidx.compose.material3.rememberModalBottomSheetState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.produceState
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.text.style.TextDecoration
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.navigation.NavHostController
import de.baudorf.crm.BuildConfig
import de.baudorf.crm.CrmApp
import de.baudorf.crm.R
import de.baudorf.crm.daten.Aktivitaet
import de.baudorf.crm.daten.Aktivitaeten
import de.baudorf.crm.daten.Datensatz
import de.baudorf.crm.daten.Eintrag
import de.baudorf.crm.daten.Wechsel
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import java.time.LocalDate
import java.time.format.DateTimeFormatter

/** @param zeitraum "", "heute", "7", "30" oder "eigen" (dann von und bis) */
internal data class AktivFilter(
    val art: String = "", val q: String = "", val zeitraum: String = "", val von: LocalDate? = null, val bis: LocalDate? = null,
    val person: String? = null, val bezug: Bezug? = null,
) {
    val gefiltert get() = zeitraum != "" || person != null || bezug != null

    fun werte(): Array<Pair<String, String?>> {
        val heute = LocalDate.now()
        val (ab, ende) = when (zeitraum) {
            "heute" -> heute to heute
            "7" -> heute.minusDays(6) to heute
            "30" -> heute.minusDays(29) to heute
            "eigen" -> von to bis
            else -> null to null
        }
        return arrayOf(
            "art" to art, "q" to q, "von" to ab?.toString(), "bis" to ende?.toString(), "person" to person,
            "kontaktId" to bezug?.kontaktId?.toString(), "objektId" to bezug?.objektId?.toString(),
        )
    }
}

private val TAG = DateTimeFormatter.ofPattern("dd.MM.yyyy")

private fun symbol(art: String): ImageVector = when (art) {
    "telefonat" -> Symbole.Telefon
    "termin" -> Symbole.Kalender
    "aufgabe" -> Symbole.Haken
    "aenderung" -> Symbole.Stift
    "anfrage" -> Symbole.Post
    else -> Symbole.Notiz
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun AktivitaetenSeite(app: CrmApp, nav: NavHostController) {
    val modell = listenModell<AktivFilter, Aktivitaeten, Aktivitaet>("aktivitaeten", app.aktivFilter) { f, seite -> app.api.aktivitaeten(seite, *f.werte()).let { Blatt(it, it.zeilen, it.mehr) } }
    val f = modell.filter
    var blatt by remember { mutableStateOf(false) }
    // Kommt zwischen zwei Seiten etwas dazu, stünde sonst eine Zeile doppelt da.
    val zeilen = remember(modell.zeilen) { modell.zeilen.distinctBy { it.id } }
    fun setzen(neu: AktivFilter) {
        app.aktivFilter = neu.copy(art = "", q = "") // Zeitraum, Person und Bezug gelten bis zum Zurücksetzen
        modell.filtern(neu)
    }
    MitPlus(nav) {
        Column(Modifier.fillMaxSize()) {
            SuchKopf(stringResource(R.string.aktivitaeten), stringResource(R.string.suche_aktivitaeten), f.q, f.gefiltert, { nav.popBackStack() }, { blatt = true }) { modell.filtern(modell.filter.copy(q = it), warten = 300) }
            ChipLeiste {
                listOf("" to R.string.alle, "notiz" to R.string.notizen, "telefonat" to R.string.telefonate, "termin" to R.string.termine, "aufgabe" to R.string.aufgaben, "aenderung" to R.string.aenderungen)
                    .forEach { (wert, name) -> Chip(stringResource(name), f.art == wert) { modell.filtern(f.copy(art = wert)) } }
            }
            if (f.gefiltert) FilterZeile(listOfNotNull(zeitraumText(f), f.person, f.bezug?.name).joinToString(", ")) { setzen(AktivFilter(f.art, f.q)) }
            FehlerZeile(modell.fehler.takeIf { modell.kopf != null })
            PullToRefreshBox(modell.laedt && modell.kopf != null, modell::neuLaden, Modifier.fillMaxSize()) {
                val liste = rememberLazyListState()
                ObenBeiWechsel(f, liste)
                LazyColumn(Modifier.fillMaxSize(), liste, PaddingValues(start = 16.dp, end = 16.dp, bottom = 96.dp)) {
                    if (modell.kopf == null) { item { Warten(modell.fehler, modell::neuLaden) }; return@LazyColumn }
                    if (zeilen.isEmpty() && !modell.laedt) item { Hinweis(stringResource(R.string.nichts_gefunden)) }
                    itemsIndexed(zeilen, { _, z -> z.id }) { i, z ->
                        val erste = i == 0 || zeilen[i - 1].tag != z.tag
                        val letzte = i == zeilen.lastIndex || zeilen[i + 1].tag != z.tag
                        if (erste) GruppenTitel(z.tag)
                        KartenTeil(erste, letzte, { nav.navigate(if (z.terminId != null) ZielTermin(z.terminId) else ZielEintrag(z.id)) }) { AktivitaetZeile(z) }
                    }
                    if (modell.mehr) item { LaunchedEffect(modell.zeilen.size) { modell.nachladen() }; Hinweis("…") }
                }
            }
        }
    }
    if (blatt) FilterBlatt(app, f, { blatt = false }, ::setzen)
}

@Composable
private fun AktivitaetZeile(z: Aktivitaet) {
    val (schrift, flaeche) = Farben.ton(z.ton)
    Row(Modifier.fillMaxWidth().padding(end = 14.dp, top = 12.dp, bottom = 12.dp), Arrangement.spacedBy(12.dp)) {
        Box(Modifier.size(36.dp).background(flaeche, RoundedCornerShape(9.dp)), Alignment.Center) { Icon(symbol(z.art), null, Modifier.size(18.dp), tint = schrift) }
        Column(Modifier.weight(1f)) {
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                Text(z.titel, Modifier.weight(1f), style = Schrift.Zeile, maxLines = 1, overflow = TextOverflow.Ellipsis)
                if (z.uhr != "") Text(z.uhr, style = Schrift.Klein, color = Farben.Leise)
            }
            if (z.text != null) Text(z.text, Modifier.padding(top = 1.dp), style = Schrift.Klein, color = Farben.Text, maxLines = 2, overflow = TextOverflow.Ellipsis)
            Text(z.von, Modifier.padding(top = 2.dp), style = Schrift.Mini, color = Farben.Leise, maxLines = 1, overflow = TextOverflow.Ellipsis)
        }
    }
}

@Composable
private fun zeitraumText(f: AktivFilter): String? = when (f.zeitraum) {
    "" -> null
    "heute" -> stringResource(R.string.heute)
    "7" -> stringResource(R.string.sieben_tage)
    "30" -> stringResource(R.string.dreissig_tage)
    else -> listOfNotNull(f.von?.let { "${stringResource(R.string.von)} ${it.format(TAG)}" }, f.bis?.let { "${stringResource(R.string.bis)} ${it.format(TAG)}" }).joinToString(" ").ifEmpty { null }
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun FilterBlatt(app: CrmApp, start: AktivFilter, schliessen: () -> Unit, uebernehmen: (AktivFilter) -> Unit) {
    var f by remember { mutableStateOf(start) }
    var dialog by remember { mutableStateOf("") }
    val personen by produceState(listOfNotNull(start.person)) { value = try { app.api.aktivitaetenPersonen() } catch (e: CancellationException) { throw e } catch (_: Exception) { value } }
    val anzahl by produceState<Int?>(null, f) {
        value = null
        delay(250)
        value = try { app.api.aktivitaetenAnzahl(*f.werte()) } catch (e: CancellationException) { throw e } catch (_: Exception) { null }
    }
    ModalBottomSheet(schliessen, sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true), containerColor = Farben.Weiss) {
        Column(Modifier.navigationBarsPadding().padding(start = 16.dp, end = 16.dp, bottom = 16.dp)) {
            BlattKopf(stringResource(R.string.filtern), stringResource(R.string.gilt_bis), f.gefiltert) { f = AktivFilter(f.art, f.q) }
            Column(Modifier.weight(1f, fill = false).verticalScroll(rememberScrollState())) {
                FeldTitel(stringResource(R.string.zeitraum))
                Auswahlen {
                    listOf("heute" to R.string.heute, "7" to R.string.sieben_tage, "30" to R.string.dreissig_tage, "eigen" to R.string.zeitraum).forEach { (wert, name) ->
                        // Noch einmal antippen hebt die Wahl auf.
                        Chip(stringResource(name), f.zeitraum == wert) { f = f.copy(zeitraum = if (f.zeitraum == wert) "" else wert) }
                    }
                }
                if (f.zeitraum == "eigen") Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                    listOf(Triple("von", R.string.von, f.von), Triple("bis", R.string.bis, f.bis)).forEach { (wert, name, tag) ->
                        Column(Modifier.weight(1f)) {
                            FeldTitel(stringResource(name))
                            AuswahlFeld(tag?.format(TAG) ?: stringResource(R.string.datum), Symbole.Kalender, tag == null) { dialog = wert }
                        }
                    }
                }
                FeldTitel(stringResource(R.string.person))
                Auswahlen {
                    Chip(stringResource(R.string.alle), f.person == null) { f = f.copy(person = null) }
                    personen.forEach { p -> Chip(p, f.person == p) { f = f.copy(person = p) } }
                }
                FeldTitel(stringResource(R.string.kontakt_oder_objekt))
                MitEntfernen(f.bezug != null, { f = f.copy(bezug = null) }) {
                    AuswahlFeld(f.bezug?.name ?: stringResource(R.string.zuordnen), if (f.bezug?.objektId != null) Symbole.Gebaeude else Symbole.Person, f.bezug == null) { dialog = "bezug" }
                }
            }
            Knopf(anzahl?.let { pluralStringResource(R.plurals.aktivitaeten_anzeigen, it, it) } ?: stringResource(R.string.anzeigen), Modifier.fillMaxWidth().padding(top = 16.dp)) { uebernehmen(f); schliessen() }
        }
    }
    when (dialog) {
        "von" -> DatumDialog(f.von ?: LocalDate.now(), { dialog = "" }) { f = f.copy(von = it) }
        "bis" -> DatumDialog(f.bis ?: LocalDate.now(), { dialog = "" }) { f = f.copy(bis = it) }
        "bezug" -> BezugBlatt(app, stringResource(R.string.zuordnen), true, true, { dialog = "" }) { f = f.copy(bezug = it) }
    }
}

// ---------------- Ein Eintrag

@Composable
fun EintragSeite(app: CrmApp, nav: NavHostController, id: String) {
    val modell = ladeModell("eintrag") { app.api.eintrag(id) }
    val d = modell.daten
    val context = LocalContext.current
    var menue by remember { mutableStateOf(false) }
    var frage by remember { mutableStateOf(false) }
    Column(Modifier.fillMaxSize()) {
        Kopfleiste(d?.kopf.orEmpty(), { nav.popBackStack() }) {
            if (d?.aendernId != null) {
                SymbolKnopf(Symbole.Stift, stringResource(R.string.bearbeiten)) { nav.navigate(ZielEintragNeu(d.art == "telefonat", id = d.aendernId)) }
                Box {
                    SymbolKnopf(Symbole.Mehr, stringResource(R.string.weitere)) { menue = true }
                    DropdownMenu(menue, { menue = false }, containerColor = Farben.Weiss) {
                        DropdownMenuItem({ Text(stringResource(R.string.loeschen), style = Schrift.Lauf, color = Farben.Rot) }, { menue = false; frage = true })
                    }
                }
            }
        }
        FehlerZeile(modell.fehler.takeIf { d != null })
        if (d == null) { Warten(modell.fehler, modell::neuLaden); return@Column }
        val fuss = d.art != "aenderung" || d.datensatz?.offen == true
        Column(
            Modifier.weight(1f).verticalScroll(rememberScrollState()).padding(horizontal = 16.dp).padding(bottom = 24.dp).then(if (fuss) Modifier else Modifier.navigationBarsPadding()),
            Arrangement.spacedBy(16.dp),
        ) {
            Column(Modifier.padding(top = 6.dp)) {
                Schilder(d.marken)
                Text(d.titel, Modifier.padding(top = 8.dp), style = Schrift.Titel)
                Text(d.wer, Modifier.padding(top = 4.dp), style = Schrift.Lauf, color = Farben.Text)
            }
            if (d.text != null || d.felder.isNotEmpty()) Karte {
                Column(Modifier.padding(16.dp)) {
                    Text(d.textTitel, Modifier.padding(bottom = 6.dp), style = Schrift.KleinFett, color = Farben.Text)
                    SelectionContainer { Column { if (d.text != null) Text(d.text, style = Schrift.Lauf); d.felder.forEach { WechselZeile(it) } } }
                }
            }
            Bezuege(d, nav)
            if (d.angelegt != null) Text(d.angelegt, Modifier.padding(horizontal = 4.dp), style = Schrift.Klein, color = Farben.Leise)
        }
        if (fuss) Fussleiste {
            val ziel = d.datensatz
            if (ziel != null) Knopf(
                stringResource(when (ziel.ziel) { "objekt" -> R.string.objekt_oeffnen; "kontakt" -> R.string.kontakt_oeffnen; "suchprofil" -> R.string.suchprofil_oeffnen; else -> R.string.oeffnen }),
                Modifier.weight(1f), datensatzSymbol(ziel),
            ) { nav.datensatz(ziel, context) }
            else {
                Knopf(stringResource(R.string.aufgabe), Modifier.weight(1f), Symbole.Haken, dunkel = d.telefon == null) {
                    nav.navigate(if (d.kontaktId != null) ZielAufgabeNeu(kontaktId = d.kontaktId, bezug = d.kontaktName) else ZielAufgabeNeu(objektId = d.objektId, bezug = d.objektName))
                }
                if (d.telefon != null) Knopf(stringResource(R.string.anrufen), Modifier.weight(1f), Symbole.Telefon) { context.anrufen(d.telefon) }
            }
        }
    }
    if (frage && d?.aendernId != null) LoeschenDialog(stringResource(R.string.eintrag_loeschen_frage), { frage = false }, nav) { app.api.eintragLoeschen(d.aendernId) }
}

private val Datensatz.offen get() = ziel != null || link != null

private fun datensatzSymbol(d: Datensatz) = when (d.ziel) {
    "kontakt" -> Symbole.Person
    "objekt" -> Symbole.Gebaeude
    "suchprofil" -> Symbole.Suche
    "anfrage" -> Symbole.Post
    "termin" -> Symbole.Kalender
    "eintrag" -> Symbole.Notiz
    else -> if (d.link != null) Symbole.Extern else Symbole.Notiz
}

/** In der App öffnen, was die App zeigen kann, sonst die Seite im CRM. */
private fun NavHostController.datensatz(d: Datensatz, context: android.content.Context) = when (d.ziel) {
    "kontakt" -> navigate(ZielKontakt(d.id))
    "objekt" -> navigate(ZielObjekt(d.id))
    "suchprofil" -> navigate(ZielSuchprofil(d.id))
    "anfrage" -> navigate(ZielAnfrage(d.id))
    "termin" -> navigate(ZielTermin(d.id))
    "eintrag" -> navigate(ZielEintrag("a${d.id}"))
    else -> context.webseite(BuildConfig.CRM_URL + d.link.orEmpty())
}

@Composable
private fun WechselZeile(w: Wechsel) = Row(Modifier.fillMaxWidth().padding(vertical = 6.dp), Arrangement.spacedBy(12.dp)) {
    Text(w.name, Modifier.weight(.34f), style = Schrift.Klein, color = Farben.Text)
    Row(Modifier.weight(.66f), Arrangement.spacedBy(8.dp), Alignment.CenterVertically) {
        if (w.alt != null) {
            Text(w.alt, Modifier.weight(1f, fill = false), style = Schrift.Klein, color = Farben.Leise, textDecoration = TextDecoration.LineThrough)
            Icon(Symbole.PfeilRechts, stringResource(R.string.jetzt), Modifier.size(14.dp), tint = Farben.Leise)
        }
        Text(w.neu, Modifier.weight(1f, fill = false), style = Schrift.KleinFett)
    }
}

@Composable
private fun Bezuege(d: Eintrag, nav: NavHostController) {
    val context = LocalContext.current
    val zeilen = buildList<@Composable () -> Unit> {
        if (d.quelle != null) add { Angabe(Symbole.Welt, d.quelle.name, d.quelle.info) }
        if (d.datensatz != null) add { Angabe(datensatzSymbol(d.datensatz), d.datensatz.name, d.datensatz.info.removePrefix(d.datensatz.name + "\n"), if (d.datensatz.offen) ({ nav.datensatz(d.datensatz, context) }) else null) }
        if (d.kontaktId != null) add { Angabe(Symbole.Person, d.kontaktName.orEmpty(), d.telefon) { nav.navigate(ZielKontakt(d.kontaktId)) } }
        if (d.objektId != null) add { Angabe(Symbole.Gebaeude, d.objektName.orEmpty(), d.objektInfo) { nav.navigate(ZielObjekt(d.objektId)) } }
    }
    if (zeilen.isNotEmpty()) Karte { zeilen.forEachIndexed { i, zeile -> if (i > 0) Trennlinie(); zeile() } }
}

// ---------------- Gemeinsam mit den Suchprofilen

/** Rückfrage, löschen und zurück zur Liste. */
@Composable
internal fun LoeschenDialog(text: String, schliessen: () -> Unit, nav: NavHostController, loeschen: suspend () -> Unit) {
    val scope = rememberCoroutineScope()
    val meldung = LocalMeldung.current
    val context = LocalContext.current
    val fertig = stringResource(R.string.geloescht)
    var sendet by remember { mutableStateOf(false) }
    AlertDialog(
        schliessen,
        { TextButton({
            sendet = true
            scope.launch {
                try {
                    loeschen()
                    meldung(fertig, null)
                    schliessen()
                    nav.popBackStack()
                } catch (e: CancellationException) {
                    throw e
                } catch (e: Exception) {
                    meldung(context.fehlerText(e), null)
                    schliessen()
                }
            }
        }, enabled = !sendet) { Text(stringResource(R.string.loeschen), color = Farben.Rot) } },
        dismissButton = { TextButton(schliessen) { Text(stringResource(R.string.abbrechen)) } },
        text = { Text(text, style = Schrift.Lauf) }, containerColor = Farben.Weiss,
    )
}

/** Kopfleiste mit Suche und Filter. Die Lupe klappt das Suchfeld auf und wieder zu. */
@Composable
internal fun SuchKopf(titel: String, platzhalter: String, q: String, gefiltert: Boolean, zurueck: () -> Unit, filter: () -> Unit, suchen: (String) -> Unit) {
    var offen by rememberSaveable { mutableStateOf(q != "") }
    var text by rememberSaveable { mutableStateOf(q) }
    Kopfleiste(titel, zurueck) {
        SymbolKnopf(if (offen) Symbole.Kreuz else Symbole.Suche, stringResource(if (offen) R.string.suche_schliessen else R.string.suchen)) {
            offen = !offen
            if (!offen && text != "") { text = ""; suchen("") }
        }
        Box {
            SymbolKnopf(Symbole.Filter, stringResource(if (gefiltert) R.string.filter_aktiv else R.string.filtern), if (gefiltert) Farben.Gold else Farben.Tinte, filter)
            if (gefiltert) Box(Modifier.align(Alignment.TopEnd).padding(top = 11.dp, end = 11.dp).size(7.dp).background(Farben.Gold, CircleShape))
        }
    }
    if (offen) {
        val leer = remember { text == "" } // beim Zurückkehren mit Suchwort bleibt die Tastatur zu
        Eingabe(text, { text = it; suchen(it.trim()) }, platzhalter, (if (leer) mitFokus() else Modifier).padding(start = 16.dp, end = 16.dp, bottom = 4.dp), Symbole.Suche, suche = true, maxLaenge = 100)
    }
}

/** Was gerade gefiltert ist, mit "Zurücksetzen". */
@Composable
internal fun FilterZeile(text: String, zuruecksetzen: () -> Unit) = Row(Modifier.fillMaxWidth().padding(start = 20.dp, end = 8.dp), verticalAlignment = Alignment.CenterVertically) {
    Text(text, Modifier.weight(1f), style = Schrift.KleinFett, color = Farben.Gold, maxLines = 1, overflow = TextOverflow.Ellipsis)
    Text(stringResource(R.string.zuruecksetzen), Modifier.clickable(role = Role.Button, onClick = zuruecksetzen).padding(12.dp), style = Schrift.KleinFett)
}

@Composable
internal fun BlattKopf(titel: String, unter: String, gefiltert: Boolean, zuruecksetzen: () -> Unit) = Row(verticalAlignment = Alignment.CenterVertically) {
    Column(Modifier.weight(1f)) {
        Text(titel, style = Schrift.Name)
        Text(unter, Modifier.padding(top = 2.dp), style = Schrift.Klein, color = Farben.Text)
    }
    if (gefiltert) Text(stringResource(R.string.zuruecksetzen), Modifier.clickable(role = Role.Button, onClick = zuruecksetzen).padding(horizontal = 8.dp, vertical = 12.dp), style = Schrift.KleinFett, color = Farben.Gold)
}

/** Neuer Filter: wieder von oben beginnen, beim Zurückkehren aber die Stelle behalten. */
@Composable
internal fun ObenBeiWechsel(filter: Any, liste: androidx.compose.foundation.lazy.LazyListState) {
    var letzter by rememberSaveable { mutableStateOf("") }
    LaunchedEffect(filter) { filter.toString().let { if (letzter.isNotEmpty() && letzter != it) liste.scrollToItem(0); letzter = it } }
}
