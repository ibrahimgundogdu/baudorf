package de.baudorf.crm.ui

import android.content.Context
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.pager.HorizontalPager
import androidx.compose.foundation.pager.rememberPagerState
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.Text
import androidx.compose.material3.pulltorefresh.PullToRefreshBox
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.key
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.produceState
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.runtime.snapshotFlow
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextDecoration
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.navigation.NavHostController
import de.baudorf.crm.BuildConfig
import de.baudorf.crm.CrmApp
import de.baudorf.crm.R
import de.baudorf.crm.daten.Termin
import kotlinx.coroutines.CancellationException
import java.time.LocalDate
import java.time.format.DateTimeFormatter
import java.time.format.TextStyle
import java.time.temporal.ChronoUnit
import java.util.Locale

private data class Ausschnitt(val von: LocalDate, val tage: Int, val person: String)
private class Geladen(val person: String, val tage: Map<LocalDate, List<Termin>>)

private val ERSTER_MONTAG: LocalDate = LocalDate.of(2000, 1, 3)
private val ERSTER_MONAT: LocalDate = LocalDate.of(2000, 1, 1)
private fun montag(t: LocalDate): LocalDate = t.minusDays(t.dayOfWeek.value - 1L)

/** Termin oder Besuch in der App öffnen, Wartung und Schlüssel auf ihrer Seite im CRM. */
fun NavHostController.termin(t: Termin, context: Context) =
    if (t.art == "besuch") navigate(ZielBesuch(besuchId = t.id)) else if (t.link != null) context.webseite(BuildConfig.CRM_URL + t.link) else navigate(ZielTermin(t.id))

