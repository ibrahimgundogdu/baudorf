package de.baudorf.crm.ui

import android.graphics.ImageDecoder
import android.net.Uri
import android.provider.MediaStore
import android.provider.OpenableColumns
import android.widget.VideoView
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.PickVisualMediaRequest
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.aspectRatio
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.grid.GridCells
import androidx.compose.foundation.lazy.grid.GridItemSpan
import androidx.compose.foundation.lazy.grid.LazyVerticalGrid
import androidx.compose.foundation.lazy.grid.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.rememberModalBottomSheetState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.focus.onFocusChanged
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.input.VisualTransformation
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.viewinterop.AndroidView
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import androidx.navigation.NavHostController
import de.baudorf.crm.BuildConfig
import de.baudorf.crm.CrmApp
import de.baudorf.crm.R
import de.baudorf.crm.daten.Aenderung
import de.baudorf.crm.daten.Anhang
import de.baudorf.crm.daten.Bericht
import de.baudorf.crm.daten.Berichte
import de.baudorf.crm.daten.Foto
import de.baudorf.crm.daten.Kundenhinweis
import de.baudorf.crm.daten.Marke
import de.baudorf.crm.daten.Punkt
import de.baudorf.crm.daten.Zaehler
import java.io.File
import java.time.Instant
import java.time.ZoneId
import java.util.Locale
import kotlin.math.abs
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext

/** "1214,8" als Zahl, null wenn es keine ist. */
internal fun komma(s: String): Double? = s.replace(".", "").replace(',', '.').toDoubleOrNull()

/** Feld, das seinen Wert erst übernimmt, wenn man es verlässt oder kurz nicht mehr tippt. */
@Composable
internal fun EntwurfsFeld(
    wert: String, platzhalter: String, modifier: Modifier = Modifier, mehrzeilig: Boolean = false, maxLaenge: Int = 300, einheit: String? = null, zahl: Boolean = false, minus: Boolean = false,
    umformung: VisualTransformation = VisualTransformation.None, leerErlaubt: Boolean = true, gueltig: (String) -> Boolean = { true }, tippen: (String) -> Unit = {}, uebernehmen: (String?) -> Unit,
) {
    val von = if (zahl) wert.replace(".", "") else wert
    var text by rememberSaveable { mutableStateOf(von) }
    var gemerkt by rememberSaveable { mutableStateOf(von) }
    // Kam von außen ein neuer Wert, ohne dass hier getippt wurde: anzeigen.
    LaunchedEffect(von) { if (text == gemerkt) text = von; gemerkt = von }
    val sauber = text.trim()
    val gut = if (sauber.isEmpty()) leerErlaubt else gueltig(sauber)
    val fertig by rememberUpdatedState { if (gut && sauber != gemerkt) { gemerkt = sauber; uebernehmen(sauber.ifEmpty { null }) } }
    LaunchedEffect(text) { delay(1500); fertig() }
    DisposableEffect(Unit) { onDispose { fertig() } }
    Eingabe(
        text,
        { roh ->
            text = if (!zahl) roh else {
                val t = roh.replace('.', ',')
                val vorn = if (minus && t.startsWith("-")) "-" else ""
                val z = t.filter { it.isDigit() || it == ',' }
                vorn + z.substringBefore(',') + if (',' in z) "," + z.substringAfter(',').filter(Char::isDigit).take(2) else ""
            }
            tippen(text)
        },
        platzhalter, modifier.onFocusChanged { if (!it.isFocused) fertig() }, mehrzeilig = mehrzeilig, maxLaenge = maxLaenge, einheit = einheit,
        // Manche Zahlentastaturen haben kein Minus.
        tastatur = if (!zahl) KeyboardType.Text else if (minus) KeyboardType.Phone else KeyboardType.Decimal, umformung = umformung,
    )
    if (!gut && sauber.isNotEmpty()) Text(stringResource(R.string.ungueltig), Modifier.padding(top = 4.dp), style = Schrift.Klein, color = Farben.Rot)
}

// ---------------- Fotos und Videos

private fun uhr(ms: Long) = Instant.ofEpochMilli(ms).atZone(ZoneId.of("Europe/Berlin")).format(UHR)

