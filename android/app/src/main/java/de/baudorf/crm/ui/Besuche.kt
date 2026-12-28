package de.baudorf.crm.ui

import androidx.activity.compose.BackHandler
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.itemsIndexed
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.selection.toggleable
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.material3.pulltorefresh.PullToRefreshBox
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import androidx.navigation.NavHostController
import de.baudorf.crm.BuildConfig
import de.baudorf.crm.CrmApp
import de.baudorf.crm.R
import de.baudorf.crm.daten.Aenderung
import de.baudorf.crm.daten.ApiFehler
import de.baudorf.crm.daten.Bericht
import de.baudorf.crm.daten.BesuchZeile
import de.baudorf.crm.daten.Besuche
import de.baudorf.crm.daten.Entwurf
import de.baudorf.crm.daten.Marke
import de.baudorf.crm.daten.Veroeffentlicht
import java.time.LocalTime
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlinx.serialization.json.Json

// ---------------- Liste der Besuche

/** Begonnene Berichte, geplante Besuche und alle Objekte für einen Besuch ohne Termin. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun BesucheSeite(app: CrmApp, nav: NavHostController) {
    val modell = ladeModell("besuche") { app.berichte.besuche() }
    val alle by app.berichte.alle.collectAsStateWithLifecycle()
    val d = modell.daten
    // Ohne Empfang stehen wenigstens die Entwürfe da, die auf dem Telefon liegen.
    val lokal = alle.values.filter { !it.server.veroeffentlicht && d?.entwuerfe?.none { z -> z.id == it.server.id } != false }
    val entwuerfe = d?.entwuerfe.orEmpty().filter { alle[it.id]?.server?.veroeffentlicht != true } + lokal.map { BesuchZeile(it.server.id, it.server.name, stringResource(R.string.bericht_nr, it.server.nummer)) }
    Column(Modifier.fillMaxSize()) {
        Kopfleiste(stringResource(R.string.besuchsberichte), { nav.popBackStack() })
        FehlerZeile(modell.fehler.takeIf { d != null || entwuerfe.isNotEmpty() })
        PullToRefreshBox(modell.laedt && d != null, modell::neuLaden, Modifier.fillMaxSize()) {
            LazyColumn(Modifier.fillMaxSize(), contentPadding = PaddingValues(start = 16.dp, end = 16.dp, bottom = 32.dp)) {
                item { if (app.berichte.wartend > 0) WarteZeile(app) { nav.navigate(ZielWarteschlange) } }
                if (entwuerfe.isNotEmpty()) {
                    item { Abschnitt(stringResource(R.string.begonnen), entwuerfe.size) }
                    itemsIndexed(entwuerfe, { _, z -> "e${z.id}" }) { i, z -> Zeile(z, Symbole.Notiz, i == 0, i == entwuerfe.lastIndex) { nav.navigate(ZielBericht(z.id)) } }
                }
                if (d == null) { if (entwuerfe.isEmpty() || modell.fehler == null) item { Warten(modell.fehler, modell::neuLaden) }; return@LazyColumn }
                item { Abschnitt(stringResource(R.string.geplant), d.geplant.size) }
                if (d.geplant.isEmpty()) item { Karte { Hinweis(stringResource(R.string.keine_besuche)) } }
                itemsIndexed(d.geplant, { _, z -> "b${z.id}" }) { i, z -> Zeile(z, Symbole.Kalender, i == 0, i == d.geplant.lastIndex) { nav.navigate(ZielBesuch(besuchId = z.id)) } }
                item { Abschnitt(stringResource(R.string.ohne_termin), d.objekte.size) }
                itemsIndexed(d.objekte, { _, z -> "o${z.id}" }) { i, z -> Zeile(z, Symbole.Haus, i == 0, i == d.objekte.lastIndex) { nav.navigate(ZielBesuch(objektId = z.id)) } }
            }
        }
    }
}

@Composable
private fun Zeile(z: BesuchZeile, symbol: ImageVector, erste: Boolean, letzte: Boolean, oeffnen: () -> Unit) = KartenTeil(erste, letzte, oeffnen) {
    SymbolFeld(symbol)
    Column(Modifier.weight(1f).padding(horizontal = 12.dp, vertical = 11.dp)) {
        Text(z.name, style = Schrift.Zeile, maxLines = 1, overflow = TextOverflow.Ellipsis)
        Text(listOfNotNull(z.zeit, z.info).joinToString(" · "), style = Schrift.Klein, color = Farben.Text, maxLines = 1, overflow = TextOverflow.Ellipsis)
    }
    Icon(Symbole.Winkel, null, Modifier.padding(end = 14.dp).size(18.dp), tint = Farben.Leise)
}

// ---------------- Vor dem Besuch

@Composable
fun BesuchSeite(app: CrmApp, nav: NavHostController, ziel: ZielBesuch) {
    val modell = ladeModell("besuch${ziel.besuchId}-${ziel.objektId}") { app.api.besuch(ziel.besuchId, ziel.objektId) }
    val d = modell.daten
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    val meldung = LocalMeldung.current
    var laedt by remember { mutableStateOf(false) }
    Column(Modifier.fillMaxSize()) {
        Kopfleiste(stringResource(R.string.besuch), { nav.popBackStack() })
        if (d == null) { Warten(modell.fehler, modell::neuLaden); return }
        FehlerZeile(modell.fehler)
        Column(Modifier.weight(1f).verticalScroll(rememberScrollState()).padding(start = 16.dp, end = 16.dp, bottom = 24.dp)) {
            if (d.bild) Bild(app, null, "care/titelbild/${d.objektId}", Modifier.fillMaxWidth().height(150.dp).clip(RoundedCornerShape(16.dp)), 1000)
            Text(d.name, Modifier.padding(top = 12.dp), style = Schrift.Name)
            Text(d.adresse, Modifier.padding(top = 2.dp, bottom = 14.dp), style = Schrift.Klein, color = Farben.Text)
            Karte {
                Angabe(Symbole.Uhr, d.wann ?: stringResource(R.string.ohne_termin), d.durch ?: stringResource(R.string.kontrollgang))
                Trennlinie()
                Angabe(Symbole.Ort, stringResource(R.string.route_oeffnen), stringResource(R.string.in_karten_app)) { context.route(d.adresse) }
                d.schluessel.forEach { s -> Trennlinie(); Angabe(Symbole.Schluessel, s.name, s.wert.ifBlank { null }) }
            }
            d.wunsch?.let { Wunsch(it) }
            if (d.aufgaben.isNotEmpty()) {
                Abschnitt(stringResource(R.string.aufgaben), d.aufgaben.size)
                Karte { d.aufgaben.forEachIndexed { i, a -> if (i > 0) Trennlinie(); Text(a, Modifier.fillMaxWidth().padding(horizontal = 16.dp, vertical = 14.dp), style = Schrift.Lauf) } }
            }
        }
        Fussleiste {
            if (d.veroeffentlicht && d.berichtId != null) Knopf(stringResource(R.string.bericht_ansehen), Modifier.weight(1f), Symbole.Auge, dunkel = false) { context.webseite("${BuildConfig.CRM_URL}/care/berichte/${d.berichtId}") }
            else Knopf(stringResource(if (d.berichtId != null) R.string.besuch_fortsetzen else R.string.besuch_starten), Modifier.weight(1f), Symbole.PfeilRechts, laedt = laedt) {
                laedt = true
                scope.launch {
                    try {
                        val id = d.berichtId ?: app.berichte.starten(d.id, d.objektId)
                        nav.navigate(ZielBericht(id)) { popUpTo<ZielBesuch> { inclusive = true } }
                    } catch (e: CancellationException) {
                        throw e
                    } catch (e: Exception) {
                        meldung(context.fehlerText(e), null)
                    } finally {
                        laedt = false
                    }
                }
            }
        }
    }
}

@Composable
private fun Wunsch(text: String) = Row(Modifier.padding(top = 16.dp).fillMaxWidth().background(Farben.GoldFlaeche, RoundedCornerShape(14.dp)).padding(14.dp), Arrangement.spacedBy(12.dp)) {
    Icon(Symbole.Sprechblase, null, Modifier.size(20.dp), tint = Farben.Gold)
    Column {
        Text(stringResource(R.string.wunsch_kunde), style = Schrift.KleinFett, color = Farben.Gold)
        Text(text, style = Schrift.Lauf)
    }
}

// ---------------- Der Bericht

/** Seite eines Berichts. Holt ihn, falls er noch nicht auf dem Telefon liegt. */
@Composable
internal fun MitBericht(app: CrmApp, nav: NavHostController, id: Int, frisch: Boolean = false, inhalt: @Composable (Entwurf, Bericht) -> Unit) {
    val alle by app.berichte.alle.collectAsStateWithLifecycle()
    var fehler by remember { mutableStateOf<Exception?>(null) }
    var versuch by remember { mutableStateOf(0) }
    LaunchedEffect(id, versuch) {
        app.berichte.bereit()
        if (!frisch && app.berichte.alle.value[id] != null) return@LaunchedEffect
        fehler = null
        try {
            app.berichte.auffrischen(id)
        } catch (e: CancellationException) {
            throw e
        } catch (e: Exception) {
            fehler = e
        }
    }
    val e = alle[id]
    if (e == null) Column(Modifier.fillMaxSize()) { Kopfleiste(stringResource(R.string.bericht), { nav.popBackStack() }); Warten(fehler) { versuch++ } }
    else inhalt(e, e.sicht)
}

