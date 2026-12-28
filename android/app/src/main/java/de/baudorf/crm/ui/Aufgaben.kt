package de.baudorf.crm.ui

import androidx.compose.foundation.ScrollState
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.RowScope
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.DatePicker
import androidx.compose.material3.DatePickerDialog
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.TimePicker
import androidx.compose.material3.pulltorefresh.PullToRefreshBox
import androidx.compose.material3.rememberDatePickerState
import androidx.compose.material3.rememberModalBottomSheetState
import androidx.compose.material3.rememberTimePickerState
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
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.navigation.NavHostController
import de.baudorf.crm.CrmApp
import de.baudorf.crm.R
import de.baudorf.crm.daten.Aufgaben
import de.baudorf.crm.daten.AufgabeEingabe
import de.baudorf.crm.daten.EintragEingabe
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import java.time.Instant
import java.time.LocalDate
import java.time.LocalTime
import java.time.ZoneOffset
import java.time.format.DateTimeFormatter
import java.time.format.TextStyle
import java.util.Locale

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun AufgabenSeite(app: CrmApp, nav: NavHostController) {
    val modell = listenModell<String, Aufgaben, Unit>("aufgaben", "meine") { filter, _ -> Blatt(app.api.aufgaben(filter), emptyList(), false) }
    val d = modell.kopf
    // Abgehaktes bleibt bis zum nächsten Laden durchgestrichen stehen, damit nichts unter dem Finger verschwindet.
    var geaendert by remember(d) { mutableStateOf(mapOf<Int, Boolean>()) }
    val abhaken = abhaken(app) { id, erledigt -> geaendert = geaendert + (id to erledigt) }
    MitPlus(nav) {
        Column(Modifier.fillMaxSize()) {
            Kopfleiste(stringResource(R.string.aufgaben), { nav.popBackStack() })
            ChipLeiste {
                Chip(stringResource(R.string.meine_n, d?.meine ?: 0), modell.filter == "meine") { modell.filtern("meine") }
                Chip(stringResource(R.string.alle_n, d?.alle ?: 0), modell.filter == "alle") { modell.filtern("alle") }
                Chip(stringResource(R.string.erledigt), modell.filter == "erledigt") { modell.filtern("erledigt") }
            }
            FehlerZeile(modell.fehler.takeIf { d != null })
            PullToRefreshBox(modell.laedt && d != null, modell::neuLaden, Modifier.fillMaxSize()) {
                LazyColumn(Modifier.fillMaxSize(), contentPadding = PaddingValues(start = 16.dp, end = 16.dp, bottom = 110.dp)) {
                    if (d == null) { item { Warten(modell.fehler, modell::neuLaden) }; return@LazyColumn }
                    if (d.gruppen.isEmpty()) item { Hinweis(stringResource(R.string.aufgaben_leer)) }
                    d.gruppen.forEach { g ->
                        item(g.titel) { Abschnitt(g.titel, g.zeilen.size) }
                        items(g.zeilen, { it.id }) { a ->
                            val stand = a.copy(erledigt = geaendert[a.id] ?: a.erledigt)
                            Karte(Modifier.padding(bottom = 8.dp)) { AufgabenZeile(stand) { abhaken(stand, it) } }
                        }
                    }
                }
            }
        }
    }
}

// ---------------- Neu anlegen