@Composable
fun FotosSeite(app: CrmApp, nav: NavHostController, id: Int) = MitBericht(app, nav, id) { e, b ->
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    val meldung = LocalMeldung.current
    val laeuft by app.berichte.fortschritt.collectAsStateWithLifecycle()
    val nurWlan by app.berichte.nurWlan.collectAsStateWithLifecycle()
    var raum by rememberSaveable { mutableStateOf<String?>(null) }
    var holt by remember { mutableStateOf(false) }
    val fehler = stringResource(R.string.foto_fehler)
    val wahl = rememberLauncherForActivityResult(ActivityResultContracts.PickMultipleVisualMedia(20)) { liste ->
        if (liste.isEmpty()) return@rememberLauncherForActivityResult
        holt = true
        val ort = raum ?: b.raeume.firstOrNull()?.wert.orEmpty()
        app.imHintergrund {
            liste.forEach { uri ->
                try {
                    fotoAblegen(app, id, ImageDecoder.createSource(app.contentResolver, uri), ort, null, withContext(Dispatchers.IO) { aufgenommen(app, uri) })
                } catch (x: CancellationException) {
                    throw x
                } catch (_: Exception) {
                    meldung(fehler, null)
                }
            }
            holt = false
        }
    }
    val wartend = e.aufnahmen.associateBy { it.clientId }
    val gezeigt = b.fotos.filter { raum == null || it.raum == raum }.sortedBy { it.zeit }
    Column(Modifier.fillMaxSize()) {
        Kopfleiste(stringResource(R.string.fotos_videos), { nav.popBackStack() }, if (b.fotos.isEmpty()) null else stringResource(R.string.gesichert_n, b.fotos.size - wartend.size) + if (wartend.isEmpty()) "" else ", " + pluralStringResource(R.plurals.n_warten, wartend.size, wartend.size))
        if (b.fotos.isNotEmpty()) ChipLeiste {
            Chip(stringResource(R.string.alle_n, b.fotos.size), raum == null) { raum = null }
            b.fotos.map { it.raum }.distinct().forEach { r -> Chip(raumName(b, r), raum == r) { raum = if (raum == r) null else r } }
        }
        LazyVerticalGrid(GridCells.Fixed(2), Modifier.weight(1f), contentPadding = PaddingValues(start = 16.dp, end = 16.dp, top = 6.dp, bottom = 24.dp), horizontalArrangement = Arrangement.spacedBy(10.dp), verticalArrangement = Arrangement.spacedBy(12.dp)) {
            if (holt) item(span = { GridItemSpan(2) }) { Box(Modifier.fillMaxWidth(), Alignment.Center) { CircularProgressIndicator(Modifier.size(24.dp), color = Farben.Gold, strokeWidth = 2.dp) } }
            if (gezeigt.isEmpty()) item(span = { GridItemSpan(2) }) { Hinweis(stringResource(R.string.fotos_leer)) }
            items(gezeigt, { it.clientId ?: "${it.id}" }) { f ->
                Column(Modifier.clickable { f.clientId?.let { nav.navigate(ZielAufnahme(id, it)) } }) {
                    Box {
                        FotoBild(app, id, f, Modifier.fillMaxWidth().aspectRatio(1.47f).clip(RoundedCornerShape(12.dp)))
                        val a = wartend[f.clientId]
                        val p = laeuft[f.clientId]
                        Schild(
                            if (a == null) Marke(stringResource(R.string.gesichert), "green") else if (a.fehler != null) Marke(stringResource(R.string.abgelehnt), "red") else if (p != null) Marke("$p %", "blue") else Marke(stringResource(R.string.wartet), "gray"),
                            Modifier.padding(8.dp),
                        )
                        if (f.video) VideoMarke(stringResource(R.string.video) + " " + dauer(f.dauer), Modifier.align(Alignment.BottomStart).padding(8.dp))
                    }
                    Row(Modifier.fillMaxWidth().padding(top = 5.dp), Arrangement.spacedBy(6.dp)) {
                        Text(raumName(b, f.raum), Modifier.weight(1f), style = Schrift.KleinFett, maxLines = 1, overflow = TextOverflow.Ellipsis)
                        Text(uhr(f.zeit), style = Schrift.Klein, color = Farben.Leise)
                    }
                }
            }
            if (wartend.isNotEmpty()) item(span = { GridItemSpan(2) }) { Kasten("blue", Symbole.WolkeHoch, stringResource(if (nurWlan) R.string.bleiben_wlan else R.string.bleiben)) { nav.navigate(ZielWarteschlange) } }
        }
        Fussleiste {
            Knopf(stringResource(R.string.kamera), Modifier.weight(1f), Symbole.Kamera) { nav.navigate(ZielKamera(id, raum)) { launchSingleTop = true } }
            Knopf(stringResource(R.string.mediathek), Modifier.weight(1f), Symbole.Bild, dunkel = false) { wahl.launch(PickVisualMediaRequest(ActivityResultContracts.PickVisualMedia.ImageOnly)) }
        }
    }
}