private enum class Stand { Leer, Wartet, Gut, Achtung }

@Composable
fun BerichtSeite(app: CrmApp, nav: NavHostController, id: Int) = MitBericht(app, nav, id, frisch = true) { e, b ->
    val context = LocalContext.current
    Column(Modifier.fillMaxSize()) {
        Kopfleiste(b.name, { nav.popBackStack() }, stringResource(R.string.bericht_nr, b.nummer)) { Schild(Marke(stringResource(if (b.veroeffentlicht) R.string.veroeffentlicht else R.string.entwurf), if (b.veroeffentlicht) "green" else "amber"), Modifier.padding(end = 12.dp)) }
        Column(Modifier.weight(1f).verticalScroll(rememberScrollState()).padding(start = 16.dp, end = 16.dp, bottom = 24.dp), Arrangement.spacedBy(16.dp)) {
            if (e.weg) {
                Kasten("red", Symbole.Achtung, stringResource(R.string.bericht_weg))
                Knopf(stringResource(R.string.vom_telefon_entfernen), Modifier.fillMaxWidth(), Symbole.Muell, dunkel = false) { nav.popBackStack(); app.berichte.verwerfen(id) }
                return@Column
            }
            if (b.veroeffentlicht) {
                Kasten("green", Symbole.Tick, stringResource(R.string.schon_veroeffentlicht))
                if (e.aufnahmen.isNotEmpty()) WarteZeile(app) { nav.navigate(ZielWarteschlange) }
                Knopf(stringResource(R.string.bericht_ansehen), Modifier.fillMaxWidth(), Symbole.Auge, dunkel = false) { context.webseite("${BuildConfig.CRM_URL}/care/berichte/$id") }
                return@Column
            }
            Begonnen(b)
            if (e.abgelehnt.isNotEmpty()) Kasten("red", Symbole.Achtung, stringResource(R.string.nicht_uebernommen) + "\n" + e.abgelehnt.joinToString("\n"), Symbole.Kreuz) { app.berichte.gelesen(id) }
            Karte {
                val fotos = b.fotos.count { !it.video }
                val videos = b.fotos.size - fotos
                val warten = e.aufnahmen.size
                val zahl = listOfNotNull(
                    pluralStringResource(R.plurals.n_fotos, fotos, fotos).takeIf { fotos > 0 || videos == 0 }, pluralStringResource(R.plurals.n_videos, videos, videos).takeIf { videos > 0 },
                    pluralStringResource(R.plurals.n_warten, warten, warten).takeIf { warten > 0 },
                ).joinToString(", ")
                Teil(Symbole.Kamera, R.string.fotos_videos, if (b.fotos.isEmpty()) stringResource(R.string.noch_leer) else zahl, if (e.aufnahmen.any { it.fehler != null }) Stand.Achtung else if (warten > 0) Stand.Wartet else if (b.fotos.isEmpty()) Stand.Leer else Stand.Gut) { nav.navigate(ZielFotos(id)) }
                Trennlinie()
                val geprueft = b.punkte.count { it.zustand != "offen" }
                Teil(Symbole.Haken, R.string.pruefpunkte, stringResource(R.string.von_geprueft, geprueft, b.punkte.size), if (geprueft == 0) Stand.Leer else if (geprueft < b.punkte.size) Stand.Wartet else if (b.punkte.any { it.zustand == "mangel" }) Stand.Achtung else Stand.Gut) { nav.navigate(ZielPunkte(id)) }
                if (b.zaehler.isNotEmpty()) {
                    Trennlinie()
                    val erfasst = b.zaehler.count { it.wert != null }
                    Teil(Symbole.Tacho, R.string.zaehlerstaende, stringResource(R.string.von_erfasst, erfasst, b.zaehler.size), if (erfasst == 0) Stand.Leer else if (erfasst < b.zaehler.size) Stand.Wartet else Stand.Gut) { nav.navigate(ZielZaehler(id)) }
                }
                Trennlinie()
                val empfehlungen = b.hinweise.count { it.empfehlung }
                val beobachtungen = b.hinweise.size - empfehlungen
                Teil(
                    Symbole.Sprechblase, R.string.hinweise_kunde,
                    listOfNotNull(pluralStringResource(R.plurals.n_empfehlungen, empfehlungen, empfehlungen).takeIf { empfehlungen > 0 }, pluralStringResource(R.plurals.n_beobachtungen, beobachtungen, beobachtungen).takeIf { beobachtungen > 0 }).joinToString(", ").ifEmpty { stringResource(R.string.keine) },
                    if (b.hinweise.isEmpty()) Stand.Leer else Stand.Achtung,
                ) { nav.navigate(if (b.hinweise.isEmpty()) ZielKundenhinweis(id) else ZielKundenhinweise(id)) }
                Trennlinie()
                Teil(Symbole.Notiz, R.string.zusammenfassung, b.zusammenfassung?.takeIf { it.isNotBlank() } ?: stringResource(R.string.noch_leer), if (b.zusammenfassung.isNullOrBlank()) Stand.Leer else Stand.Gut) { nav.navigate(ZielZusammenfassung(id)) }
            }
            if (e.aufnahmen.isNotEmpty()) WarteZeile(app) { nav.navigate(ZielWarteschlange) }
            b.wunsch?.let { Box(Modifier.padding(top = 0.dp)) { Wunsch(it) } }
            if (b.aufgaben.isNotEmpty()) Column {
                Row(Modifier.fillMaxWidth().padding(bottom = 8.dp), Arrangement.SpaceBetween, Alignment.CenterVertically) {
                    Text(stringResource(R.string.aufgaben_besuch), style = Schrift.Abschnitt)
                    Text("${b.aufgaben.count { it.erledigt }} / ${b.aufgaben.size}", style = Schrift.Klein, color = Farben.Leise)
                }
                Karte {
                    b.aufgaben.forEachIndexed { i, a ->
                        if (i > 0) Trennlinie()
                        Row(
                            Modifier.fillMaxWidth().toggleable(a.erledigt, role = Role.Checkbox) { app.berichte.aendern(id, Aenderung("aufgabe", id = a.id, wert = "$it")) }.heightIn(min = 52.dp).padding(horizontal = 16.dp, vertical = 12.dp),
                            Arrangement.spacedBy(12.dp), Alignment.CenterVertically,
                        ) { Text(a.text, Modifier.weight(1f), style = Schrift.Lauf); Kaestchen(a.erledigt) }
                    }
                }
            }
        }
        if (!e.weg && !b.veroeffentlicht) Fussleiste {
            Knopf(stringResource(R.string.kamera), Modifier.weight(1f), Symbole.Kamera) { nav.navigate(ZielKamera(id)) }
            Knopf(stringResource(R.string.vorschau), Modifier.weight(1f), Symbole.Auge, dunkel = false) { nav.navigate(ZielVorschau(id)) }
        }
    }
}

