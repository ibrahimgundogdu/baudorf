package de.baudorf.crm.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.itemsIndexed
import androidx.compose.foundation.lazy.rememberLazyListState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.pulltorefresh.PullToRefreshBox
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import androidx.navigation.NavHostController
import de.baudorf.crm.CrmApp
import de.baudorf.crm.R
import de.baudorf.crm.daten.GelesenEingabe
import de.baudorf.crm.daten.HinweisListe
import de.baudorf.crm.daten.HinweisZeile
import de.baudorf.crm.hinweise.Hinweise

/** Alle Benachrichtigungen der letzten 90 Tage, auch wenn sie auf dem Telefon schon weggewischt sind. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun HinweislisteSeite(app: CrmApp, nav: NavHostController) {
    val modell = listenModell<Boolean, HinweisListe, HinweisZeile>("hinweisliste", false) { ungelesen, seite -> app.api.hinweise(ungelesen, seite).let { Blatt(it, it.zeilen, it.mehr) } }
    val anzahl by app.ungelesen.collectAsStateWithLifecycle()
    val zeilen = remember(modell.zeilen) { modell.zeilen.distinctBy { it.id } }
    LaunchedEffect(modell.kopf) { modell.kopf?.let { app.ungelesen.value = it.ungelesen } }
    // Kommt eine neue Benachrichtigung an, während die Liste offen ist, soll sie gleich dastehen.
    LaunchedEffect(anzahl) { modell.kopf?.let { if (anzahl > it.ungelesen) modell.neuLaden() } }

    fun oeffnen(z: HinweisZeile) {
        if (!z.gelesen) {
            modell.zeilen = modell.zeilen.map { if (it.id == z.id) it.copy(gelesen = true) else it }
            app.gelesen(GelesenEingabe(id = z.id))
        }
        when (z.typ) {
            Hinweise.ANFRAGE, Hinweise.WIDERRUF -> if (z.zielId != null) nav.navigate(ZielAnfrage(z.zielId))
            Hinweise.TERMIN -> if (z.zielId != null) nav.navigate(ZielTermin(z.zielId))
            Hinweise.MORGEN -> nav.navigate(ZielKalender)
        }
    }

    Column(Modifier.fillMaxSize()) {
        Kopfleiste(stringResource(R.string.benachrichtigungen), { nav.popBackStack() }) {
            if (anzahl > 0) SymbolKnopf(Symbole.Haken, stringResource(R.string.alle_gelesen)) {
                modell.zeilen = modell.zeilen.map { it.copy(gelesen = true) }
                app.gelesen(null)
            }
            if (app.hinweise.moeglich) SymbolKnopf(Symbole.Regler, stringResource(R.string.einstellungen)) { nav.navigate(ZielBenachrichtigungen) }
        }
        ChipLeiste {
            Chip(stringResource(R.string.alle), !modell.filter) { modell.filtern(false) }
            Chip(stringResource(R.string.ungelesen) + if (anzahl > 0) " $anzahl" else "", modell.filter) { modell.filtern(true) }
        }
        FehlerZeile(modell.fehler.takeIf { modell.kopf != null })
        PullToRefreshBox(modell.laedt && modell.kopf != null, modell::neuLaden, Modifier.fillMaxSize()) {
            val liste = rememberLazyListState()
            ObenBeiWechsel(modell.filter, liste)
            LazyColumn(Modifier.fillMaxSize(), liste, PaddingValues(start = 16.dp, end = 16.dp, bottom = 24.dp)) {
                if (modell.kopf == null) { item { Warten(modell.fehler, modell::neuLaden) }; return@LazyColumn }
                if (zeilen.isEmpty() && !modell.laedt) item { Hinweis(stringResource(if (modell.filter) R.string.alles_gelesen else R.string.hinweise_leer)) }
                itemsIndexed(zeilen, { _, z -> z.id }) { i, z ->
                    val erste = i == 0 || zeilen[i - 1].tag != z.tag
                    val letzte = i == zeilen.lastIndex || zeilen[i + 1].tag != z.tag
                    if (erste) GruppenTitel(z.tag)
                    KartenTeil(erste, letzte, { oeffnen(z) }) { Zeile(app, z) }
                }
                if (modell.mehr) item { LaunchedEffect(modell.zeilen.size) { modell.nachladen() }; Hinweis("…") }
            }
        }
    }
}

@Composable
private fun Zeile(app: CrmApp, z: HinweisZeile) {
    val titel = z.titel ?: stringResource(if (z.typ == Hinweise.MORGEN) R.string.hinweis_tag else R.string.hinweis_probe)
    val text = z.text ?: if (z.typ == Hinweise.MORGEN) app.hinweise.tagText(z.daten.orEmpty()) else stringResource(R.string.hinweis_probe_text)
    val stand = stringResource(R.string.ungelesen)
    Row(Modifier.fillMaxWidth().padding(end = 14.dp, top = 12.dp, bottom = 12.dp), Arrangement.spacedBy(12.dp), Alignment.CenterVertically) {
        SymbolFeld(
            when (z.typ) { Hinweise.ANFRAGE, Hinweise.WIDERRUF -> Symbole.Post; Hinweise.TERMIN -> Symbole.Uhr; Hinweise.MORGEN -> Symbole.Kalender; else -> Symbole.Glocke },
            gold = !z.gelesen,
        )
        Column(Modifier.weight(1f)) {
            Text(titel, style = if (z.gelesen) Schrift.Lauf else Schrift.Zeile.copy(fontWeight = FontWeight.SemiBold), color = if (z.gelesen) Farben.Text else Farben.Tinte, maxLines = 1, overflow = TextOverflow.Ellipsis)
            if (text != null) Text(text, Modifier.padding(top = 1.dp), style = Schrift.Klein, color = if (z.gelesen) Farben.Leise else Farben.Text, maxLines = 2, overflow = TextOverflow.Ellipsis)
        }
        Column(horizontalAlignment = Alignment.End, verticalArrangement = Arrangement.spacedBy(8.dp)) {
            Text(z.uhr, style = Schrift.Klein, color = Farben.Leise)
            if (!z.gelesen) Box(Modifier.size(9.dp).background(Farben.Rot, CircleShape).semantics { contentDescription = stand })
        }
    }
}