@Composable
private fun VideoMarke(text: String, modifier: Modifier) = Text(text, modifier.background(Color(0xB31C1A17), RoundedCornerShape(5.dp)).padding(horizontal = 7.dp, vertical = 3.dp), style = Schrift.Mini, color = Color.White)

/** Wann das Bild aus der Mediathek entstanden ist, sonst jetzt. */
private fun aufgenommen(app: CrmApp, uri: Uri): Long = runCatching {
    app.contentResolver.query(uri, arrayOf(MediaStore.MediaColumns.DATE_TAKEN), null, null, null)?.use { if (it.moveToFirst()) it.getLong(0) else 0 }
}.getOrNull()?.takeIf { it > 0 } ?: System.currentTimeMillis()

/** Eine Aufnahme groß: ansehen, den Raum ändern oder löschen. */
@Composable
fun AufnahmeSeite(app: CrmApp, nav: NavHostController, ziel: ZielAufnahme) = MitBericht(app, nav, ziel.bericht) { _, b ->
    val f = b.fotos.find { it.clientId == ziel.clientId }
    val context = LocalContext.current
    var frage by remember { mutableStateOf(false) }
    if (f == null) { LaunchedEffect(Unit) { nav.popBackStack() }; return@MitBericht }
    Column(Modifier.fillMaxSize()) {
        Kopfleiste(raumName(b, f.raum), { nav.popBackStack() }, if (f.video) "${uhr(f.zeit)}, ${stringResource(R.string.video)} ${dauer(f.dauer)}" else uhr(f.zeit)) { SymbolKnopf(Symbole.Muell, stringResource(R.string.loeschen), Farben.Rot) { frage = true } }
        val video = app.berichte.video(ziel.bericht, ziel.clientId)
        val spielt = remember { f.video && video.exists() }
        Box(Modifier.weight(1f).fillMaxWidth().background(Color.Black), Alignment.Center) {
            if (spielt) AndroidView({ c -> VideoView(c).apply { setVideoPath(video.path); setOnPreparedListener { it.isLooping = true; start() } } }, onRelease = { it.stopPlayback() })
            else FotoBildGanz(app, ziel.bericht, f)
            if (f.video && !spielt) Knopf(stringResource(R.string.video_ansehen), Modifier.width(240.dp), Symbole.Extern, dunkel = false) { context.webseite("${BuildConfig.CRM_URL}/care/video/${f.id}") }
        }
        Row(Modifier.fillMaxWidth().navigationBarsPadding().horizontalScroll(rememberScrollState()).padding(16.dp), Arrangement.spacedBy(8.dp)) {
            (b.raeume.map { it.wert } + f.raum).distinct().forEach { r -> Chip(raumName(b, r), r == f.raum) { app.berichte.aendern(ziel.bericht, Aenderung("raum", clientId = ziel.clientId, wert = r)) } }
        }
    }
    if (frage) AlertDialog(
        { frage = false }, { TextButton({ frage = false; app.berichte.aendern(ziel.bericht, Aenderung("foto-weg", clientId = ziel.clientId)) }) { Text(stringResource(R.string.loeschen), color = Farben.Rot) } },
        dismissButton = { TextButton({ frage = false }) { Text(stringResource(R.string.abbrechen)) } }, text = { Text(stringResource(R.string.aufnahme_loeschen), style = Schrift.Lauf) }, containerColor = Farben.Weiss,
    )
}

@Composable
private fun FotoBildGanz(app: CrmApp, bericht: Int, f: Foto) = Bild(app, app.berichte.bild(bericht, f.clientId), if (f.id > 0) "care/foto/${f.id}" else null, Modifier.fillMaxSize(), 1600, ganz = true)

// ---------------- Prüfpunkte

