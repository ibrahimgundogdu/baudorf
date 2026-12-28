package de.baudorf.crm.ui

import android.content.Context
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.selection.toggleable
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.rememberModalBottomSheetState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.saveable.Saver
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.navigation.NavHostController
import de.baudorf.crm.CrmApp
import de.baudorf.crm.R
import de.baudorf.crm.daten.GelesenEingabe
import de.baudorf.crm.daten.TerminArt
import de.baudorf.crm.daten.TerminDetail
import de.baudorf.crm.daten.TerminEingabe
import de.baudorf.crm.hinweise.Hinweise
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.launch
import kotlinx.serialization.Serializable
import kotlinx.serialization.json.Json
import java.time.Duration
import java.time.LocalDate
import java.time.LocalTime
import java.time.format.DateTimeFormatter
import java.util.Locale

/** Angebotene Erinnerungen in Minuten vor Beginn, wie im CRM. */
private val VORSCHLAEGE = listOf(0, 15, 60, 120, 1440, 10080)
private const val MAX_MINUTEN = 90 * 1440

private fun Context.vorher(minuten: Int): String = when {
    minuten == 0 -> getString(R.string.zum_beginn)
    minuten == 10080 -> getString(R.string.eine_woche)
    minuten % 1440 == 0 -> resources.getQuantityString(R.plurals.vorher_tage, minuten / 1440, minuten / 1440)
    minuten % 60 == 0 -> resources.getQuantityString(R.plurals.vorher_stunden, minuten / 60, minuten / 60)
    else -> resources.getQuantityString(R.plurals.vorher_minuten, minuten, minuten)
}

private fun Context.erinnerungen(minuten: List<Int>) =
    if (minuten.isEmpty()) getString(R.string.keine_erinnerung) else minuten.sortedDescending().joinToString(", ") { vorher(it) }

private fun langesDatum(tag: LocalDate, sprache: Locale) = tag.format(DateTimeFormatter.ofPattern(if (sprache.language == "de") "EEEE, d. MMMM yyyy" else "EEEE, d MMMM yyyy", sprache))

