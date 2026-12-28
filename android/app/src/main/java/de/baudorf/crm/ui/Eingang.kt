package de.baudorf.crm.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.lazy.rememberLazyListState
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.text.selection.SelectionContainer
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.SwipeToDismissBox
import androidx.compose.material3.SwipeToDismissBoxState
import androidx.compose.material3.SwipeToDismissBoxValue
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
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalSoftwareKeyboardController
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.navigation.NavHostController
import de.baudorf.crm.CrmApp
import de.baudorf.crm.R
import de.baudorf.crm.daten.Anfrage
import de.baudorf.crm.daten.AnfrageDetail
import de.baudorf.crm.daten.Anfragen
import de.baudorf.crm.daten.Feld
import de.baudorf.crm.daten.GelesenEingabe
import de.baudorf.crm.daten.Marke
import de.baudorf.crm.daten.STATUS_ERLEDIGT
import de.baudorf.crm.daten.STATUS_IN_BEARBEITUNG
import de.baudorf.crm.daten.STATUS_NEU
import de.baudorf.crm.hinweise.Hinweise
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.launch

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun EingangSeite(app: CrmApp, nav: NavHostController, bearbeiten: Boolean) {
    val modell = listenModell<String, Anfragen, Anfrage>("eingang", "offen") { filter, seite -> app.api.eingang(filter, seite).let { Blatt(it, it.zeilen, it.mehr) } }
    val kopf = modell.kopf
    LaunchedEffect(kopf) { if (kopf != null) app.neu.value = kopf.neu }
    val scope = rememberCoroutineScope()
    val meldung = LocalMeldung.current
    val context = LocalContext.current
    val erledigtText = stringResource(R.string.als_erledigt)

    fun erledigen(a: Anfrage) {
        val vorher = modell.zeilen
        modell.zeilen = vorher.filter { it.id != a.id }
        scope.launch {
            try {
                app.api.anfrageStatus(a.id, STATUS_ERLEDIGT)
                meldung(erledigtText) {
                    scope.launch {
                        try { app.api.anfrageStatus(a.id, a.status) } catch (e: CancellationException) { throw e } catch (e: Exception) { meldung(context.fehlerText(e), null) }
                        modell.neuLaden()
                    }
                }
            } catch (e: CancellationException) {
                throw e
            } catch (e: Exception) {
                modell.zeilen = vorher
                meldung(context.fehlerText(e), null)
            }
            modell.neuLaden()
        }
    }

    Column(Modifier.fillMaxSize()) {
        SeitenTitel(stringResource(R.string.eingang))
        ChipLeiste {
            @Composable
            fun Wahl(name: String, text: String) = Chip(text, modell.filter == name) { modell.filtern(name) }
            Wahl("offen", stringResource(R.string.offen_n, kopf?.offen ?: 0))
            if (kopf?.care == true) { Wahl("web", "baudorf.de"); Wahl("care", stringResource(R.string.property_care)) }
            Wahl("erledigt", stringResource(R.string.erledigt))
        }
        FehlerZeile(modell.fehler.takeIf { kopf != null })
        PullToRefreshBox(modell.laedt && kopf != null, modell::neuLaden, Modifier.fillMaxSize()) {
            val liste = rememberLazyListState()
            LaunchedEffect(modell.filter) { liste.scrollToItem(0) }
            LazyColumn(Modifier.fillMaxSize(), liste) {
                if (kopf == null) { item { Warten(modell.fehler, modell::neuLaden) }; return@LazyColumn }
                if (modell.zeilen.isEmpty() && !modell.laedt) item { Hinweis(stringResource(if (modell.filter == "erledigt") R.string.erledigt_leer else R.string.eingang_leer)) }
                val wischbar = bearbeiten && modell.filter != "erledigt"
                items(modell.zeilen, { it.id }) { a ->
                    Column(Modifier.animateItem()) {
                        Trennlinie()
                        if (wischbar) Wischbar({ erledigen(a) }) { AnfrageZeile(a) { nav.navigate(ZielAnfrage(a.id)) } }
                        else AnfrageZeile(a) { nav.navigate(ZielAnfrage(a.id)) }
                    }
                }
                if (modell.zeilen.isNotEmpty()) item {
                    Trennlinie()
                    if (modell.mehr) { LaunchedEffect(modell.zeilen.size) { modell.nachladen() } }
                    else if (wischbar) Row(Modifier.fillMaxWidth().padding(17.dp), Arrangement.Center, Alignment.CenterVertically) {
                        Icon(Symbole.PfeilRechts, null, Modifier.size(16.dp), tint = Farben.Leise)
                        Spacer(Modifier.width(8.dp))
                        Text(stringResource(R.string.wischen), style = Schrift.Klein, color = Farben.Leise)
                    }
                }
            }
        }
    }
}