/** Kontakt oder Objekt, zu dem ein Eintrag gehört. */
internal data class Bezug(val name: String, val kontaktId: Int?, val objektId: Int?, val adresse: String? = null)

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun AufgabeNeuSeite(app: CrmApp, nav: NavHostController, ziel: ZielAufgabeNeu) {
    var titel by rememberSaveable { mutableStateOf("") }
    var datum by rememberSaveable { mutableStateOf<LocalDate?>(ziel.datum?.let(LocalDate::parse) ?: LocalDate.now()) }
    var zeit by rememberSaveable { mutableStateOf<LocalTime?>(null) }
    var person by rememberSaveable { mutableStateOf<String?>(null) }
    val bezug = bezugMerken(ziel.bezug, ziel.kontaktId, ziel.objektId)
    var dialog by rememberSaveable { mutableStateOf("") }
    val personen by produceState(emptyList<String>()) { value = try { app.api.personen() } catch (e: CancellationException) { throw e } catch (_: Exception) { emptyList() } }
    val heute = LocalDate.now()
    val sprache = Locale.forLanguageTag(app.sprache())

    Formular(app, nav, stringResource(R.string.neue_aufgabe), titel.isNotBlank(), stringResource(R.string.aufgabe_angelegt), {
        app.api.aufgabeNeu(AufgabeEingabe(titel.trim(), datum?.toString(), if (datum == null) null else zeit?.format(UHR), bezug.wert?.kontaktId, bezug.wert?.objektId, person))
    }) {
        FeldTitel(stringResource(R.string.was_tun))
        Eingabe(titel, { titel = it }, stringResource(R.string.was_tun), mitFokus())
        FeldTitel(stringResource(R.string.faellig))
        FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
            val morgen = heute.plusDays(1)
            val montag = heute.plusDays(8L - heute.dayOfWeek.value)
            val schnell = listOfNotNull(
                heute to stringResource(R.string.heute), morgen to stringResource(R.string.morgen),
                if (montag == morgen) null else montag to montag.dayOfWeek.getDisplayName(TextStyle.FULL, sprache),
            )
            schnell.forEach { (tag, text) -> Chip(text, datum == tag) { datum = tag } }
            val eigenes = datum != null && schnell.none { it.first == datum }
            Chip(if (eigenes) datum!!.format(DateTimeFormatter.ofPattern("dd.MM.yyyy")) else stringResource(R.string.datum), eigenes) { dialog = "datum" }
            Chip(stringResource(R.string.ohne_datum), datum == null) { datum = null; zeit = null }
        }
        if (datum != null) {
            FeldTitel(stringResource(R.string.uhrzeit))
            AuswahlFeld(zeit?.format(UHR) ?: stringResource(R.string.ohne_uhrzeit), Symbole.Uhr, zeit == null) { dialog = "zeit" }
        }
        BezugFeld(app, bezug)
        if (personen.size > 1) {
            FeldTitel(stringResource(R.string.zustaendig))
            FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                personen.forEach { p -> Chip(p, (person ?: personen.first()) == p) { person = p } }
            }
        }
    }

    if (dialog == "datum") DatumDialog(datum ?: heute, { dialog = "" }) { datum = it }
    if (dialog == "zeit") ZeitDialog(zeit, { dialog = "" }) { zeit = it }
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable
internal fun DatumDialog(start: LocalDate, schliessen: () -> Unit, waehlen: (LocalDate) -> Unit) {
    val wahl = rememberDatePickerState(start.atStartOfDay(ZoneOffset.UTC).toInstant().toEpochMilli())
    DatePickerDialog(
        schliessen,
        { TextButton({ wahl.selectedDateMillis?.let { waehlen(Instant.ofEpochMilli(it).atZone(ZoneOffset.UTC).toLocalDate()) }; schliessen() }) { Text(stringResource(R.string.uebernehmen)) } },
        dismissButton = { TextButton(schliessen) { Text(stringResource(R.string.abbrechen)) } },
    ) { DatePicker(wahl) }
}

/** Uhrzeit wählen oder eine vorhandene entfernen. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
internal fun ZeitDialog(start: LocalTime?, schliessen: () -> Unit, waehlen: (LocalTime?) -> Unit) {
    val wahl = rememberTimePickerState(start?.hour ?: 10, start?.minute ?: 0, is24Hour = true)
    AlertDialog(
        schliessen,
        { TextButton({ waehlen(LocalTime.of(wahl.hour, wahl.minute)); schliessen() }) { Text(stringResource(R.string.uebernehmen)) } },
        dismissButton = { TextButton({ if (start != null) waehlen(null); schliessen() }) { Text(stringResource(if (start != null) R.string.entfernen else R.string.abbrechen)) } },
        text = { TimePicker(wahl) }, containerColor = Farben.Weiss,
    )
}

internal val UHR = DateTimeFormatter.ofPattern("HH:mm")

/** Notiz oder Telefonat, neu oder zum Bearbeiten. */
@Composable
fun EintragNeuSeite(app: CrmApp, nav: NavHostController, ziel: ZielEintragNeu) {
    if (ziel.id == null) {
        val kontakt = ziel.kontaktId != null
        EintragFormular(app, nav, null, EintragEingabe("", ziel.anruf, ziel.kontaktId, ziel.objektId), ziel.bezug.takeIf { kontakt }, ziel.bezug.takeIf { !kontakt })
        return
    }
    val modell = ladeModell("eintragform") { app.api.eintrag("a${ziel.id}") }
    val d = modell.daten
    if (d?.eingabe != null) EintragFormular(app, nav, ziel.id, d.eingabe, d.kontaktName, d.objektName)
    else Column(Modifier.fillMaxSize()) {
        Kopfleiste(stringResource(R.string.eintrag_bearbeiten), { nav.popBackStack() })
        Warten(modell.fehler, modell::neuLaden)
    }
}