@Composable
fun PunkteSeite(app: CrmApp, nav: NavHostController, id: Int) = MitBericht(app, nav, id) { _, b ->
    var offen by rememberSaveable { mutableStateOf<Int?>(null) }
    var mangel by rememberSaveable { mutableStateOf(false) }
    val geprueft = b.punkte.count { it.zustand != "offen" }
    Column(Modifier.fillMaxSize()) {
        Kopfleiste(stringResource(R.string.pruefpunkte), { nav.popBackStack() }, stringResource(R.string.von_geprueft, geprueft, b.punkte.size))
        Row(Modifier.fillMaxWidth().padding(horizontal = 16.dp).height(5.dp).clip(RoundedCornerShape(3.dp)).background(Farben.GoldFlaeche)) {
            if (geprueft > 0) Box(Modifier.weight(geprueft.toFloat()).height(5.dp).background(Farben.Gold, RoundedCornerShape(3.dp)))
            if (geprueft < b.punkte.size) Spacer(Modifier.weight((b.punkte.size - geprueft).toFloat()))
        }
        Column(Modifier.weight(1f).verticalScroll(rememberScrollState()).padding(start = 16.dp, end = 16.dp, bottom = 24.dp)) {
            b.punkte.groupBy { it.gruppe }.forEach { (gruppe, punkte) ->
                Row(Modifier.fillMaxWidth().padding(end = 4.dp), Arrangement.SpaceBetween, Alignment.Bottom) {
                    GruppenTitel(gruppe)
                    Text("${punkte.count { it.zustand != "offen" }} / ${punkte.size}", Modifier.padding(bottom = 6.dp), style = Schrift.Klein, color = Farben.Leise)
                }
                Karte {
                    punkte.forEachIndexed { i, p ->
                        if (i > 0) Trennlinie()
                        Row(Modifier.fillMaxWidth().clickable(enabled = p.zustand != "offen") { mangel = p.zustand == "mangel"; offen = p.id }.heightIn(min = 64.dp).padding(start = 16.dp, end = 12.dp, top = 9.dp, bottom = 9.dp), Arrangement.spacedBy(8.dp), Alignment.CenterVertically) {
                            Column(Modifier.weight(1f)) {
                                Text(p.name, style = Schrift.Zeile)
                                Text(if (p.zustand == "offen") stringResource(R.string.noch_offen) else p.ergebnis, style = Schrift.Klein, color = if (p.zustand == "mangel") Farben.Rot else Farben.Text, maxLines = 2, overflow = TextOverflow.Ellipsis)
                            }
                            Wahl(Symbole.Tick, "${p.name}: ${stringResource(R.string.in_ordnung)}", p.zustand == "ok", "green") {
                                app.berichte.aendern(id, if (p.zustand == "ok") Aenderung("punkt", "offen", null, p.id) else Aenderung("punkt", "ok", p.inOrdnung, p.id))
                            }
                            Wahl(Symbole.Achtung, "${p.name}: ${stringResource(R.string.auffaellig)}", p.zustand == "mangel", "red") { mangel = true; offen = p.id }
                        }
                    }
                }
            }
        }
        Fussleiste { Knopf(stringResource(if (geprueft < b.punkte.size) R.string.weiter_offen else R.string.fertig), Modifier.weight(1f)) { nav.popBackStack() } }
    }
    b.punkte.find { it.id == offen }?.let { p -> PunktBlatt(app, nav, b, p, mangel) { offen = null } }
}

@Composable
private fun Wahl(symbol: ImageVector, text: String, an: Boolean, ton: String, onClick: () -> Unit) {
    val (schrift, flaeche) = Farben.ton(ton)
    val form = RoundedCornerShape(12.dp)
    Box(
        Modifier.size(44.dp).clip(form).background(if (an) flaeche else Farben.Weiss).border(1.dp, if (an) schrift else Farben.KnopfRand, form).clickable(role = Role.Button, onClick = onClick)
            .semantics { contentDescription = text }, Alignment.Center,
    ) { Icon(symbol, null, Modifier.size(20.dp), tint = if (an) schrift else Farben.Leise) }
}