@Composable
private fun Wischbar(erledigt: () -> Unit, inhalt: @Composable () -> Unit) {
    // Bewusst nicht "saveable": kommt die Zeile nach "Rückgängig" zurück, darf sie sich nicht an das Wischen erinnern
    // und sich gleich wieder selbst erledigen.
    val zustand = remember { SwipeToDismissBoxState(SwipeToDismissBoxValue.Settled) { it * .35f } }
    SwipeToDismissBox(
        zustand, enableDismissFromEndToStart = false, onDismiss = { if (it == SwipeToDismissBoxValue.StartToEnd) erledigt() },
        backgroundContent = {
            Row(Modifier.fillMaxSize().background(Farben.Gruen).padding(start = 20.dp), Arrangement.spacedBy(8.dp), Alignment.CenterVertically) {
                Icon(Symbole.Haken, null, Modifier.size(20.dp), tint = Farben.Weiss)
                Text(stringResource(R.string.erledigt), style = Schrift.Zeile, color = Farben.Weiss)
            }
        },
    ) { inhalt() }
}

@Composable
private fun AnfrageZeile(a: Anfrage, oeffnen: () -> Unit) {
    Row(Modifier.fillMaxWidth().background(Farben.Weiss).clickable(onClick = oeffnen).padding(horizontal = 16.dp, vertical = 14.dp), Arrangement.spacedBy(12.dp)) {
        Avatar(a.initialen)
        Column(Modifier.weight(1f)) {
            Row(Modifier.fillMaxWidth(), Arrangement.spacedBy(8.dp), Alignment.CenterVertically) {
                Text(a.name, Modifier.weight(1f), style = Schrift.Zeile, fontWeight = if (a.neu) FontWeight.SemiBold else FontWeight.Normal, maxLines = 1, overflow = TextOverflow.Ellipsis)
                Text(a.zeit, style = Schrift.Klein, color = if (a.neu) Farben.Gold else Farben.Leise)
            }
            Text(a.text, Modifier.padding(vertical = 6.dp), style = Schrift.Klein, color = Farben.Text, maxLines = 2, overflow = TextOverflow.Ellipsis)
            Schilder(a.marken)
        }
    }
}

// ---------------- Eine Anfrage

