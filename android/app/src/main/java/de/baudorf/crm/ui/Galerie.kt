package de.baudorf.crm.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.gestures.awaitEachGesture
import androidx.compose.foundation.gestures.awaitFirstDown
import androidx.compose.foundation.gestures.calculatePan
import androidx.compose.foundation.gestures.calculateZoom
import androidx.compose.foundation.gestures.detectTapGestures
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.aspectRatio
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.pager.HorizontalPager
import androidx.compose.foundation.pager.rememberPagerState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.selection.SelectionContainer
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.clipToBounds
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.input.pointer.positionChanged
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.IntSize
import androidx.compose.ui.unit.dp
import androidx.navigation.NavHostController
import de.baudorf.crm.CrmApp
import de.baudorf.crm.R
import de.baudorf.crm.daten.Feld
import de.baudorf.crm.daten.Gruppe
import de.baudorf.crm.daten.Marke

/** Fotos zum Wischen, ein Tipp zeigt das Bild groß. */
@Composable
fun FotoLeiste(app: CrmApp, fotos: List<String>, oeffnen: (Int) -> Unit) {
    val blatt = rememberPagerState { fotos.size }
    Box(Modifier.padding(bottom = 14.dp).fillMaxWidth().aspectRatio(1.5f).clip(RoundedCornerShape(16.dp))) {
        HorizontalPager(blatt, Modifier.fillMaxSize(), beyondViewportPageCount = 1) { i ->
            Bild(app, null, fotos[i], Modifier.fillMaxSize().clickable(role = Role.Button) { oeffnen(i) }, 1200, stringResource(R.string.foto_von, i + 1, fotos.size))
        }
        if (fotos.size > 1) Text(
            "${blatt.currentPage + 1} / ${fotos.size}",
            Modifier.align(Alignment.BottomEnd).padding(10.dp).background(Color(0xB31C1A17), RoundedCornerShape(6.dp)).padding(horizontal = 9.dp, vertical = 4.dp), style = Schrift.Mini, color = Color.White,
        )
    }
}

/** Ein Foto nach dem anderen auf der ganzen Seite, mit zwei Fingern oder Doppeltipp vergrößern. */
@Composable
fun GalerieSeite(app: CrmApp, nav: NavHostController, ziel: ZielGalerie) {
    val modell = ladeModell("objekt${ziel.objektId}") { app.api.objekt(ziel.objektId) }
    val d = modell.daten
    Column(Modifier.fillMaxSize()) {
        if (d == null || d.fotos.isEmpty()) {
            Kopfleiste(stringResource(R.string.fotos), { nav.popBackStack() })
            if (d == null) Warten(modell.fehler, modell::neuLaden)
            return
        }
        val blatt = rememberPagerState(ziel.foto.coerceIn(d.fotos.indices)) { d.fotos.size }
        Kopfleiste(stringResource(R.string.foto_von, blatt.currentPage + 1, d.fotos.size), { nav.popBackStack() }, d.name)
        HorizontalPager(blatt, Modifier.weight(1f).fillMaxWidth().background(Color.Black).navigationBarsPadding(), beyondViewportPageCount = 1) { i ->
            ZoomBild(blatt.settledPage == i) { Bild(app, null, d.fotos[i], Modifier.fillMaxSize(), 2400, stringResource(R.string.foto_von, i + 1, d.fotos.size), ganz = true) }
        }
    }
}

@Composable
private fun ZoomBild(vorn: Boolean, inhalt: @Composable () -> Unit) {
    var stufe by remember { mutableFloatStateOf(1f) }
    var ort by remember { mutableStateOf(Offset.Zero) }
    LaunchedEffect(vorn) { if (!vorn) { stufe = 1f; ort = Offset.Zero } }
    fun setzen(neu: Float, verschoben: Offset, flaeche: IntSize) {
        stufe = neu.coerceIn(1f, 5f)
        val x = flaeche.width * (stufe - 1) / 2
        val y = flaeche.height * (stufe - 1) / 2
        ort = Offset(verschoben.x.coerceIn(-x, x), verschoben.y.coerceIn(-y, y))
    }
    Box(
        Modifier.fillMaxSize().clipToBounds()
            .pointerInput(Unit) { detectTapGestures(onDoubleTap = { p -> if (stufe > 1f) setzen(1f, Offset.Zero, size) else setzen(2.5f, Offset(size.width / 2f - p.x, size.height / 2f - p.y) * 1.5f, size) }) }
            .pointerInput(Unit) {
                awaitEachGesture {
                    awaitFirstDown(requireUnconsumed = false)
                    do {
                        val e = awaitPointerEvent()
                        // Ein Finger auf dem Bild in normaler Größe gehört dem Wischen zum nächsten Foto.
                        if (e.changes.count { it.pressed } > 1 || stufe > 1f) {
                            setzen(stufe * e.calculateZoom(), ort + e.calculatePan(), size)
                            e.changes.forEach { if (it.positionChanged()) it.consume() }
                        }
                    } while (e.changes.any { it.pressed })
                }
            }
            .graphicsLayer { scaleX = stufe; scaleY = stufe; translationX = ort.x; translationY = ort.y },
    ) { inhalt() }
}

@Composable
fun AngabenKarte(g: Gruppe<Feld>) = Column { GruppenTitel(g.titel); Karte { Felder(g.zeilen) } }

@OptIn(ExperimentalLayoutApi::class)
@Composable
fun Merkmale(namen: List<String>) = FlowRow(horizontalArrangement = Arrangement.spacedBy(6.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) { namen.forEach { Schild(Marke(it, "blue")) } }

/** Lange Texte zuerst gekürzt. */
@Composable
fun LangerText(text: String) = Karte {
    var ganz by rememberSaveable(text) { mutableStateOf(false) }
    var lang by rememberSaveable(text) { mutableStateOf(false) }
    SelectionContainer { Text(text, Modifier.padding(16.dp), style = Schrift.Lauf, maxLines = if (ganz) Int.MAX_VALUE else 8, overflow = TextOverflow.Ellipsis, onTextLayout = { if (it.hasVisualOverflow) lang = true }) }
    if (lang) {
        Trennlinie()
        Box(Modifier.fillMaxWidth().clickable(role = Role.Button) { ganz = !ganz }.heightIn(min = 48.dp), Alignment.Center) { Text(stringResource(if (ganz) R.string.weniger_lesen else R.string.mehr_lesen), style = Schrift.KleinFett, color = Farben.Gold) }
    }
}