// ---------------- Ansehen

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun TerminSeite(app: CrmApp, nav: NavHostController, id: Int) {
    val modell = ladeModell("termin") { app.api.termin(id) }
    LaunchedEffect(id) { app.gelesen(GelesenEingabe(ziel = Hinweise.TERMIN, zielId = id)) }
    val d = modell.daten
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    val meldung = LocalMeldung.current
    var menue by remember { mutableStateOf(false) }
    var loeschen by remember { mutableStateOf<Boolean?>(null) } // true = mit allen folgenden
    var verschieben by remember { mutableStateOf(false) }
    var sendet by remember { mutableStateOf(false) }

    fun ausfuehren(danach: () -> Unit, aktion: suspend () -> Unit) {
        if (sendet) return
        sendet = true
        scope.launch {
            try {
                aktion()
                danach()
            } catch (e: CancellationException) {
                throw e
            } catch (e: Exception) {
                meldung(context.fehlerText(e), null)
            } finally {
                sendet = false
            }
        }
    }

    Column(Modifier.fillMaxSize()) {
        Kopfleiste(stringResource(if (d?.aufgabe == true) R.string.aufgabe else R.string.termin), { nav.popBackStack() }) {
            if (d != null) SymbolKnopf(Symbole.Stift, stringResource(R.string.bearbeiten)) { nav.navigate(ZielTerminForm(id)) }
            if (d?.loeschbar == true) Box {
                SymbolKnopf(Symbole.Mehr, stringResource(R.string.weitere)) { menue = true }
                DropdownMenu(menue, { menue = false }, containerColor = Farben.Weiss) {
                    DropdownMenuItem({ Text(stringResource(if (d.folgende > 0) R.string.nur_diesen else R.string.loeschen), style = Schrift.Lauf, color = Farben.Rot) }, { menue = false; loeschen = false })
                    if (d.folgende > 0) DropdownMenuItem({ Text(stringResource(R.string.diesen_folgende), style = Schrift.Lauf, color = Farben.Rot) }, { menue = false; loeschen = true })
                }
            }
        }
        FehlerZeile(modell.fehler.takeIf { d != null })
        if (d == null) { Warten(modell.fehler, modell::neuLaden); return@Column }
        Column(Modifier.weight(1f).verticalScroll(rememberScrollState()).padding(horizontal = 16.dp).padding(bottom = 24.dp), Arrangement.spacedBy(16.dp)) {
            Column(Modifier.padding(top = 6.dp)) {
                Schilder(d.marken)
                Text(d.titel, Modifier.padding(top = 8.dp), style = Schrift.Titel)
                Text(d.zeit, Modifier.padding(top = 4.dp), style = Schrift.Lauf, color = Farben.Text)
            }
            if (d.telefon != null || d.route != null) Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                if (d.telefon != null) Knopf(stringResource(R.string.anrufen), Modifier.weight(1f), Symbole.Telefon) { context.anrufen(d.telefon) }
                if (d.route != null) Knopf(stringResource(R.string.route), Modifier.weight(1f), Symbole.Ort, dunkel = false) { context.route(d.route) }
            }
            Angaben(d, nav)
            if (d.notiz != null) Karte {
                Column(Modifier.padding(16.dp)) {
                    Text(stringResource(R.string.notiz), style = Schrift.KleinFett, color = Farben.Text)
                    Text(d.notiz, Modifier.padding(top = 6.dp), style = Schrift.Lauf)
                }
            }
        }
        Fussleiste {
            Knopf(stringResource(R.string.verschieben), Modifier.weight(1f), Symbole.Kalender, dunkel = false) { verschieben = true }
            val erledigt = stringResource(R.string.als_erledigt)
            val offen = stringResource(R.string.wieder_offen)
            Knopf(stringResource(if (d.erledigt) R.string.wieder_oeffnen else R.string.erledigt), Modifier.weight(1f), Symbole.Haken, dunkel = !d.erledigt, laedt = sendet) {
                ausfuehren({ meldung(if (d.erledigt) offen else erledigt, null); modell.neuLaden() }) { app.api.terminErledigt(id, !d.erledigt) }
            }
        }
    }

    if (verschieben && d != null) {
        val text = stringResource(R.string.verschoben)
        VerschiebenBlatt(d.eingabe, Locale.forLanguageTag(app.sprache()), { verschieben = false }) { tag, zeit ->
            verschieben = false
            ausfuehren({ meldung(text, null); modell.neuLaden() }) { app.api.terminVerschieben(id, tag.toString(), zeit?.format(UHR)) }
        }
    }
    loeschen?.let { folgende ->
        val text = stringResource(R.string.geloescht)
        AlertDialog(
            { loeschen = null },
            { TextButton({ loeschen = null; ausfuehren({ meldung(text, null); nav.popBackStack() }) { app.api.terminLoeschen(id, folgende) } }) { Text(stringResource(R.string.loeschen), color = Farben.Rot) } },
            dismissButton = { TextButton({ loeschen = null }) { Text(stringResource(R.string.abbrechen)) } },
            text = { Text(stringResource(if (folgende) R.string.folgende_loeschen_frage else R.string.termin_loeschen_frage), style = Schrift.Lauf) }, containerColor = Farben.Weiss,
        )
    }
}

@Composable
private fun Angaben(d: TerminDetail, nav: NavHostController) = Karte {
    val context = LocalContext.current
    val zeilen = buildList<@Composable () -> Unit> {
        if (d.kontaktId != null) add { Angabe(Symbole.Person, d.kontaktName.orEmpty(), d.telefon) { nav.navigate(ZielKontakt(d.kontaktId)) } }
        if (d.objektId != null) add { Angabe(Symbole.Gebaeude, d.objektName.orEmpty(), d.objektInfo) { nav.navigate(ZielObjekt(d.objektId)) } }
        if (d.ort != null) add { Angabe(Symbole.Ort, d.ort, null) { context.route(d.ort) } }
        add {
            Angabe(
                Symbole.Glocke, context.erinnerungen(d.eingabe.erinnerungen),
                if (d.eingabe.erinnerungen.isEmpty()) null else stringResource(if (d.erinnerungVorbei) R.string.per_email_vorbei else R.string.per_email),
            ) { nav.navigate(ZielTerminForm(d.id)) }
        }
        add { Angabe(Symbole.Personen, d.zustaendig ?: stringResource(R.string.alle_im_team), stringResource(R.string.zustaendig)) }
        if (d.serie != null) add { Angabe(Symbole.Uhr, stringResource(R.string.serie), d.serie) }
    }
    zeilen.forEachIndexed { i, zeile -> if (i > 0) Trennlinie(); zeile() }
}