@Composable
private fun Begonnen(b: Bericht) {
    var minuten by remember(b.beginnMs) { mutableStateOf((System.currentTimeMillis() - b.beginnMs) / 60_000) }
    LaunchedEffect(b.beginnMs) { while (true) { delay(20_000); minuten = (System.currentTimeMillis() - b.beginnMs) / 60_000 } }
    // Ein Entwurf von gestern läuft nicht mehr.
    val text = if (minuten == 0L) stringResource(R.string.begonnen_um, b.beginn) else if (minuten in 1..599 && b.ende == null) stringResource(R.string.begonnen_seit, b.beginn, pluralStringResource(R.plurals.n_minuten, minuten.toInt(), minuten.toInt())) else stringResource(R.string.begonnen_am, b.datum.split("-").reversed().joinToString("."), b.beginn)
    Kasten("green", Symbole.Uhr, text)
}

/** Farbiger Kasten mit einem Satz. Mit onClick führt er weiter oder lässt sich schließen. */
@Composable
internal fun Kasten(ton: String, symbol: ImageVector, text: String, rechts: ImageVector = Symbole.Winkel, onClick: (() -> Unit)? = null) {
    val (schrift, flaeche) = Farben.ton(ton)
    Row(
        Modifier.fillMaxWidth().clip(RoundedCornerShape(12.dp)).background(flaeche).then(if (onClick != null) Modifier.clickable(role = Role.Button, onClick = onClick) else Modifier).padding(horizontal = 14.dp, vertical = 11.dp),
        Arrangement.spacedBy(12.dp), Alignment.CenterVertically,
    ) {
        Icon(symbol, null, Modifier.size(18.dp), tint = schrift)
        Text(text, Modifier.weight(1f), style = Schrift.KleinFett, color = schrift)
        if (onClick != null) Icon(rechts, null, Modifier.size(18.dp), tint = schrift)
    }
}

