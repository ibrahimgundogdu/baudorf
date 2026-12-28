package de.baudorf.crm.ui

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.lazy.rememberLazyListState
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Text
import androidx.compose.material3.pulltorefresh.PullToRefreshBox
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.navigation.NavHostController
import de.baudorf.crm.CrmApp
import de.baudorf.crm.R
import de.baudorf.crm.daten.Objekt
import de.baudorf.crm.daten.Objekte

private data class ObjektFilter(val q: String = "", val status: Int? = null)

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun ObjekteSeite(app: CrmApp, nav: NavHostController) {
    val modell = listenModell<ObjektFilter, Objekte, Objekt>("objekte", ObjektFilter()) { f, _ -> app.api.objekte(f.q, f.status).let { Blatt(it, it.zeilen, false) } }
    val kopf = modell.kopf
    var suche by rememberSaveable { mutableStateOf(modell.filter.q) }
    LaunchedEffect(suche) { modell.filtern(modell.filter.copy(q = suche.trim()), warten = 300) }
    MitPlus(nav) {
        Column(Modifier.fillMaxSize()) {
            SeitenTitel(stringResource(R.string.objekte))
            Eingabe(suche, { suche = it }, stringResource(R.string.suche_objekte), Modifier.padding(horizontal = 16.dp), Symbole.Suche, suche = true, maxLaenge = 100)
            if (kopf != null) ChipLeiste {
                Chip(stringResource(R.string.alle_n, kopf.gesamt), modell.filter.status == null) { modell.filtern(modell.filter.copy(status = null)) }
                kopf.status.forEach { s -> Chip("${s.name} ${s.anzahl}", modell.filter.status == s.id) { modell.filtern(modell.filter.copy(status = s.id)) } }
            }
            FehlerZeile(modell.fehler.takeIf { kopf != null })
            PullToRefreshBox(modell.laedt && kopf != null, modell::neuLaden, Modifier.fillMaxSize()) {
                LazyColumn(Modifier.fillMaxSize(), rememberLazyListState(), PaddingValues(start = 16.dp, end = 16.dp, top = 6.dp, bottom = 96.dp), verticalArrangement = Arrangement.spacedBy(10.dp)) {
                    if (kopf == null) { item { Warten(modell.fehler, modell::neuLaden) }; return@LazyColumn }
                    if (modell.zeilen.isEmpty() && !modell.laedt) item { Hinweis(stringResource(R.string.nichts_gefunden)) }
                    items(modell.zeilen, { it.id }) { o -> ObjektKarte(app, o) { nav.navigate(ZielObjekt(o.id)) } }
                }
            }
        }
    }
}

@Composable
private fun ObjektKarte(app: CrmApp, o: Objekt, oeffnen: () -> Unit) = Karte(onClick = oeffnen) {
    Column(Modifier.padding(14.dp)) {
        Row(horizontalArrangement = Arrangement.spacedBy(12.dp), verticalAlignment = Alignment.CenterVertically) {
            if (o.bild != null) Bild(app, null, o.bild, Modifier.size(84.dp, 68.dp).clip(RoundedCornerShape(10.dp)), 400) else SymbolFeld(Symbole.Gebaeude)
            Column(Modifier.weight(1f)) {
                Text(o.name, style = Schrift.Zeile, maxLines = 2, overflow = TextOverflow.Ellipsis)
                if (o.info != null) Text(o.info, style = Schrift.Klein, color = Farben.Text, maxLines = 1, overflow = TextOverflow.Ellipsis)
            }
            if (o.status != null) Schild(o.status)
        }
        Row(Modifier.fillMaxWidth().padding(top = 10.dp), verticalAlignment = Alignment.CenterVertically) {
            Text(o.preis, style = Schrift.Abschnitt)
            Spacer(Modifier.weight(1f))
            if (o.flaeche != null) Text(o.flaeche, style = Schrift.Klein, color = Farben.Text)
        }
    }
}