/** Was aufgefallen ist, mit Aufnahmen und auf Wunsch als Hinweis an den Kunden. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun PunktBlatt(app: CrmApp, nav: NavHostController, b: Bericht, p: Punkt, mangel: Boolean, schliessen: () -> Unit) {
    // Der Text steht so im Bericht, deshalb immer deutsch.
    val vorlagen = listOf(R.string.laub to "mit Laub belegt", R.string.feuchtigkeit to "Feuchtigkeit sichtbar", R.string.beschaedigt to "beschädigt", R.string.undicht to "undicht")
    var text by rememberSaveable(p.id) { mutableStateOf(if (p.zustand == (if (mangel) "mangel" else "ok")) p.ergebnis else "") }
    val hinweis = b.hinweise.find { it.punktId == p.id }
    var alsHinweis by rememberSaveable(p.id) { mutableStateOf(hinweis != null) }
    fun sichern() { if (text.isNotBlank() && (text.trim() != p.ergebnis || p.zustand != (if (mangel) "mangel" else "ok"))) app.berichte.aendern(b.id, Aenderung("punkt", if (mangel) "mangel" else "ok", text.trim(), p.id)) }
    ModalBottomSheet({ schliessen() }, sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true), containerColor = Farben.Weiss) {
        Column(Modifier.navigationBarsPadding().imePadding().padding(start = 16.dp, end = 16.dp, bottom = 16.dp)) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Column(Modifier.weight(1f)) { Text(p.name, style = Schrift.Name); Text(stringResource(if (mangel) R.string.was_aufgefallen else R.string.in_ordnung), style = Schrift.Klein, color = Farben.Text) }
                SymbolKnopf(Symbole.Kreuz, stringResource(R.string.schliessen), onClick = schliessen)
            }
            Column(Modifier.weight(1f, fill = false).verticalScroll(rememberScrollState())) {
                if (mangel) Box(Modifier.padding(top = 10.dp)) { Auswahlen { vorlagen.forEach { (name, satz) -> Chip(stringResource(name), text.contains(satz, true)) { if (text.isBlank() || vorlagen.any { it.second == text }) text = satz else if (!text.contains(satz, true)) text = "$text, $satz" } } } }
                FeldTitel(stringResource(R.string.ergebnis))
                Eingabe(text, { text = it }, stringResource(R.string.ergebnis_hilfe), maxLaenge = 200)
                if (mangel) {
                    FeldTitel(stringResource(R.string.fotos_videos))
                    AufnahmeReihe(app, b, p.id) { sichern(); nav.navigate(ZielKamera(b.id, p.nameDe, p.id)) }
                    Row(Modifier.padding(top = 16.dp).clip(RoundedCornerShape(14.dp)).background(Farben.GoldFlaeche)) { SchalterZeile(stringResource(R.string.als_hinweis), stringResource(R.string.als_hinweis_text), alsHinweis) { alsHinweis = it } }
                }
            }
            Knopf(stringResource(R.string.uebernehmen), Modifier.padding(top = 16.dp).fillMaxWidth(), aktiv = text.isNotBlank()) {
                sichern()
                schliessen()
                if (alsHinweis && mangel) nav.navigate(ZielKundenhinweis(b.id, hinweis?.clientId, p.id))
                else if (hinweis != null && mangel) app.berichte.aendern(b.id, Aenderung("hinweis-weg", clientId = hinweis.clientId))
            }
        }
    }
}

/** Aufnahmen zu einem Prüfpunkt, daneben die Kamera. */
@Composable
private fun AufnahmeReihe(app: CrmApp, b: Bericht, punktId: Int, aufnehmen: () -> Unit) = Row(Modifier.fillMaxWidth().horizontalScroll(rememberScrollState()), Arrangement.spacedBy(8.dp)) {
    b.fotos.filter { it.punktId == punktId }.forEach { f ->
        Box {
            FotoBild(app, b.id, f, Modifier.size(80.dp).clip(RoundedCornerShape(12.dp)), 300)
            if (f.video) VideoMarke(dauer(f.dauer), Modifier.align(Alignment.BottomStart).padding(5.dp))
        }
    }
    Column(Modifier.size(84.dp, 80.dp).clip(RoundedCornerShape(12.dp)).border(1.dp, Farben.KnopfRand, RoundedCornerShape(12.dp)).clickable(role = Role.Button, onClick = aufnehmen), Arrangement.Center, Alignment.CenterHorizontally) {
        Icon(Symbole.Kamera, null, Modifier.size(20.dp), tint = Farben.Text)
        Text(stringResource(R.string.aufnehmen), Modifier.padding(top = 5.dp), style = Schrift.Mini, color = Farben.Text)
    }
}

// ---------------- Zählerstände