/** "3 Aufnahmen warten auf Internet" oder "werden gesendet". */
@Composable
internal fun WarteZeile(app: CrmApp, onClick: () -> Unit) {
    val alle by app.berichte.alle.collectAsStateWithLifecycle()
    val internet by app.berichte.internet.collectAsStateWithLifecycle()
    val nurWlan by app.berichte.nurWlan.collectAsStateWithLifecycle()
    val laeuft by app.berichte.fortschritt.collectAsStateWithLifecycle()
    val offen = alle.values.flatMap { it.aufnahmen }
    if (offen.isEmpty()) return
    val grund = if (!internet) R.plurals.warten_internet else if (laeuft.isEmpty() && nurWlan && offen.all { it.video }) R.plurals.warten_wlan else R.plurals.warten_senden
    Kasten("blue", Symbole.WolkeHoch, pluralStringResource(grund, offen.size, offen.size), onClick = onClick)
}

@Composable
private fun Teil(symbol: ImageVector, titel: Int, unter: String, stand: Stand, oeffnen: () -> Unit) = Row(
    Modifier.fillMaxWidth().clickable(onClick = oeffnen).heightIn(min = 66.dp).padding(horizontal = 16.dp, vertical = 11.dp), Arrangement.spacedBy(14.dp), Alignment.CenterVertically,
) {
    Icon(symbol, null, Modifier.size(20.dp), tint = Farben.Tinte)
    Column(Modifier.weight(1f)) {
        Text(stringResource(titel), style = Schrift.Zeile)
        Text(unter, style = Schrift.Klein, color = Farben.Text, maxLines = 1, overflow = TextOverflow.Ellipsis)
    }
    val form = CircleShape
    if (stand == Stand.Leer) Box(Modifier.size(24.dp).border(1.dp, Farben.KnopfRand, form))
    else {
        val (schrift, flaeche) = Farben.ton(when (stand) { Stand.Gut -> "green"; Stand.Achtung -> "red"; else -> "amber" })
        Box(Modifier.size(24.dp).background(flaeche, form), Alignment.Center) { Icon(when (stand) { Stand.Gut -> Symbole.Tick; Stand.Achtung -> Symbole.Achtung; else -> Symbole.Uhr }, null, Modifier.size(14.dp), tint = schrift) }
    }
    Icon(Symbole.Winkel, null, Modifier.size(18.dp), tint = Farben.Leise)
}