@Composable
fun ObjektSeite(app: CrmApp, nav: NavHostController, id: Int) {
    val modell = ladeModell("objekt$id") { app.api.objekt(id) }
    val d = modell.daten
    val context = LocalContext.current
    Column(Modifier.fillMaxSize()) {
        Kopfleiste(stringResource(R.string.objekt), { nav.popBackStack() })
        if (d == null) { Warten(modell.fehler, modell::neuLaden); return }
        FehlerZeile(modell.fehler)
        Column(Modifier.weight(1f).verticalScroll(rememberScrollState()).padding(start = 16.dp, end = 16.dp, bottom = 24.dp)) {
            if (d.fotos.isNotEmpty()) FotoLeiste(app, d.fotos) { nav.navigate(ZielGalerie(d.id, it)) }
            if (d.marken.isNotEmpty()) Schilder(d.marken, Modifier.padding(bottom = 10.dp))
            Text(d.name, style = Schrift.Name)
            Text(d.adresse, Modifier.padding(top = 4.dp, bottom = 14.dp), style = Schrift.Klein, color = Farben.Text)
            Karte {
                d.zahlen.chunked(3).forEachIndexed { i, reihe ->
                    if (i > 0) Trennlinie()
                    Row(Modifier.padding(horizontal = 6.dp, vertical = 12.dp)) {
                        reihe.forEach { z ->
                            Column(Modifier.weight(1f).padding(horizontal = 8.dp)) {
                                Text(z.name, style = Schrift.Mini, color = Farben.Text, maxLines = 1, overflow = TextOverflow.Ellipsis)
                                Text(z.wert, Modifier.padding(top = 3.dp), style = Schrift.Zeile)
                            }
                        }
                        repeat(3 - reihe.size) { Spacer(Modifier.weight(1f)) }
                    }
                }
            }
            val wege = buildList {
                if (d.karteMoeglich) add(Triple(Symbole.Ort, R.string.karte) { context.karteZeigen(d.adresse) })
                if (d.website != null) add(Triple(Symbole.Welt, R.string.website_oeffnen) { context.webseite(d.website) })
                if (d.video != null) add(Triple(Symbole.Video, R.string.video_starten) { context.webseite(d.video) })
            }
            if (wege.isNotEmpty()) Karte(Modifier.padding(top = 14.dp)) { wege.forEachIndexed { i, (symbol, text, oeffnen) -> if (i > 0) Trennlinie(); MenueZeile(symbol, stringResource(text), onClick = oeffnen) } }
            d.texte.forEach { t -> Abschnitt(t.name); LangerText(t.wert) }
            if (d.angaben.isNotEmpty()) Abschnitt(stringResource(R.string.details))
            d.angaben.forEach { AngabenKarte(it) }
            if (d.merkmale.isNotEmpty()) { GruppenTitel(stringResource(R.string.merkmale)); Merkmale(d.merkmale) }
            if (d.beteiligte.isNotEmpty()) { Abschnitt(stringResource(R.string.beteiligte), d.beteiligte.size); VerweisKarte(d.beteiligte) { nav.navigate(ZielKontakt(it)) } }
            if (d.interessenten.isNotEmpty()) { Abschnitt(stringResource(R.string.interessenten)); VerweisKarte(d.interessenten) { nav.navigate(ZielKontakt(it)) } }
            Abschnitt(stringResource(R.string.verlauf))
            VerlaufKarte(d.verlauf)
        }
        Fussleiste {
            Knopf(stringResource(R.string.aufgabe), Modifier.weight(1f), Symbole.Plus, dunkel = false) { nav.navigate(ZielAufgabeNeu(objektId = d.id, bezug = d.name)) }
            Knopf(stringResource(R.string.notiz), Modifier.weight(1f), Symbole.Notiz) { nav.navigate(ZielEintragNeu(false, objektId = d.id, bezug = d.name)) }
        }
    }
}