@Composable
private fun EintragFormular(app: CrmApp, nav: NavHostController, id: Int?, start: EintragEingabe, kontaktName: String?, objektName: String?) {
    var text by rememberSaveable { mutableStateOf(start.text) }
    var anruf by rememberSaveable { mutableStateOf(start.anruf) }
    val kontakt = bezugMerken(kontaktName, start.kontaktId, null)
    val objekt = bezugMerken(objektName, null, start.objektId)
    val titel = stringResource(if (id != null) R.string.eintrag_bearbeiten else if (anruf) R.string.anruf else R.string.neue_notiz)
    Formular(app, nav, titel, text.isNotBlank(), stringResource(if (anruf) R.string.telefonat_gespeichert else R.string.notiz_gespeichert), {
        val eingabe = EintragEingabe(text.trim(), anruf, kontakt.wert?.kontaktId, objekt.wert?.objektId)
        if (id == null) app.api.eintragNeu(eingabe) else app.api.eintragAendern(id, eingabe)
    }) {
        Row(Modifier.padding(top = 6.dp), Arrangement.spacedBy(8.dp)) {
            Chip(stringResource(R.string.notiz), !anruf) { anruf = false }
            Chip(stringResource(R.string.telefonat), anruf) { anruf = true }
        }
        FeldTitel(stringResource(R.string.text))
        Eingabe(text, { text = it }, stringResource(R.string.was_notieren), if (id == null) mitFokus() else Modifier, mehrzeilig = true, maxLaenge = 8000)
        EinBezug(app, kontakt, false)
        EinBezug(app, objekt, true)
    }
}

/** Nur ein Kontakt oder nur ein Objekt. */
@Composable
private fun EinBezug(app: CrmApp, halter: BezugHalter, objekt: Boolean) {
    var offen by remember { mutableStateOf(false) }
    val waehlen = stringResource(if (objekt) R.string.objekt_waehlen else R.string.kontakt_waehlen)
    FeldTitel(stringResource(if (objekt) R.string.objekt else R.string.kontakt))
    MitEntfernen(halter.wert != null, { halter.wert = null }) { AuswahlFeld(halter.wert?.name ?: waehlen, if (objekt) Symbole.Gebaeude else Symbole.Person, halter.wert == null) { offen = true } }
    if (offen) BezugBlatt(app, waehlen, !objekt, objekt, { offen = false }) { halter.wert = it }
}

@Composable
internal fun mitFokus(): Modifier {
    val fokus = remember { FocusRequester() }
    LaunchedEffect(Unit) { fokus.requestFocus() }
    return Modifier.focusRequester(fokus)
}

/** Gemeinsamer Rahmen: speichert genau einmal und kehrt danach zurück. */
@Composable
internal fun Formular(
    app: CrmApp, nav: NavHostController, titel: String, vollstaendig: Boolean, fertig: String, speichern: suspend () -> Unit, rollen: ScrollState = rememberScrollState(),
    aktionen: @Composable RowScope.() -> Unit = {}, oben: @Composable (() -> Unit)? = null, inhalt: @Composable () -> Unit,
) {
    val scope = rememberCoroutineScope()
    val meldung = LocalMeldung.current
    val context = LocalContext.current
    var sendet by remember { mutableStateOf(false) }
    Column(Modifier.fillMaxSize().imePadding()) {
        Kopfleiste(titel, { nav.popBackStack() }, aktionen = aktionen)
        Column(Modifier.weight(1f).verticalScroll(rollen).padding(horizontal = 16.dp).padding(bottom = 24.dp)) { inhalt() }
        Fussleiste(oben) {
            Knopf(stringResource(R.string.speichern), Modifier.weight(1f), Symbole.Haken, aktiv = vollstaendig, laedt = sendet) {
                sendet = true
                scope.launch {
                    try {
                        speichern()
                        meldung(fertig, null)
                        nav.popBackStack()
                    } catch (e: CancellationException) {
                        throw e
                    } catch (e: Exception) {
                        meldung(context.fehlerText(e), null)
                    } finally {
                        sendet = false
                    }
                }
            }
        }
    }
}