@Composable
fun AnfrageSeite(app: CrmApp, nav: NavHostController, id: Int, bearbeiten: Boolean) {
    val modell = ladeModell("anfrage$id") { app.api.anfrage(id) }
    LaunchedEffect(id) { app.gelesen(GelesenEingabe(ziel = Hinweise.ANFRAGE, zielId = id)) }
    val d = modell.daten
    val scope = rememberCoroutineScope()
    val meldung = LocalMeldung.current
    val context = LocalContext.current
    var sendet by remember { mutableStateOf(false) }
    val erledigtText = stringResource(R.string.als_erledigt)
    val gespeichertText = stringResource(R.string.gespeichert)
    val tastatur = LocalSoftwareKeyboardController.current

    fun aendern(danach: (AnfrageDetail) -> Unit, aufruf: suspend () -> AnfrageDetail) {
        if (sendet) return
        sendet = true
        scope.launch {
            try {
                val vorher = modell.daten?.status
                val neu = aufruf()
                modell.daten = neu
                if (vorher == STATUS_NEU && neu.status != STATUS_NEU) app.neu.value = (app.neu.value - 1).coerceAtLeast(0)
                danach(neu)
            } catch (e: CancellationException) {
                throw e
            } catch (e: Exception) {
                meldung(context.fehlerText(e), null)
            } finally {
                sendet = false
            }
        }
    }

    Column(Modifier.fillMaxSize().imePadding()) {
        Kopfleiste(stringResource(R.string.anfrage), { nav.popBackStack() })
        if (d == null) { Warten(modell.fehler, modell::neuLaden); return }
        var notiz by rememberSaveable(d.notiz) { mutableStateOf(d.notiz.orEmpty()) }
        FehlerZeile(modell.fehler)
        Column(Modifier.weight(1f).verticalScroll(rememberScrollState()).padding(start = 16.dp, end = 16.dp, bottom = 24.dp), Arrangement.spacedBy(14.dp)) {
            Personenkopf(d.initialen, d.name, d.untertitel, d.marken)
            d.warnung?.let { Warnung(it) }
            if (d.telefon != null || d.email != null) Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                if (d.telefon != null) Kachel(stringResource(R.string.anrufen), Symbole.Telefon, dunkel = true) { context.anrufen(d.telefon) }
                if (d.whatsApp != null) Kachel(stringResource(R.string.whatsapp), Symbole.WhatsApp) { context.whatsApp(d.whatsApp) }
                if (d.email != null) Kachel(stringResource(R.string.antworten), Symbole.Post, dunkel = d.telefon == null) { context.mailen(d.email, d.antwortBetreff) }
            }
            Karte {
                Column(Modifier.padding(16.dp), Arrangement.spacedBy(8.dp)) {
                    Text(d.betreff ?: stringResource(R.string.nachricht), style = Schrift.KleinFett, color = Farben.Text)
                    SelectionContainer { Text(d.nachricht, style = Schrift.Lauf) }
                }
                if (d.felder.isNotEmpty()) { Trennlinie(); Felder(d.felder) }
            }
            if (d.kontaktId != null || d.link != null) Karte {
                if (d.kontaktId != null) Row(
                    Modifier.fillMaxWidth().clickable { nav.navigate(ZielKontakt(d.kontaktId)) }.padding(horizontal = 14.dp, vertical = 12.dp), Arrangement.spacedBy(12.dp), Alignment.CenterVertically,
                ) {
                    SymbolFeld(Symbole.Person)
                    Column(Modifier.weight(1f)) {
                        Text(stringResource(R.string.kontakt_im_crm), style = Schrift.Zeile)
                        Text(d.kontaktName.orEmpty(), style = Schrift.Klein, color = Farben.Text, maxLines = 1, overflow = TextOverflow.Ellipsis)
                    }
                    Schild(if (d.kontaktNeu) Marke(stringResource(R.string.neu_angelegt), "amber") else Marke(stringResource(R.string.bekannt), "green"))
                }
                if (d.kontaktId != null && d.link != null) Trennlinie()
                if (d.link != null) MenueZeile(Symbole.Extern, stringResource(R.string.website_oeffnen)) { context.webseite(d.link) }
            }
            if (d.angaben.isNotEmpty()) Karte { Felder(d.angaben) }
            if (bearbeiten) Eingabe(notiz, { notiz = it }, stringResource(R.string.notiz_schreiben), mehrzeilig = true, maxLaenge = 2000)
            else if (d.notiz != null) Karte {
                Column(Modifier.padding(16.dp), Arrangement.spacedBy(8.dp)) {
                    Text(stringResource(R.string.interne_notiz), style = Schrift.KleinFett, color = Farben.Text)
                    Text(d.notiz, style = Schrift.Lauf)
                }
            }
        }
        if (bearbeiten) Fussleiste {
            when {
                // Über der Tastatur ist nur für einen Knopf Platz: eine angefangene Notiz geht vor.
                notiz.trim() != d.notiz.orEmpty() -> Knopf(stringResource(R.string.speichern), Modifier.weight(1f), laedt = sendet) {
                    tastatur?.hide()
                    aendern({ meldung(gespeichertText, null) }) { app.api.anfrageNotiz(id, notiz) }
                }
                d.status == STATUS_ERLEDIGT -> Knopf(stringResource(R.string.wieder_oeffnen), Modifier.weight(1f), dunkel = false, aktiv = !sendet) { aendern({}) { app.api.anfrageStatus(id, STATUS_IN_BEARBEITUNG) } }
                else -> {
                    if (d.status == STATUS_NEU) Knopf(stringResource(R.string.kuemmern), Modifier.weight(1f), dunkel = false, aktiv = !sendet) { aendern({ meldung(gespeichertText, null) }) { app.api.anfrageStatus(id, STATUS_IN_BEARBEITUNG) } }
                    Knopf(stringResource(R.string.erledigt), Modifier.weight(1f), Symbole.Haken, aktiv = !sendet) { aendern({ meldung(erledigtText, null) }) { app.api.anfrageStatus(id, STATUS_ERLEDIGT) } }
                }
            }
        }
    }
}