@Composable
internal fun Angabe(symbol: ImageVector, titel: String, unter: String?, onClick: (() -> Unit)? = null) {
    Row(
        Modifier.fillMaxWidth().then(if (onClick != null) Modifier.clickable(onClick = onClick) else Modifier).heightIn(min = 64.dp).padding(horizontal = 16.dp, vertical = 11.dp),
        Arrangement.spacedBy(14.dp), Alignment.CenterVertically,
    ) {
        Icon(symbol, null, Modifier.size(20.dp), tint = Farben.Text)
        Column(Modifier.weight(1f)) {
            Text(titel, style = Schrift.Zeile, maxLines = 3, overflow = TextOverflow.Ellipsis)
            if (unter != null) Text(unter, style = Schrift.Klein, color = Farben.Text)
        }
        if (onClick != null) Icon(Symbole.Winkel, null, Modifier.size(18.dp), tint = Farben.Leise)
    }
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun VerschiebenBlatt(e: TerminEingabe, sprache: Locale, schliessen: () -> Unit, speichern: (LocalDate, LocalTime?) -> Unit) {
    var tag by rememberSaveable { mutableStateOf(e.datum?.let(LocalDate::parse) ?: LocalDate.now()) }
    var zeit by rememberSaveable { mutableStateOf(e.von?.let(LocalTime::parse)) }
    var dialog by rememberSaveable { mutableStateOf("") }
    ModalBottomSheet(schliessen, sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true), containerColor = Farben.Weiss) {
        Column(Modifier.verticalScroll(rememberScrollState()).navigationBarsPadding().padding(start = 20.dp, end = 20.dp, bottom = 16.dp)) {
            Text(stringResource(R.string.verschieben), style = Schrift.Name)
            FeldTitel(stringResource(R.string.datum))
            AuswahlFeld(langesDatum(tag, sprache), Symbole.Kalender) { dialog = "datum" }
            FeldTitel(stringResource(R.string.uhrzeit))
            AuswahlFeld(zeit?.format(UHR) ?: stringResource(R.string.ohne_uhrzeit), Symbole.Uhr, zeit == null) { dialog = "zeit" }
            Knopf(stringResource(R.string.verschieben), Modifier.fillMaxWidth().padding(top = 20.dp), Symbole.Haken) { speichern(tag, zeit) }
        }
    }
    if (dialog == "datum") DatumDialog(tag, { dialog = "" }) { tag = it }
    if (dialog == "zeit") ZeitDialog(zeit, { dialog = "" }) { zeit = it }
}

// ---------------- Neu und bearbeiten

/** Stand des Formulars. Die Namen gehören zu den gewählten Ids und dienen nur der Anzeige. */
@Serializable
private data class Entwurf(val e: TerminEingabe, val kontakt: String? = null, val objekt: String? = null)

private val EntwurfSpeicher = Saver<Entwurf?, String>({ it?.let { w -> Json.encodeToString(w) } ?: "" }, { if (it.isEmpty()) null else Json.decodeFromString<Entwurf>(it) })

private class Vorgaben(val arten: List<TerminArt>, val personen: List<String>, val detail: TerminDetail?)

@Composable
fun TerminFormSeite(app: CrmApp, nav: NavHostController, ziel: ZielTerminForm) {
    val modell = ladeModell("terminform") { Vorgaben(app.api.terminArten(), app.api.personen(), ziel.id?.let { app.api.termin(it) }) }
    val v = modell.daten
    var entwurf by rememberSaveable(stateSaver = EntwurfSpeicher) { mutableStateOf<Entwurf?>(null) }
    LaunchedEffect(v) {
        if (v != null && entwurf == null) entwurf = v.detail?.let { Entwurf(it.eingabe, it.kontaktName, it.objektName) } ?: Entwurf(
            TerminEingabe(kategorieId = v.arten.firstOrNull { it.haupt }?.id, datum = ziel.datum ?: LocalDate.now().toString(), zustaendig = v.personen.firstOrNull(), erinnerungen = listOf(60, 1440))
        )
    }
    val stand = entwurf
    val titel = stringResource(if (ziel.id == null) R.string.neuer_termin else if (stand?.e?.aufgabe == true) R.string.aufgabe_bearbeiten else R.string.termin_bearbeiten)
    if (v == null || stand == null) {
        Column(Modifier.fillMaxSize()) {
            Kopfleiste(titel, { nav.popBackStack() })
            Warten(modell.fehler, modell::neuLaden)
        }
        return
    }
    val e = stand.e
    fun setzen(neu: TerminEingabe) { entwurf = stand.copy(e = neu) }
    val vollstaendig = if (e.aufgabe) !e.titel.isNullOrBlank() else e.datum != null && (e.kategorieId != null || !e.titel.isNullOrBlank()) && (e.wiederholung == null || e.wiederholungBis != null)
    Formular(app, nav, titel, vollstaendig, stringResource(if (e.aufgabe) R.string.aufgabe_gespeichert else R.string.termin_gespeichert), { app.api.terminSpeichern(e) }) {
        TerminFelder(app, stand, v, { entwurf = it }, ::setzen)
    }
}