// ---------------- Zusammenfassung

@Composable
fun ZusammenfassungSeite(app: CrmApp, nav: NavHostController, id: Int) = MitBericht(app, nav, id) { _, b ->
    fun setzen(name: String, wert: String?) = app.berichte.aendern(id, Aenderung("feld", name, wert))
    var zeit by remember { mutableStateOf<String?>(null) }
    Column(Modifier.fillMaxSize().imePadding()) {
        Kopfleiste(stringResource(R.string.zusammenfassung), { nav.popBackStack() }, stringResource(R.string.bericht_nr, b.nummer))
        Column(Modifier.weight(1f).verticalScroll(rememberScrollState()).padding(start = 16.dp, end = 16.dp, bottom = 24.dp)) {
            FeldTitel(stringResource(R.string.text))
            EntwurfsFeld(b.zusammenfassung.orEmpty(), stringResource(R.string.zusammenfassung_hilfe), mehrzeilig = true, maxLaenge = 2000) { setzen("Zusammenfassung", it) }
            Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                Column(Modifier.weight(1f)) { FeldTitel(stringResource(R.string.beginn)); AuswahlFeld(b.beginn, Symbole.Uhr) { zeit = "Beginn" } }
                Column(Modifier.weight(1f)) { FeldTitel(stringResource(R.string.ende)); AuswahlFeld(b.ende ?: stringResource(R.string.beim_veroeffentlichen), Symbole.Uhr, leer = b.ende == null) { zeit = "Ende" } }
            }
            Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                Column(Modifier.weight(1f)) {
                    FeldTitel(stringResource(R.string.innentemperatur))
                    EntwurfsFeld(b.innenTemperatur.orEmpty(), "", einheit = "°C", zahl = true, minus = true, gueltig = { w -> komma(w)?.let { it in -40.0..60.0 } == true }) { setzen("InnenTemperatur", it) }
                }
                Column(Modifier.weight(1f)) {
                    FeldTitel(stringResource(R.string.luftfeuchte))
                    EntwurfsFeld(b.luftfeuchte.orEmpty(), "", einheit = "%", zahl = true, gueltig = { w -> komma(w)?.let { it in 0.0..100.0 } == true }) { setzen("Luftfeuchte", it) }
                }
            }
            FeldTitel(stringResource(R.string.witterung))
            EntwurfsFeld(b.witterung.orEmpty(), stringResource(R.string.witterung_hilfe), maxLaenge = 120) { setzen("Witterung", it) }
            FeldTitel(stringResource(R.string.durchgefuehrt_von))
            EntwurfsFeld(b.durchgefuehrtVon, "", maxLaenge = 120, gueltig = { it.isNotBlank() }, leerErlaubt = false) { setzen("DurchgefuehrtVon", it) }
        }
        Fussleiste { Knopf(stringResource(R.string.fertig), Modifier.weight(1f)) { nav.popBackStack() } }
    }
    zeit?.let { name ->
        val start = (if (name == "Beginn") b.beginn else b.ende)?.let { runCatching { LocalTime.parse(it) }.getOrNull() } ?: LocalTime.now()
        ZeitDialog(start, { zeit = null }) { t -> if (t != null || name == "Ende") setzen(name, t?.format(UHR)) }
    }
}

// ---------------- Vorschau und Veröffentlichen