/** Woche oder Monat zum Blättern, darunter der gewählte und der folgende Tag. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun KalenderSeite(app: CrmApp, nav: NavHostController) {
    val context = LocalContext.current
    val sprache = Locale.forLanguageTag(app.sprache())
    val heute = LocalDate.now()
    var tag by rememberSaveable { mutableStateOf(heute) }
    var monat by rememberSaveable { mutableStateOf(false) }
    var person by rememberSaveable { mutableStateOf("") }
    var filter by remember { mutableStateOf(false) }

    // Einen Tag mehr laden, weil unter dem letzten Tag auch der folgende steht.
    val ausschnitt = if (monat) Ausschnitt(montag(tag.withDayOfMonth(1)), 43, person) else Ausschnitt(montag(tag), 8, person)
    val modell = listenModell<Ausschnitt, Geladen, Unit>("kalender", ausschnitt) { a, _ ->
        Blatt(Geladen(a.person, app.api.kalender(a.von.toString(), a.tage, a.person).associate { LocalDate.parse(it.datum) to it.eintraege }), emptyList(), false)
    }
    LaunchedEffect(ausschnitt) { modell.filtern(ausschnitt) }
    val tage = modell.kopf?.takeIf { it.person == person }?.tage.orEmpty()
    val waehlen: (LocalDate) -> Unit = { tag = it }

    MitPlus(nav, tag.toString()) {
        PullToRefreshBox(modell.laedt && tage.containsKey(tag), modell::neuLaden, Modifier.fillMaxSize()) {
            LazyColumn(Modifier.fillMaxSize(), contentPadding = PaddingValues(bottom = 96.dp)) {
                item("titel") {
                    SeitenTitel(stringResource(R.string.kalender), tag.format(DateTimeFormatter.ofPattern("LLLL yyyy", sprache))) {
                        if (tag != heute) Text(
                            stringResource(R.string.heute), Modifier.clip(RoundedCornerShape(8.dp)).clickable(role = Role.Button) { tag = heute }.padding(horizontal = 10.dp, vertical = 12.dp),
                            style = Schrift.KleinFett, color = Farben.Gold,
                        )
                        RundKnopf(if (monat) Symbole.Kalender else Symbole.Raster, stringResource(if (monat) R.string.wochenansicht else R.string.monatsansicht)) { monat = !monat }
                        RundKnopf(Symbole.Filter, stringResource(R.string.kalender_filter)) { filter = true }
                    }
                }
                item("blaettern") {
                    Row(Modifier.fillMaxWidth().padding(horizontal = 10.dp)) {
                        for (i in 0L..6L) {
                            val t = ERSTER_MONTAG.plusDays(i)
                            Text(
                                t.dayOfWeek.getDisplayName(TextStyle.SHORT_STANDALONE, sprache), Modifier.weight(1f).clearAndSetSemantics { }, style = Schrift.Klein,
                                color = if (!monat && t.dayOfWeek == tag.dayOfWeek) Farben.Tinte else Farben.Text, textAlign = androidx.compose.ui.text.style.TextAlign.Center, maxLines = 1,
                            )
                        }
                    }
                    key(monat) { Blaettern(tag, monat, heute, tage, sprache, waehlen) }
                    Box(Modifier.padding(top = 6.dp)) { Trennlinie() }
                }
                if (person != "") item("person") {
                    Text(if (person == ALLE) stringResource(R.string.alle_im_team) else person, Modifier.padding(start = 16.dp, top = 12.dp), style = Schrift.KleinFett, color = Farben.Gold)
                }
                item("fehler") { FehlerZeile(modell.fehler.takeIf { tage.isNotEmpty() }) }
                if (!tage.containsKey(tag)) { item("warten") { Warten(modell.fehler, modell::neuLaden) }; return@LazyColumn }
                for (t in listOf(tag, tag.plusDays(1))) item("tag$t") {
                    TagListe(t, heute, tage[t].orEmpty(), sprache) { nav.termin(it, context) }
                }
            }
        }
    }
    if (filter) PersonenBlatt(app, person, { filter = false }) { person = it }
}

/** Ein Blatt je Woche oder Monat. Wischen nimmt den gewählten Tag mit. */
@Composable
private fun Blaettern(tag: LocalDate, monat: Boolean, heute: LocalDate, tage: Map<LocalDate, List<Termin>>, sprache: Locale, waehlen: (LocalDate) -> Unit) {
    fun seite(t: LocalDate) = (if (monat) ChronoUnit.MONTHS.between(ERSTER_MONAT, t) else ChronoUnit.WEEKS.between(ERSTER_MONTAG, t)).toInt()
    val pager = rememberPagerState(seite(tag)) { if (monat) 1200 else 5200 }
    val aktuell by rememberUpdatedState(tag)
    LaunchedEffect(seite(tag)) {
        val ziel = seite(tag)
        if (pager.currentPage != ziel) if (kotlin.math.abs(pager.currentPage - ziel) == 1) pager.animateScrollToPage(ziel) else pager.scrollToPage(ziel)
    }
    LaunchedEffect(pager) {
        snapshotFlow { pager.settledPage }.collect {
            val weit = it - seite(aktuell).toLong()
            if (weit != 0L) waehlen(if (monat) aktuell.plusMonths(weit) else aktuell.plusWeeks(weit))
        }
    }
    HorizontalPager(pager, Modifier.fillMaxWidth(), contentPadding = PaddingValues(horizontal = 10.dp)) { nr ->
        val erster = if (monat) ERSTER_MONAT.plusMonths(nr.toLong()) else ERSTER_MONTAG.plusWeeks(nr.toLong())
        Column {
            for (woche in 0L..(if (monat) 5L else 0L)) Row(Modifier.fillMaxWidth()) {
                for (i in 0L..6L) {
                    val t = montag(erster).plusDays(woche * 7 + i)
                    TagKnopf(t, t == tag, t == heute, monat && t.month != erster.month, tage[t].orEmpty(), sprache, Modifier.weight(1f)) { waehlen(t) }
                }
            }
        }
    }
}

@Composable
private fun TagKnopf(t: LocalDate, gewaehlt: Boolean, heute: Boolean, blass: Boolean, eintraege: List<Termin>, sprache: Locale, modifier: Modifier, onClick: () -> Unit) {
    val datum = t.format(DateTimeFormatter.ofPattern(if (sprache.language == "de") "EEEE, d. MMMM" else "EEEE, d MMMM", sprache))
    val text = if (eintraege.isEmpty()) datum else "$datum, ${pluralStringResource(R.plurals.eintraege, eintraege.size, eintraege.size)}"
    Column(
        modifier.clip(RoundedCornerShape(12.dp)).selectable(gewaehlt, role = Role.Tab, onClick = onClick).semantics { contentDescription = text }.padding(vertical = 3.dp),
        horizontalAlignment = Alignment.CenterHorizontally,
    ) {
        Box(Modifier.size(38.dp).background(if (gewaehlt) Farben.Tinte else if (heute) Farben.GoldFlaeche else Color.Transparent, CircleShape), Alignment.Center) {
            Text("${t.dayOfMonth}", Modifier.clearAndSetSemantics { }, style = Schrift.Zeile, color = if (gewaehlt) Farben.Weiss else if (blass) Farben.Leise else if (heute) Farben.Gold else Farben.Tinte)
        }
        Row(Modifier.height(8.dp).padding(top = 2.dp), Arrangement.spacedBy(3.dp)) {
            eintraege.map { it.ton }.distinct().take(4).forEach { Box(Modifier.size(5.dp).background(Farben.ton(it).first, CircleShape)) }
        }
    }
}