private class BezugHalter(start: List<String?>) {
    var wert by mutableStateOf(start[0]?.let { Bezug(it, start[1]?.toInt(), start[2]?.toInt()) })
}

@Composable
private fun bezugMerken(name: String?, kontaktId: Int?, objektId: Int?): BezugHalter = rememberSaveable(
    saver = androidx.compose.runtime.saveable.listSaver({ listOf(it.wert?.name, it.wert?.kontaktId?.toString(), it.wert?.objektId?.toString()) }, { BezugHalter(it) }),
) { BezugHalter(listOf(name, kontaktId?.toString(), objektId?.toString())) }

@Composable
private fun BezugFeld(app: CrmApp, halter: BezugHalter) {
    var offen by remember { mutableStateOf(false) }
    FeldTitel(stringResource(R.string.gehoert_zu))
    Row(verticalAlignment = Alignment.CenterVertically) {
        Box(Modifier.weight(1f)) { AuswahlFeld(halter.wert?.name ?: stringResource(R.string.zuordnen), if (halter.wert?.objektId != null) Symbole.Gebaeude else Symbole.Person, halter.wert == null) { offen = true } }
        if (halter.wert != null) SymbolKnopf(Symbole.Kreuz, stringResource(R.string.entfernen), Farben.Text) { halter.wert = null }
    }
    if (offen) BezugBlatt(app, stringResource(R.string.zuordnen), true, true, { offen = false }) { halter.wert = it }
}

/** Kontakt oder Objekt suchen. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
internal fun BezugBlatt(app: CrmApp, platzhalter: String, kontakte: Boolean, objekte: Boolean, schliessen: () -> Unit, waehlen: (Bezug) -> Unit) {
    ModalBottomSheet(schliessen, sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true), containerColor = Farben.Grund) {
        var q by remember { mutableStateOf("") }
        var fehler by remember { mutableStateOf<Exception?>(null) }
        val treffer by produceState<List<Pair<Bezug, String?>>?>(null, q) {
            delay(300)
            try {
                fehler = null
                // Beides zusammen: Objekte erst zu einem Suchwort, sonst stünden die Kontakte weit unten.
                val o = if (!objekte || (kontakte && q.isBlank())) emptyList() else app.api.objekte(q.trim(), null).zeilen.take(if (kontakte) 15 else 40)
                val k = if (!kontakte) emptyList() else app.api.kontakte(q.trim(), null).zeilen.take(30)
                value = o.map { Bezug(it.name, null, it.id, it.adresse) to it.info } + k.map { Bezug(it.name, it.id, null) to it.info }
            } catch (e: CancellationException) {
                throw e
            } catch (e: Exception) {
                fehler = e
            }
        }
        Column(Modifier.fillMaxSize().imePadding()) {
            Eingabe(q, { q = it }, platzhalter, mitFokus().padding(horizontal = 16.dp), Symbole.Suche, suche = true, maxLaenge = 100)
            FehlerZeile(fehler)
            LazyColumn(Modifier.fillMaxSize(), contentPadding = PaddingValues(vertical = 12.dp)) {
                val liste = treffer
                if (liste == null) { if (fehler == null) item { Warten(null) {} } }
                else if (liste.isEmpty()) item { Hinweis(stringResource(R.string.nichts_gefunden)) }
                else items(liste) { (b, info) ->
                    Row(Modifier.fillMaxWidth().clickable { waehlen(b); schliessen() }.heightIn(min = 60.dp).padding(horizontal = 16.dp, vertical = 8.dp), Arrangement.spacedBy(12.dp), Alignment.CenterVertically) {
                        SymbolFeld(if (b.objektId != null) Symbole.Gebaeude else Symbole.Person)
                        Column(Modifier.weight(1f)) {
                            Text(b.name, style = Schrift.Zeile, maxLines = 1, overflow = TextOverflow.Ellipsis)
                            if (info != null) Text(info, style = Schrift.Klein, color = Farben.Text, maxLines = 1, overflow = TextOverflow.Ellipsis)
                        }
                    }
                }
            }
        }
    }
}