@Composable
fun VorschauSeite(app: CrmApp, nav: NavHostController, id: Int) = MitBericht(app, nav, id) { e, b ->
    val scope = rememberCoroutineScope()
    val context = LocalContext.current
    val meldung = LocalMeldung.current
    var laedt by remember { mutableStateOf(false) }
    var ohne by rememberSaveable { mutableStateOf(emptyList<Int>()) }
    BackHandler(laedt) { }
    Column(Modifier.fillMaxSize()) {
        Kopfleiste(stringResource(R.string.vorschau), { if (!laedt) nav.popBackStack() }, stringResource(R.string.vorschau_text))
        Column(Modifier.weight(1f).verticalScroll(rememberScrollState()).padding(start = 16.dp, end = 16.dp, bottom = 24.dp)) {
            Karte {
                b.fotos.firstOrNull()?.let { FotoBild(app, id, it, Modifier.fillMaxWidth().height(150.dp), 1000) }
                Column(Modifier.padding(16.dp)) {
                    Text(stringResource(R.string.kontrollgang_am, tagText(b.datum, app.sprache())), style = Schrift.Abschnitt)
                    Text(b.zusammenfassung?.takeIf { it.isNotBlank() } ?: stringResource(R.string.zusammenfassung_fehlt), Modifier.padding(top = 6.dp), style = Schrift.Lauf, color = Farben.Text, maxLines = 6, overflow = TextOverflow.Ellipsis)
                    Row(Modifier.padding(top = 12.dp)) {
                        val videos = b.fotos.count { it.video }
                        listOf(R.string.fotos to b.fotos.size - videos, R.string.videos to videos, R.string.geprueft to b.punkte.count { it.zustand != "offen" }, R.string.hinweise to b.hinweise.size).forEach { (name, zahl) ->
                            Column(Modifier.weight(1f)) { Text(stringResource(name), style = Schrift.Mini, color = Farben.Text, maxLines = 1); Text("$zahl", style = Schrift.Zeile) }
                        }
                    }
                }
            }
            val offen = b.punkte.count { it.zustand == "offen" }
            val maengel = buildList<@Composable () -> Unit> {
                if (offen > 0) add { Pruefung(Symbole.Achtung, "amber", pluralStringResource(R.plurals.punkte_offen, offen, offen), stringResource(R.string.punkte_offen_text)) { nav.navigate(ZielPunkte(id)) { launchSingleTop = true } } }
                if (b.zusammenfassung.isNullOrBlank()) add { Pruefung(Symbole.Achtung, "amber", stringResource(R.string.zusammenfassung_fehlt), stringResource(R.string.zusammenfassung_fehlt_text)) { nav.navigate(ZielZusammenfassung(id)) } }
                if (b.fotos.isEmpty()) add { Pruefung(Symbole.Kamera, "amber", stringResource(R.string.keine_fotos), stringResource(R.string.keine_fotos_text)) { nav.navigate(ZielFotos(id)) } }
                if (e.aufnahmen.isNotEmpty()) add { Pruefung(Symbole.WolkeHoch, "blue", pluralStringResource(R.plurals.laden_noch, e.aufnahmen.size, e.aufnahmen.size), stringResource(R.string.laden_noch_text)) { nav.navigate(ZielWarteschlange) } }
            }
            if (maengel.isNotEmpty()) {
                Abschnitt(stringResource(R.string.vor_veroeffentlichen))
                Karte { maengel.forEachIndexed { i, m -> if (i > 0) Trennlinie(); m() } }
            }
            Abschnitt(stringResource(R.string.wer_benachrichtigt))
            Karte {
                if (b.empfaenger.isEmpty()) Hinweis(stringResource(R.string.keine_empfaenger))
                b.empfaenger.forEachIndexed { i, p ->
                    if (i > 0) Trennlinie()
                    val an = p.id !in ohne
                    SchalterZeile(p.name, stringResource(if (an) R.string.bekommt_mail else R.string.bekommt_keine_mail), an) { ohne = if (it) ohne - p.id else ohne + p.id }
                }
            }
        }
        Fussleiste {
            Knopf(stringResource(R.string.bericht_veroeffentlichen), Modifier.weight(1f), Symbole.Senden, laedt = laedt) {
                laedt = true
                scope.launch {
                    try {
                        val v = app.berichte.veroeffentlichen(id, b.empfaenger.map { it.id } - ohne.toSet())
                        nav.navigate(ZielFertig(id, Json.encodeToString(v), e.aufnahmen.isNotEmpty())) { popUpTo<ZielBericht> { inclusive = true } }
                    } catch (x: CancellationException) {
                        throw x
                    } catch (x: Exception) {
                        meldung(if (x is ApiFehler.KeinNetz) context.getString(R.string.veroeffentlichen_netz) else context.fehlerText(x), null)
                    } finally {
                        laedt = false
                    }
                }
            }
        }
    }
}