@Composable
private fun TagListe(t: LocalDate, heute: LocalDate, eintraege: List<Termin>, sprache: Locale, oeffnen: (Termin) -> Unit) {
    val lang = when (t) {
        heute -> stringResource(R.string.heute)
        heute.plusDays(1) -> stringResource(R.string.morgen)
        else -> null
    }
    val tagName = t.dayOfWeek.getDisplayName(TextStyle.FULL_STANDALONE, sprache)
    val datum = t.format(DateTimeFormatter.ofPattern(if (sprache.language == "de") "d. MMMM" else "d MMMM", sprache))
    Column(Modifier.padding(horizontal = 16.dp)) {
        Row(Modifier.padding(top = 16.dp, bottom = 8.dp).semantics(mergeDescendants = true) { heading() }, Arrangement.spacedBy(8.dp), Alignment.CenterVertically) {
            Text(lang ?: tagName, style = Schrift.Abschnitt)
            Text(if (lang == null) datum else "$tagName, $datum", style = Schrift.Klein, color = Farben.Text)
        }
        Karte {
            if (eintraege.isEmpty()) Text(stringResource(R.string.tag_leer), Modifier.padding(16.dp), style = Schrift.Klein, color = Farben.Leise)
            eintraege.forEachIndexed { i, e -> if (i > 0) Trennlinie(); KalenderZeile(e) { oeffnen(e) } }
        }
    }
}

@Composable
private fun KalenderZeile(t: Termin, oeffnen: () -> Unit) {
    val strich = if (t.erledigt) TextDecoration.LineThrough else null
    Row(
        Modifier.fillMaxWidth().clickable(onClick = oeffnen).heightIn(min = 66.dp).padding(horizontal = 14.dp, vertical = 10.dp),
        Arrangement.spacedBy(12.dp), Alignment.CenterVertically,
    ) {
        Text(if (t.ganztags) stringResource(R.string.tag_kurz) else t.zeit, Modifier.widthIn(min = 44.dp), style = Schrift.Zeile, color = if (t.erledigt) Farben.Leise else Farben.Tinte)
        Box(Modifier.size(3.dp, 38.dp).background(Farben.ton(t.ton).first, RoundedCornerShape(2.dp)))
        Column(Modifier.weight(1f)) {
            Text(t.titel, style = Schrift.Zeile, color = if (t.erledigt) Farben.Leise else Farben.Tinte, maxLines = 2, overflow = TextOverflow.Ellipsis, textDecoration = strich)
            if (t.info != null) Text(t.info, style = Schrift.Klein, color = Farben.Text, maxLines = 1, overflow = TextOverflow.Ellipsis)
        }
        if (t.erinnert) Icon(Symbole.Glocke, stringResource(R.string.erinnerung), Modifier.size(16.dp), tint = Farben.Leise)
        Icon(if (t.link != null) Symbole.Extern else Symbole.Winkel, null, Modifier.size(16.dp), tint = Farben.Leise)
    }
}

/** Filter "alle" der Schnittstelle. */
private const val ALLE = "alle"

@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun PersonenBlatt(app: CrmApp, person: String, schliessen: () -> Unit, waehlen: (String) -> Unit) {
    // Die eigene Person steht immer vorn und ist schon "Meine Termine".
    val personen by produceState(emptyList<String>()) { value = try { app.api.personen().drop(1) } catch (e: CancellationException) { throw e } catch (_: Exception) { emptyList() } }
    ModalBottomSheet(schliessen, containerColor = Farben.Weiss) {
        Column(Modifier.verticalScroll(rememberScrollState()).navigationBarsPadding().padding(bottom = 12.dp)) {
            Text(stringResource(R.string.kalender_filter), Modifier.padding(start = 20.dp, bottom = 8.dp), style = Schrift.Name)
            (listOf("" to stringResource(R.string.nur_meine), ALLE to stringResource(R.string.alle_im_team)) + personen.map { it to it }).forEach { (wert, name) ->
                Row(
                    Modifier.fillMaxWidth().selectable(wert == person, role = Role.RadioButton) { waehlen(wert); schliessen() }.heightIn(min = 52.dp).padding(horizontal = 20.dp, vertical = 8.dp),
                    Arrangement.spacedBy(12.dp), Alignment.CenterVertically,
                ) {
                    Text(name, Modifier.weight(1f), style = if (wert == person) Schrift.Zeile else Schrift.Lauf)
                    if (wert == person) Icon(Symbole.Tick, null, Modifier.size(20.dp), tint = Farben.Gold)
                }
            }
        }
    }
}