@Composable
fun ZaehlerSeite(app: CrmApp, nav: NavHostController, id: Int) = MitBericht(app, nav, id) { _, b ->
    Column(Modifier.fillMaxSize().imePadding()) {
        Kopfleiste(stringResource(R.string.zaehlerstaende), { nav.popBackStack() }, stringResource(R.string.zaehler_text))
        Column(Modifier.weight(1f).verticalScroll(rememberScrollState()).padding(start = 16.dp, end = 16.dp, top = 4.dp, bottom = 24.dp), Arrangement.spacedBy(12.dp)) {
            b.zaehler.forEach { z -> ZaehlerKarte(app, nav, b, z) }
        }
        Fussleiste { Knopf(stringResource(R.string.fertig), Modifier.weight(1f)) { nav.popBackStack() } }
    }
}

private fun stand(d: Double, plus: Boolean = false) = java.text.DecimalFormat(if (plus) "+#,##0.##;-#,##0.##" else "#,##0.##", java.text.DecimalFormatSymbols(Locale.GERMANY)).format(d)

@Composable
private fun ZaehlerKarte(app: CrmApp, nav: NavHostController, b: Bericht, z: Zaehler) = Karte {
    var text by rememberSaveable { mutableStateOf(z.wert.orEmpty()) }
    val raum = "${stringResource(R.string.zaehler)} ${z.name}"
    Column(Modifier.padding(16.dp)) {
        Row(Modifier.padding(bottom = 10.dp), verticalAlignment = Alignment.CenterVertically) {
            Text(z.name, Modifier.weight(1f), style = Schrift.Zeile)
            z.zuletzt?.let { Text(stringResource(R.string.zuletzt, stand(it)), style = Schrift.Klein, color = Farben.Leise) }
        }
        Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            Column(Modifier.weight(1f)) {
                EntwurfsFeld(z.wert.orEmpty(), "", einheit = z.einheit, zahl = true, umformung = Tausender, maxLaenge = 20, gueltig = { w -> komma(w)?.let { it < 1_000_000_000 } == true }, tippen = { text = it }) { app.berichte.aendern(b.id, Aenderung("zaehler", z.art, it)) }
            }
            Box(Modifier.size(48.dp).clip(RoundedCornerShape(14.dp)).border(1.dp, Farben.KnopfRand, RoundedCornerShape(14.dp)).clickable(role = Role.Button) { nav.navigate(ZielKamera(b.id, "Zähler ${z.art}")) }, Alignment.Center) {
                Icon(Symbole.Kamera, "$raum: ${stringResource(R.string.foto_aufnehmen)}", Modifier.size(20.dp), tint = Farben.Tinte)
            }
        }
        val neu = komma(text)
        if (neu != null && z.zuletzt != null) {
            val mehr = neu - z.zuletzt
            val ueblich = z.ueblich
            val viel = ueblich != null && ueblich > 0 && mehr > 3 * ueblich
            val warnen = mehr < 0 || viel
            val farbe = if (warnen) Farben.ton("amber").first else Farben.Gruen
            Row(Modifier.padding(top = 10.dp), Arrangement.spacedBy(8.dp), Alignment.CenterVertically) {
                Icon(if (warnen) Symbole.Achtung else Symbole.Trend, null, Modifier.size(16.dp), tint = farbe)
                Text(
                    if (abs(mehr) < 0.005) stringResource(R.string.zaehler_gleich) else if (mehr < 0) stringResource(R.string.zaehler_weniger, stand(mehr, true)) else if (viel) stringResource(R.string.zaehler_viel, stand(mehr, true), stand(ueblich!!, true)) else stringResource(R.string.zaehler_mehr, stand(mehr, true)),
                    style = Schrift.Klein, color = if (warnen) farbe else Farben.Text,
                )
            }
        }
    }
}

// ---------------- Hinweise an den Kunden