@Composable
private fun Pruefung(symbol: ImageVector, ton: String, titel: String, text: String, oeffnen: () -> Unit) = Row(
    Modifier.fillMaxWidth().clickable(onClick = oeffnen).padding(horizontal = 16.dp, vertical = 12.dp), Arrangement.spacedBy(14.dp), Alignment.CenterVertically,
) {
    Icon(symbol, null, Modifier.size(20.dp), tint = Farben.ton(ton).first)
    Column(Modifier.weight(1f)) { Text(titel, style = Schrift.Zeile); Text(text, style = Schrift.Klein, color = Farben.Text) }
    Icon(Symbole.Winkel, null, Modifier.size(18.dp), tint = Farben.Leise)
}

@Composable
internal fun SchalterZeile(titel: String, text: String?, an: Boolean, aendern: (Boolean) -> Unit) = Row(
    Modifier.fillMaxWidth().toggleable(an, role = Role.Switch, onValueChange = aendern).heightIn(min = 60.dp).padding(horizontal = 16.dp, vertical = 9.dp), Arrangement.spacedBy(12.dp), Alignment.CenterVertically,
) {
    Column(Modifier.weight(1f)) { Text(titel, style = Schrift.Zeile); if (text != null) Text(text, style = Schrift.Klein, color = Farben.Text) }
    Umschalter(an)
}

private fun tagText(datum: String, sprache: String): String = java.time.LocalDate.parse(datum).format(java.time.format.DateTimeFormatter.ofPattern(if (sprache == "de") "d. MMMM" else "d MMMM", java.util.Locale.forLanguageTag(sprache)))

// ---------------- Fertig

@Composable
fun FertigSeite(app: CrmApp, nav: NavHostController, ziel: ZielFertig) {
    val v = remember { Json { ignoreUnknownKeys = true }.decodeFromString<Veroeffentlicht>(ziel.daten) }
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    val meldung = LocalMeldung.current
    var zurueck by rememberSaveable { mutableStateOf(emptyList<Int>()) }
    var sendet by remember { mutableStateOf<Int?>(null) }
    // Zurück statt neu öffnen: sonst käme mit dem gemerkten Stand diese Seite wieder.
    val heim = { nav.popBackStack<ZielHeute>(false) }
    BackHandler { heim() }
    Column(Modifier.fillMaxSize()) {
        Column(Modifier.weight(1f).verticalScroll(rememberScrollState()).padding(horizontal = 24.dp, vertical = 48.dp), Arrangement.Center, Alignment.CenterHorizontally) {
            Box(Modifier.size(72.dp).background(Farben.ton("green").second, CircleShape), Alignment.Center) { Icon(Symbole.Tick, null, Modifier.size(30.dp), tint = Farben.Gruen) }
            Text(stringResource(R.string.ist_veroeffentlicht), Modifier.padding(top = 24.dp, bottom = 8.dp), style = Schrift.Name, textAlign = TextAlign.Center)
            val saetze = listOfNotNull(
                if (v.benachrichtigt.isNotEmpty()) pluralStringResource(R.plurals.wurde_benachrichtigt, v.benachrichtigt.size, v.benachrichtigt.joinToString(", ")) else if (v.war) null else stringResource(R.string.niemand_benachrichtigt),
                if (v.fehlgeschlagen.isNotEmpty()) stringResource(R.string.mail_fehlgeschlagen, v.fehlgeschlagen.joinToString(", ")) else null,
                if (ziel.wartet) stringResource(R.string.aufnahmen_folgen) else null,
            )
            Text(saetze.joinToString(" "), style = Schrift.Lauf, color = Farben.Text, textAlign = TextAlign.Center)
            if (v.naechster != null || v.schluessel.isNotEmpty()) Karte(Modifier.padding(top = 24.dp)) {
                v.naechster?.let { Angabe(Symbole.Kalender, stringResource(R.string.naechster_besuch), it) }
                v.schluessel.forEachIndexed { i, s ->
                    if (i > 0 || v.naechster != null) Trennlinie()
                    Row(Modifier.fillMaxWidth().padding(start = 16.dp, end = 8.dp, top = 10.dp, bottom = 10.dp), Arrangement.spacedBy(14.dp), Alignment.CenterVertically) {
                        Icon(Symbole.Schluessel, null, Modifier.size(20.dp), tint = Farben.Text)
                        Column(Modifier.weight(1f)) { Text(stringResource(R.string.schluessel_zurueck, s.name), style = Schrift.Zeile); if (s.ort.isNotBlank()) Text(s.ort, style = Schrift.Klein, color = Farben.Text) }
                        if (s.id in zurueck) Schild(Marke(stringResource(R.string.bestaetigt), "green"), Modifier.padding(end = 8.dp))
                        else if (sendet == s.id) CircularProgressIndicator(Modifier.padding(end = 14.dp).size(20.dp), color = Farben.Gold, strokeWidth = 2.dp)
                        else Text(
                            stringResource(R.string.bestaetigen), Modifier.clip(RoundedCornerShape(8.dp)).background(Farben.ton("amber").second).clickable(enabled = sendet == null, role = Role.Button) {
                                sendet = s.id
                                scope.launch {
                                    try {
                                        app.api.schluesselZurueck(s.id)
                                        zurueck = zurueck + s.id
                                    } catch (e: CancellationException) {
                                        throw e
                                    } catch (e: Exception) {
                                        meldung(context.fehlerText(e), null)
                                    } finally {
                                        sendet = null
                                    }
                                }
                            }.padding(horizontal = 10.dp, vertical = 10.dp),
                            style = Schrift.KleinFett, color = Farben.ton("amber").first,
                        )
                    }
                }
            }
        }
        Column(Modifier.navigationBarsPadding().padding(16.dp), Arrangement.spacedBy(10.dp)) {
            Knopf(stringResource(R.string.zurueck_heute), Modifier.fillMaxWidth()) { heim() }
            Knopf(stringResource(R.string.bericht_ansehen), Modifier.fillMaxWidth(), Symbole.Auge, dunkel = false) { context.webseite("${BuildConfig.CRM_URL}/care/berichte/${ziel.bericht}") }
        }
    }
}