@Composable
private fun TerminFelder(app: CrmApp, stand: Entwurf, v: Vorgaben, aendern: (Entwurf) -> Unit, setzen: (TerminEingabe) -> Unit) {
    val e = stand.e
    val context = LocalContext.current
    val sprache = Locale.forLanguageTag(app.sprache())
    var dialog by rememberSaveable { mutableStateOf("") }
    val von = e.von?.let(LocalTime::parse)
    val bis = e.bis?.let(LocalTime::parse)
    val datum = e.datum?.let(LocalDate::parse)

    FeldTitel(stringResource(R.string.art))
    Auswahlen {
        if (e.aufgabe) Chip(stringResource(R.string.ohne_kategorie), e.kategorieId == null) { setzen(e.copy(kategorieId = null)) }
        v.arten.filter { e.aufgabe || it.haupt || it.id == e.kategorieId }.forEach { a -> Chip(a.name, a.id == e.kategorieId) { setzen(e.copy(kategorieId = a.id)) } }
    }
    if (e.aufgabe) TitelFeld(e, setzen)
    FeldTitel(stringResource(R.string.objekt))
    MitEntfernen(e.objektId != null, { aendern(Entwurf(e.copy(objektId = null), stand.kontakt, null)) }) {
        AuswahlFeld(stand.objekt ?: stringResource(R.string.objekt_waehlen), Symbole.Gebaeude, stand.objekt == null) { dialog = "objekt" }
    }
    FeldTitel(stringResource(R.string.kontakt))
    MitEntfernen(e.kontaktId != null, { aendern(Entwurf(e.copy(kontaktId = null), null, stand.objekt)) }) {
        AuswahlFeld(stand.kontakt ?: stringResource(R.string.kontakt_waehlen), Symbole.Person, stand.kontakt == null) { dialog = "kontakt" }
    }
    FeldTitel(stringResource(R.string.datum))
    MitEntfernen(e.aufgabe && datum != null, { setzen(e.copy(datum = null, von = null, erinnerungen = emptyList())) }) {
        AuswahlFeld(datum?.let { langesDatum(it, sprache) } ?: stringResource(R.string.ohne_datum), Symbole.Kalender, datum == null) { dialog = "datum" }
    }
    if (datum != null) Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
        Column(Modifier.weight(1f)) {
            FeldTitel(stringResource(if (e.aufgabe) R.string.uhrzeit else R.string.von))
            AuswahlFeld(von?.format(UHR) ?: stringResource(R.string.ohne_uhrzeit), Symbole.Uhr, von == null) { dialog = "von" }
        }
        if (!e.aufgabe && von != null) Column(Modifier.weight(1f)) {
            FeldTitel(stringResource(R.string.bis))
            AuswahlFeld(bis?.format(UHR) ?: stringResource(R.string.ohne_uhrzeit), Symbole.Uhr, bis == null) { dialog = "bis" }
        }
    }
    FeldTitel(stringResource(R.string.ort))
    Eingabe(e.ort.orEmpty(), { setzen(e.copy(ort = it)) }, stringResource(R.string.ort_text), maxLaenge = 200)
    if (datum != null) Karte(Modifier.padding(top = 18.dp), { dialog = "erinnerung" }) {
        Row(Modifier.fillMaxWidth().padding(16.dp), Arrangement.spacedBy(14.dp), Alignment.CenterVertically) {
            Icon(Symbole.Glocke, null, Modifier.size(20.dp), tint = Farben.Gold)
            Column(Modifier.weight(1f)) {
                Text(stringResource(R.string.erinnerung), style = Schrift.Zeile)
                Text(context.erinnerungen(e.erinnerungen), style = Schrift.Klein, color = Farben.Text)
            }
            Icon(Symbole.Winkel, null, Modifier.size(18.dp), tint = Farben.Leise)
        }
    }
    if (!e.aufgabe) TitelFeld(e, setzen)
    FeldTitel(stringResource(R.string.notiz))
    Eingabe(e.notiz.orEmpty(), { setzen(e.copy(notiz = it)) }, stringResource(R.string.notiz), mehrzeilig = true, maxLaenge = 8000)
    FeldTitel(stringResource(R.string.zustaendig))
    Auswahlen {
        (v.personen + listOfNotNull(e.zustaendig)).distinct().forEach { p -> Chip(p, p == e.zustaendig) { setzen(e.copy(zustaendig = p)) } }
        Chip(stringResource(R.string.alle_im_team), e.zustaendig == null) { setzen(e.copy(zustaendig = null)) }
    }
    if (e.id == null) {
        FeldTitel(stringResource(R.string.wiederholen))
        Auswahlen {
            listOf(null to R.string.nie, "woche" to R.string.jede_woche, "woche2" to R.string.zwei_wochen, "monat" to R.string.jeden_monat, "jahr" to R.string.jedes_jahr).forEach { (wert, name) ->
                Chip(stringResource(name), e.wiederholung == wert) { setzen(e.copy(wiederholung = wert, wiederholungBis = if (wert == null) null else e.wiederholungBis)) }
            }
        }
        if (e.wiederholung != null) {
            FeldTitel(stringResource(R.string.wiederholen_bis))
            AuswahlFeld(e.wiederholungBis?.let { langesDatum(LocalDate.parse(it), sprache) } ?: stringResource(R.string.datum), Symbole.Kalender, e.wiederholungBis == null) { dialog = "wdh" }
        }
    }

    val zu = { dialog = "" }
    when (dialog) {
        "objekt" -> BezugBlatt(app, stringResource(R.string.suche_objekte), false, true, zu) { b ->
            // Einen selbst geschriebenen Ort nicht überschreiben.
            aendern(Entwurf(e.copy(objektId = b.objektId, ort = if (e.ort.isNullOrBlank() || stand.objekt != null) b.adresse ?: e.ort else e.ort), stand.kontakt, b.name))
        }
        "kontakt" -> BezugBlatt(app, stringResource(R.string.suche_kontakte), true, false, zu) { b -> aendern(Entwurf(e.copy(kontaktId = b.kontaktId), b.name, stand.objekt)) }
        "datum" -> DatumDialog(datum ?: LocalDate.now(), zu) { setzen(e.copy(datum = it.toString())) }
        "wdh" -> DatumDialog(e.wiederholungBis?.let(LocalDate::parse) ?: (datum ?: LocalDate.now()).plusMonths(3), zu) { setzen(e.copy(wiederholungBis = it.toString())) }
        "von" -> ZeitDialog(von, zu) { neu -> setzen(e.copy(von = neu?.format(UHR), bis = if (neu == null || e.aufgabe) null else ende(neu, von, bis)?.format(UHR))) }
        "bis" -> ZeitDialog(bis ?: von?.let { ende(it, null, null) }, zu) { setzen(e.copy(bis = it?.format(UHR))) }
        "erinnerung" -> ErinnerungBlatt(e.erinnerungen, zu) { setzen(e.copy(erinnerungen = it)) }
    }
}