@Composable
fun KundenhinweiseSeite(app: CrmApp, nav: NavHostController, id: Int) = MitBericht(app, nav, id) { _, b ->
    Column(Modifier.fillMaxSize()) {
        Kopfleiste(stringResource(R.string.hinweise_kunde), { nav.popBackStack() }, stringResource(R.string.bericht_nr, b.nummer))
        Column(Modifier.weight(1f).verticalScroll(rememberScrollState()).padding(horizontal = 16.dp, vertical = 6.dp)) {
            Karte {
                if (b.hinweise.isEmpty()) Hinweis(stringResource(R.string.keine))
                b.hinweise.forEachIndexed { i, h ->
                    if (i > 0) Trennlinie()
                    Angabe(if (h.empfehlung) Symbole.Achtung else Symbole.Sprechblase, h.titel, listOfNotNull(stringResource(if (h.empfehlung) R.string.empfehlung else R.string.beobachtung), h.betrag?.let { "$it €" }, h.pdf).joinToString(" · ")) { nav.navigate(ZielKundenhinweis(id, h.clientId)) }
                }
            }
        }
        Fussleiste { Knopf(stringResource(R.string.neuer_hinweis), Modifier.weight(1f), Symbole.Plus) { nav.navigate(ZielKundenhinweis(id)) } }
    }
}

@Composable
fun KundenhinweisSeite(app: CrmApp, nav: NavHostController, ziel: ZielKundenhinweis) = MitBericht(app, nav, ziel.bericht) { _, b ->
    val alt = remember { b.hinweise.find { it.clientId == ziel.clientId } }
    val hinweisId = rememberSaveable { alt?.clientId ?: Berichte.neueId() }
    val punkt = remember { b.punkte.find { it.id == (alt?.punktId ?: ziel.punktId) } }
    var empfehlung by rememberSaveable { mutableStateOf(alt?.empfehlung ?: (punkt != null)) }
    var titel by rememberSaveable { mutableStateOf(alt?.titel ?: punkt?.let { "${it.nameDe}: ${it.ergebnis}" }.orEmpty()) }
    var text by rememberSaveable { mutableStateOf(alt?.text.orEmpty()) }
    var betrag by rememberSaveable { mutableStateOf(alt?.betrag?.replace(".", "").orEmpty()) }
    var von by rememberSaveable { mutableStateOf(alt?.von.orEmpty()) }
    // Name und Größe, die Datei liegt schon im Ordner des Berichts.
    var pdfName by rememberSaveable { mutableStateOf<String?>(null) }
    var frage by remember { mutableStateOf(false) }
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    val meldung = LocalMeldung.current
    val pdfFehler = stringResource(R.string.pdf_fehler)
    val pdfDatei = File(app.berichte.ordner(b.id), "$hinweisId.pdf")
    val wahl = rememberLauncherForActivityResult(ActivityResultContracts.OpenDocument()) { uri ->
        if (uri != null) scope.launch {
            val name = withContext(Dispatchers.IO) { runCatching { kopieren(app, uri, pdfDatei) }.getOrNull() }
            if (name == null) meldung(pdfFehler, null) else pdfName = name
        }
    }
    val betragGut = betrag.isBlank() || (komma(betrag) ?: 0.0) > 0
    val gut = titel.isNotBlank() && text.isNotBlank() && (!empfehlung || betragGut)
    Column(Modifier.fillMaxSize().imePadding()) {
        Kopfleiste(stringResource(R.string.hinweis_kunde), { nav.popBackStack() }, stringResource(R.string.bericht_nr, b.nummer)) { if (alt != null) SymbolKnopf(Symbole.Muell, stringResource(R.string.loeschen), Farben.Rot) { frage = true } }
        Column(Modifier.weight(1f).verticalScroll(rememberScrollState()).padding(start = 16.dp, end = 16.dp, bottom = 24.dp)) {
            Auswahlen {
                Chip(stringResource(R.string.beobachtung), !empfehlung) { empfehlung = false }
                Chip(stringResource(R.string.empfehlung), empfehlung) { empfehlung = true }
            }
            FeldTitel(stringResource(R.string.titel))
            Eingabe(titel, { titel = it }, "", maxLaenge = 160)
            FeldTitel(stringResource(R.string.text))
            Eingabe(text, { text = it }, stringResource(if (empfehlung) R.string.empfehlung_hilfe else R.string.beobachtung_hilfe), mehrzeilig = true, maxLaenge = 2000)
            if (empfehlung) {
                Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                    Column(Modifier.weight(1f)) {
                        FeldTitel(stringResource(R.string.angebot))
                        Eingabe(betrag, { roh -> val t = roh.replace('.', ',').filter { it.isDigit() || it == ',' }; betrag = t.substringBefore(',').take(7) + if (',' in t) "," + t.substringAfter(',').filter(Char::isDigit).take(2) else "" }, "", einheit = "€", tastatur = KeyboardType.Decimal, umformung = Tausender)
                        if (!betragGut) Text(stringResource(R.string.ungueltig), Modifier.padding(top = 4.dp), style = Schrift.Klein, color = Farben.Rot)
                    }
                    Column(Modifier.weight(1f)) { FeldTitel(stringResource(R.string.fachbetrieb)); Eingabe(von, { von = it }, "", maxLaenge = 160) }
                }
                Row(
                    Modifier.padding(top = 16.dp).fillMaxWidth().clip(RoundedCornerShape(14.dp)).border(1.dp, Farben.KnopfRand, RoundedCornerShape(14.dp)).clickable(role = Role.Button) { runCatching { wahl.launch(arrayOf("application/pdf")) }.onFailure { meldung(context.getString(R.string.app_fehlt), null) } }.heightIn(min = 50.dp).padding(horizontal = 16.dp),
                    Arrangement.spacedBy(12.dp), Alignment.CenterVertically,
                ) {
                    Icon(Symbole.Notiz, null, Modifier.size(20.dp), tint = Farben.Text)
                    Text(pdfName ?: alt?.pdf ?: stringResource(R.string.pdf_anhaengen), Modifier.weight(1f), style = Schrift.Lauf, maxLines = 1, overflow = TextOverflow.Ellipsis)
                    if (pdfName != null || alt?.pdf != null) Icon(Symbole.Tick, null, Modifier.size(18.dp), tint = Farben.Gruen)
                }
            }
            if (punkt != null) {
                FeldTitel(stringResource(R.string.aufnahmen))
                AufnahmeReihe(app, b, punkt.id) { nav.navigate(ZielKamera(b.id, punkt.nameDe, punkt.id)) }
            }
        }
        Fussleiste {
            Knopf(stringResource(R.string.hinweis_speichern), Modifier.weight(1f), aktiv = gut) {
                app.berichte.aendern(b.id, Aenderung("hinweis", hinweis = Kundenhinweis(hinweisId, titel.trim(), text.trim(), empfehlung, betrag.trimEnd(',').ifBlank { null }.takeIf { empfehlung }, von.trim().ifBlank { null }.takeIf { empfehlung }, alt?.pdf, punkt?.id)))
                pdfName?.let { if (empfehlung) app.berichte.anhaengen(b.id, Anhang(hinweisId, it, pdfDatei.name, pdfDatei.length())) }
                nav.popBackStack()
            }
        }
    }
    if (frage) AlertDialog(
        { frage = false }, { TextButton({ frage = false; app.berichte.aendern(b.id, Aenderung("hinweis-weg", clientId = hinweisId)); nav.popBackStack() }) { Text(stringResource(R.string.loeschen), color = Farben.Rot) } },
        dismissButton = { TextButton({ frage = false }) { Text(stringResource(R.string.abbrechen)) } }, text = { Text(stringResource(R.string.hinweis_loeschen), style = Schrift.Lauf) }, containerColor = Farben.Weiss,
    )
}