// ---------------- Warteschlange

@Composable
fun WarteschlangeSeite(app: CrmApp, nav: NavHostController) {
    val alle by app.berichte.alle.collectAsStateWithLifecycle()
    val internet by app.berichte.internet.collectAsStateWithLifecycle()
    val nurWlan by app.berichte.nurWlan.collectAsStateWithLifecycle()
    val laeuft by app.berichte.fortschritt.collectAsStateWithLifecycle()
    val offen = alle.values.flatMap { e -> e.aufnahmen.map { e to it } }
    Column(Modifier.fillMaxSize()) {
        Kopfleiste(stringResource(R.string.warteschlange), { nav.popBackStack() }, stringResource(if (offen.isEmpty()) R.string.alles_gesendet else if (internet) R.string.wird_gesendet else R.string.kein_internet))
        Column(Modifier.weight(1f).verticalScroll(rememberScrollState()).padding(start = 16.dp, end = 16.dp, bottom = 24.dp)) {
            if (!internet) { Kasten("amber", Symbole.Achtung, stringResource(R.string.weiterarbeiten)); Spacer(Modifier.height(14.dp)) }
            Karte {
                if (offen.isEmpty()) Hinweis(stringResource(R.string.nichts_wartet))
                offen.forEachIndexed { i, (e, a) ->
                    if (i > 0) Trennlinie()
                    Row(Modifier.fillMaxWidth().padding(12.dp), Arrangement.spacedBy(12.dp), Alignment.CenterVertically) {
                        Bild(app, app.berichte.bild(e.server.id, a.clientId), null, Modifier.size(48.dp).clip(RoundedCornerShape(10.dp)), 200)
                        Column(Modifier.weight(1f)) {
                            val raum = raumName(e.server, a.raum)
                            Text(if (a.video) stringResource(R.string.video_in, raum, dauer(a.dauer)) else stringResource(R.string.foto_in, raum), style = Schrift.Zeile, maxLines = 1, overflow = TextOverflow.Ellipsis)
                            Text(a.fehler ?: (groesse(a.bytes, app.sprache()) + if (a.video && nurWlan) ", " + stringResource(R.string.nur_ueber_wlan) else ""), style = Schrift.Klein, color = if (a.fehler != null) Farben.Rot else Farben.Text)
                        }
                        val p = laeuft[a.clientId]
                        Schild(if (a.fehler != null) Marke(stringResource(R.string.abgelehnt), "red") else if (p != null) Marke("$p %", "blue") else Marke(stringResource(R.string.wartet), "gray"))
                    }
                }
            }
            Abschnitt(stringResource(R.string.einstellung))
            Karte { SchalterZeile(stringResource(R.string.videos_wlan), stringResource(R.string.videos_wlan_text), nurWlan) { app.berichte.nurWlan(it) } }
        }
        if (offen.isNotEmpty()) Fussleiste { Knopf(stringResource(R.string.jetzt_versuchen), Modifier.weight(1f), Symbole.WolkeHoch, laedt = laeuft.isNotEmpty()) { app.berichte.nochmal() } }
    }
}

internal fun raumName(b: Bericht, wert: String) = b.raeume.find { it.wert == wert }?.name ?: wert

private fun groesse(bytes: Long, sprache: String): String {
    val mb = bytes / (1024.0 * 1024)
    return if (mb < 0.1) "${bytes / 1024 + 1} KB" else "%.${if (mb < 10) 1 else 0}f MB".format(java.util.Locale.forLanguageTag(sprache), mb)
}