/** Neues Ende zum neuen Beginn: bisherige Dauer, sonst eine Stunde, nie über Mitternacht. */
private fun ende(beginn: LocalTime, alterBeginn: LocalTime?, altesEnde: LocalTime?): LocalTime? {
    if (alterBeginn != null && altesEnde == null) return null
    val dauer = if (alterBeginn != null && altesEnde != null) Duration.between(alterBeginn, altesEnde) else Duration.ofHours(1)
    return beginn.plus(dauer).takeIf { it > beginn }
}

@Composable
private fun TitelFeld(e: TerminEingabe, setzen: (TerminEingabe) -> Unit) {
    FeldTitel(stringResource(R.string.titel))
    Eingabe(e.titel.orEmpty(), { setzen(e.copy(titel = it)) }, stringResource(if (e.aufgabe) R.string.was_tun else R.string.titel_text))
}

@Composable
internal fun Auswahlen(inhalt: @Composable () -> Unit) = FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) { inhalt() }

@Composable
internal fun Kaestchen(an: Boolean) {
    val form = RoundedCornerShape(7.dp)
    Box(Modifier.size(24.dp).background(if (an) Farben.Tinte else Farben.Weiss, form).border(1.dp, if (an) Farben.Tinte else Farben.KnopfRand, form), Alignment.Center) {
        if (an) Icon(Symbole.Tick, null, Modifier.size(14.dp), tint = Farben.Weiss)
    }
}