/** Kopiert das PDF in die App und gibt seinen Namen zurück. null: zu groß oder kein PDF. */
private fun kopieren(app: CrmApp, uri: Uri, ziel: File): String? {
    ziel.parentFile!!.mkdirs()
    val halb = File(ziel.path + ".teil")
    try {
        app.contentResolver.openInputStream(uri)!!.use { von ->
            halb.outputStream().use { nach ->
                val teil = ByteArray(64 * 1024)
                var gesamt = 0L
                while (true) {
                    val n = von.read(teil)
                    if (n < 0) break
                    gesamt += n
                    if (gesamt > 15 * 1024 * 1024) return null
                    nach.write(teil, 0, n)
                }
            }
        }
        if (halb.inputStream().use { it.readNBytesKompatibel(4) }.decodeToString() != "%PDF" || !halb.renameTo(ziel)) return null
    } finally {
        halb.delete()
    }
    return app.contentResolver.query(uri, arrayOf(OpenableColumns.DISPLAY_NAME), null, null, null)?.use { if (it.moveToFirst()) it.getString(0) else null } ?: "Angebot.pdf"
}

private fun java.io.InputStream.readNBytesKompatibel(n: Int): ByteArray = ByteArray(n).also { var da = 0; while (da < n) { val x = read(it, da, n - da); if (x < 0) break; da += x } }