@Composable
fun Personenkopf(initialen: String, name: String, unter: String?, marken: List<Marke>) {
    Column(verticalArrangement = Arrangement.spacedBy(12.dp)) {
        Row(horizontalArrangement = Arrangement.spacedBy(14.dp), verticalAlignment = Alignment.CenterVertically) {
            Avatar(initialen)
            Column {
                Text(name, style = Schrift.Name)
                if (unter != null) Text(unter, Modifier.padding(top = 2.dp), style = Schrift.Klein, color = Farben.Text)
            }
        }
        if (marken.isNotEmpty()) Schilder(marken)
    }
}

@Composable
fun Warnung(text: String) {
    val (schrift, flaeche) = Farben.ton("red")
    Row(Modifier.fillMaxWidth().background(flaeche, androidx.compose.foundation.shape.RoundedCornerShape(12.dp)).padding(12.dp), Arrangement.spacedBy(10.dp)) {
        Icon(Symbole.Achtung, null, Modifier.size(18.dp), tint = schrift)
        Text(text, style = Schrift.Klein, color = schrift)
    }
}

/** Name links, Wert rechts. Lange Werte dürfen umbrechen und lassen sich markieren. */
@Composable
fun Felder(felder: List<Feld>) {
    val context = LocalContext.current
    SelectionContainer {
        Column(Modifier.padding(horizontal = 16.dp)) {
            felder.forEachIndexed { i, f ->
                if (i > 0) Trennlinie()
                val oeffnen: (() -> Unit)? = when (f.art) {
                    "telefon" -> { { context.anrufen(f.wert) } }
                    "email" -> { { context.mailen(f.wert) } }
                    "web" -> { { context.webseite(if (f.wert.startsWith("http")) f.wert else "https://${f.wert}") } }
                    "karte" -> { { context.karteZeigen(f.wert) } }
                    else -> null
                }
                Row(Modifier.fillMaxWidth().then(if (oeffnen == null) Modifier else Modifier.clickable(onClick = oeffnen)).padding(vertical = 12.dp), Arrangement.spacedBy(16.dp)) {
                    Text(f.name, Modifier.weight(.38f), style = Schrift.Klein, color = Farben.Text)
                    Text(f.wert, Modifier.weight(.62f), style = Schrift.KleinFett, color = if (oeffnen == null) Farben.Tinte else Farben.Gold, textAlign = TextAlign.End)
                }
            }
        }
    }
}

@Composable
fun MenueZeile(symbol: androidx.compose.ui.graphics.vector.ImageVector, text: String, wert: String? = null, winkel: Boolean = true, onClick: () -> Unit) {
    Row(Modifier.fillMaxWidth().clickable(onClick = onClick).height(52.dp).padding(horizontal = 16.dp), Arrangement.spacedBy(14.dp), Alignment.CenterVertically) {
        Icon(symbol, null, Modifier.size(20.dp), tint = Farben.Text)
        Text(text, Modifier.weight(1f), style = Schrift.Lauf)
        if (wert != null) Text(wert, style = Schrift.Klein, color = Farben.Leise)
        if (winkel) Icon(Symbole.Winkel, null, Modifier.size(18.dp), tint = Farben.Leise) else Box(Modifier)
    }
}