@Composable
internal fun MitEntfernen(da: Boolean, entfernen: () -> Unit, feld: @Composable () -> Unit) = Row(verticalAlignment = Alignment.CenterVertically) {
    Box(Modifier.weight(1f)) { feld() }
    if (da) SymbolKnopf(Symbole.Kreuz, stringResource(R.string.entfernen), Farben.Text, entfernen)
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun ErinnerungBlatt(start: List<Int>, schliessen: () -> Unit, uebernehmen: (List<Int>) -> Unit) {
    val context = LocalContext.current
    var gewaehlt by rememberSaveable { mutableStateOf(start) }
    var eigene by rememberSaveable { mutableStateOf(false) }
    ModalBottomSheet(schliessen, sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true), containerColor = Farben.Weiss) {
        Column(Modifier.navigationBarsPadding().padding(start = 16.dp, end = 16.dp, bottom = 16.dp)) {
            Text(stringResource(R.string.wann_erinnern), style = Schrift.Name)
            Text(stringResource(R.string.mehrere), Modifier.padding(top = 4.dp, bottom = 6.dp), style = Schrift.Klein, color = Farben.Text)
            Column(Modifier.weight(1f, fill = false).verticalScroll(rememberScrollState())) {
                (VORSCHLAEGE + gewaehlt).distinct().sorted().forEach { m ->
                    val an = m in gewaehlt
                    Row(
                        Modifier.fillMaxWidth().toggleable(an, role = Role.Checkbox) { gewaehlt = if (it) gewaehlt + m else gewaehlt - m }.heightIn(min = 53.dp).padding(vertical = 8.dp),
                        verticalAlignment = Alignment.CenterVertically,
                    ) {
                        Text(context.vorher(m), Modifier.weight(1f), style = if (an) Schrift.Zeile else Schrift.Lauf)
                        Kaestchen(an)
                    }
                    Trennlinie()
                }
                Row(Modifier.fillMaxWidth().clickable { eigene = true }.heightIn(min = 53.dp), verticalAlignment = Alignment.CenterVertically) {
                    Text(stringResource(R.string.eigene_zeit), Modifier.weight(1f), style = Schrift.Lauf)
                    Icon(Symbole.Winkel, null, Modifier.size(18.dp), tint = Farben.Leise)
                }
            }
            Knopf(stringResource(R.string.uebernehmen), Modifier.fillMaxWidth().padding(top = 12.dp), Symbole.Haken) { uebernehmen(gewaehlt.sorted()); schliessen() }
        }
    }
    if (eigene) EigeneZeit({ eigene = false }) { gewaehlt = (gewaehlt + it).distinct() }
}

@Composable
private fun EigeneZeit(schliessen: () -> Unit, waehlen: (Int) -> Unit) {
    var zahl by rememberSaveable { mutableStateOf("") }
    var einheit by rememberSaveable { mutableIntStateOf(1440) }
    val minuten = zahl.toIntOrNull()?.let { it * einheit }?.takeIf { it in 1..MAX_MINUTEN }
    AlertDialog(
        schliessen,
        { TextButton({ minuten?.let(waehlen); schliessen() }, enabled = minuten != null) { Text(stringResource(R.string.uebernehmen)) } },
        dismissButton = { TextButton(schliessen) { Text(stringResource(R.string.abbrechen)) } },
        title = { Text(stringResource(R.string.eigene_zeit), style = Schrift.Name) },
        text = {
            Column(verticalArrangement = Arrangement.spacedBy(12.dp)) {
                Eingabe(zahl, { zahl = it.filter(Char::isDigit) }, stringResource(R.string.vorher_zahl), mitFokus(), maxLaenge = 3, zahl = true)
                Auswahlen { listOf(1 to R.string.minuten, 60 to R.string.stunden, 1440 to R.string.tage).forEach { (wert, name) -> Chip(stringResource(name), einheit == wert) { einheit = wert } } }
                if (minuten != null) Text(LocalContext.current.vorher(minuten), style = Schrift.Klein, color = Farben.Text)
            }
        },
        containerColor = Farben.Weiss,
    )
}
