package de.baudorf.crm.ui

import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ColumnScope
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.RowScope
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.navigationBars
import androidx.compose.foundation.layout.offset
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.layout.windowInsetsPadding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.compositionLocalOf
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalSoftwareKeyboardController
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.input.KeyboardCapitalization
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.input.VisualTransformation
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import de.baudorf.crm.R
import de.baudorf.crm.daten.Marke

/** Kurze Meldung am unteren Rand, wahlweise mit "Rückgängig". */
val LocalMeldung = compositionLocalOf<(String, (() -> Unit)?) -> Unit> { { _, _ -> } }

/** Öffnet das Menü links. null auf Seiten ohne Menü. */
val LocalMenue = compositionLocalOf<(() -> Unit)?> { null }

@Composable
fun Avatar(initialen: String, groesse: Dp = 40.dp) {
    Box(Modifier.size(groesse).background(Farben.GoldFlaeche, CircleShape), Alignment.Center) {
        Text(initialen, style = Schrift.Zeile, color = Farben.Gold, maxLines = 1)
    }
}

@Composable
fun Schild(marke: Marke, modifier: Modifier = Modifier) {
    val (schrift, flaeche) = Farben.ton(marke.ton)
    Row(modifier.background(flaeche, RoundedCornerShape(5.dp)).padding(horizontal = 6.dp, vertical = 2.dp), verticalAlignment = Alignment.CenterVertically) {
        if (marke.punkt) {
            Box(Modifier.size(6.dp).background(schrift, CircleShape))
            Spacer(Modifier.width(5.dp))
        }
        Text(marke.text, style = Schrift.Mini, color = schrift, maxLines = 1, overflow = TextOverflow.Ellipsis)
    }
}

@Composable
fun Schilder(marken: List<Marke>, modifier: Modifier = Modifier) {
    FlowRow(modifier, horizontalArrangement = Arrangement.spacedBy(6.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) { marken.forEach { Schild(it) } }
}

private val KartenForm = RoundedCornerShape(16.dp)

@Composable
fun Karte(modifier: Modifier = Modifier, onClick: (() -> Unit)? = null, inhalt: @Composable ColumnScope.() -> Unit) {
    Column(
        modifier.fillMaxWidth().clip(KartenForm).background(Farben.Weiss).border(1.dp, Farben.Linie, KartenForm)
            .then(if (onClick != null) Modifier.clickable(onClick = onClick) else Modifier),
        content = inhalt,
    )
}

/** Zeile einer Karte in einer langen Liste: nur die erste und letzte Zeile sind abgerundet. */
@Composable
fun KartenTeil(erste: Boolean, letzte: Boolean, onClick: () -> Unit, inhalt: @Composable RowScope.() -> Unit) {
    val oben = if (erste) 16.dp else 0.dp
    val unten = if (letzte) 16.dp else 0.dp
    Column(
        Modifier.fillMaxWidth().background(Farben.Linie, RoundedCornerShape(oben, oben, unten, unten))
            .padding(start = 1.dp, end = 1.dp, top = if (erste) 1.dp else 0.dp, bottom = 1.dp)
    ) {
        val innenOben = if (erste) 15.dp else 0.dp
        val innenUnten = if (letzte) 15.dp else 0.dp
        val form = RoundedCornerShape(innenOben, innenOben, innenUnten, innenUnten)
        Row(
            Modifier.fillMaxWidth().clip(form).background(Farben.Weiss).clickable(onClick = onClick).heightIn(min = 64.dp).padding(start = 14.dp),
            verticalAlignment = Alignment.CenterVertically, content = inhalt,
        )
    }
}

@Composable
fun Trennlinie() = HorizontalDivider(thickness = 1.dp, color = Farben.Linie)

@Composable
fun Abschnitt(titel: String, anzahl: Int? = null, mehr: String? = null, onMehr: () -> Unit = {}) {
    Row(Modifier.fillMaxWidth().padding(top = 14.dp, bottom = 8.dp), verticalAlignment = Alignment.CenterVertically) {
        Text(titel, Modifier.semantics { heading() }, style = Schrift.Abschnitt)
        if (anzahl != null && anzahl > 0) Text("$anzahl", Modifier.padding(start = 6.dp), style = Schrift.Abschnitt, color = Farben.Leise)
        Spacer(Modifier.weight(1f))
        if (mehr != null) Text(mehr, Modifier.clip(RoundedCornerShape(8.dp)).clickable(role = Role.Button, onClick = onMehr).padding(horizontal = 8.dp, vertical = 6.dp), style = Schrift.KleinFett, color = Farben.Gold)
    }
}

@Composable
fun GruppenTitel(text: String) = Text(text, Modifier.padding(start = 4.dp, top = 16.dp, bottom = 6.dp).semantics { heading() }, style = Schrift.KleinFett, color = Farben.Text)

@Composable
fun Knopf(text: String, modifier: Modifier = Modifier, symbol: ImageVector? = null, dunkel: Boolean = true, aktiv: Boolean = true, laedt: Boolean = false, onClick: () -> Unit) {
    val form = RoundedCornerShape(14.dp)
    val farbe = if (dunkel) Farben.Weiss else if (aktiv) Farben.Tinte else Farben.Leise
    Row(
        modifier.heightIn(min = 48.dp).clip(form).background(if (!dunkel) Farben.Weiss else if (aktiv) Farben.Tinte else Farben.Leise)
            .then(if (dunkel) Modifier else Modifier.border(BorderStroke(1.dp, Farben.KnopfRand), form))
            .clickable(enabled = aktiv && !laedt, role = Role.Button, onClick = onClick).padding(horizontal = 12.dp, vertical = 10.dp),
        horizontalArrangement = Arrangement.Center, verticalAlignment = Alignment.CenterVertically,
    ) {
        if (laedt) CircularProgressIndicator(Modifier.size(18.dp), color = farbe, strokeWidth = 2.dp)
        else if (symbol != null) Icon(symbol, null, Modifier.size(18.dp), tint = farbe)
        if (laedt || symbol != null) Spacer(Modifier.width(8.dp))
        Text(text, style = Schrift.Zeile, color = farbe, textAlign = TextAlign.Center, maxLines = 2)
    }
}

/** Kachel mit Symbol über dem Text: Anrufen, WhatsApp, Antworten. */
@Composable
fun RowScope.Kachel(text: String, symbol: ImageVector, dunkel: Boolean = false, onClick: () -> Unit) {
    val form = RoundedCornerShape(14.dp)
    val farbe = if (dunkel) Farben.Weiss else Farben.Tinte
    Column(
        Modifier.weight(1f).heightIn(min = 66.dp).clip(form).background(if (dunkel) Farben.Tinte else Farben.Weiss)
            .then(if (dunkel) Modifier else Modifier.border(1.dp, Farben.Linie, form)).clickable(role = Role.Button, onClick = onClick).padding(6.dp),
        verticalArrangement = Arrangement.Center, horizontalAlignment = Alignment.CenterHorizontally,
    ) {
        Icon(symbol, null, Modifier.size(20.dp), tint = farbe)
        Spacer(Modifier.height(6.dp))
        Text(text, style = Schrift.Mini, color = farbe, maxLines = 1, overflow = TextOverflow.Ellipsis)
    }
}

@Composable
fun RundKnopf(symbol: ImageVector, beschreibung: String, anzahl: Int = 0, onClick: () -> Unit) {
    Box {
        Box(
            Modifier.size(44.dp).clip(CircleShape).background(Farben.Weiss).border(1.dp, Farben.Linie, CircleShape).clickable(role = Role.Button, onClick = onClick),
            Alignment.Center,
        ) { Icon(symbol, beschreibung, Modifier.size(20.dp), tint = Farben.Tinte) }
        if (anzahl > 0) Zahl(anzahl, Modifier.align(Alignment.TopEnd).offset(3.dp, (-3).dp))
    }
}

/** Rotes Abzeichen mit Anzahl. */
@Composable
fun Zahl(anzahl: Int, modifier: Modifier = Modifier) = Box(modifier.background(Farben.Rot, RoundedCornerShape(8.dp)).padding(horizontal = 5.dp)) {
    Text(if (anzahl > 99) "99+" else "$anzahl", style = Schrift.Mini.copy(fontSize = 10.sp, lineHeight = 14.sp), color = Farben.Weiss)
}

@Composable
fun SymbolKnopf(symbol: ImageVector, beschreibung: String, farbe: Color = Farben.Tinte, onClick: () -> Unit) {
    Box(Modifier.size(48.dp).clip(CircleShape).clickable(role = Role.Button, onClick = onClick), Alignment.Center) {
        Icon(symbol, beschreibung, Modifier.size(20.dp), tint = farbe)
    }
}

@Composable
fun Chip(text: String, gewaehlt: Boolean, onClick: () -> Unit) {
    val form = RoundedCornerShape(20.dp)
    Box(
        Modifier.heightIn(min = 38.dp).clip(form).background(if (gewaehlt) Farben.Tinte else Farben.Weiss)
            .then(if (gewaehlt) Modifier else Modifier.border(1.dp, Farben.Linie, form))
            .selectable(gewaehlt, role = Role.Tab, onClick = onClick).padding(horizontal = 14.dp, vertical = 9.dp),
        Alignment.Center,
    ) { Text(text, style = Schrift.KleinFett, color = if (gewaehlt) Farben.Weiss else Farben.Tinte, maxLines = 1) }
}

@Composable
fun ChipLeiste(modifier: Modifier = Modifier, inhalt: @Composable RowScope.() -> Unit) {
    Row(modifier.fillMaxWidth().horizontalScroll(rememberScrollState()).padding(horizontal = 16.dp, vertical = 7.dp), Arrangement.spacedBy(8.dp), Alignment.CenterVertically, inhalt)
}

/** Große Überschrift eines Reiters, davor der Knopf für das Menü. */
@Composable
fun SeitenTitel(titel: String, vorzeile: String? = null, aktionen: @Composable RowScope.() -> Unit = {}) {
    Row(Modifier.fillMaxWidth().heightIn(min = 68.dp).padding(horizontal = 16.dp, vertical = 10.dp), Arrangement.spacedBy(6.dp), Alignment.CenterVertically) {
        LocalMenue.current?.let { Box(Modifier.offset(x = (-12).dp).width(36.dp)) { SymbolKnopf(Symbole.Menue, stringResource(R.string.menue), onClick = it) } }
        Column(Modifier.weight(1f)) {
            if (vorzeile != null) Text(vorzeile, style = Schrift.Klein, color = Farben.Text)
            Text(titel, Modifier.semantics { heading() }, style = Schrift.Titel)
        }
        aktionen()
    }
}

/** Leiste einer Unterseite mit Zurück-Pfeil. */
@Composable
fun Kopfleiste(titel: String, zurueck: (() -> Unit)?, unter: String? = null, aktionen: @Composable RowScope.() -> Unit = {}) {
    Row(Modifier.fillMaxWidth().height(60.dp).padding(horizontal = 4.dp), verticalAlignment = Alignment.CenterVertically) {
        if (zurueck != null) SymbolKnopf(Symbole.PfeilLinks, stringResource(R.string.zurueck), onClick = zurueck)
        Column(Modifier.weight(1f).padding(start = if (zurueck == null) 16.dp else 0.dp)) {
            Text(titel, Modifier.semantics { heading() }, style = Schrift.Abschnitt, maxLines = 1, overflow = TextOverflow.Ellipsis)
            if (unter != null) Text(unter, style = Schrift.Klein, color = Farben.Text, maxLines = 1, overflow = TextOverflow.Ellipsis)
        }
        aktionen()
    }
}

/** Feste Leiste am unteren Rand für die wichtigsten Knöpfe. */
@Composable
fun Fussleiste(oben: @Composable (() -> Unit)? = null, inhalt: @Composable RowScope.() -> Unit) {
    Column(Modifier.background(Farben.Weiss)) {
        Trennlinie()
        if (oben != null) Box(Modifier.padding(start = 16.dp, end = 8.dp)) { oben() }
        Row(Modifier.fillMaxWidth().padding(start = 16.dp, end = 16.dp, top = if (oben == null) 12.dp else 0.dp, bottom = 12.dp).windowInsetsPadding(WindowInsets.navigationBars), Arrangement.spacedBy(8.dp), content = inhalt)
    }
}

@Composable
fun Hinweis(text: String, modifier: Modifier = Modifier) =
    Text(text, modifier.fillMaxWidth().padding(24.dp), style = Schrift.Klein, color = Farben.Leise, textAlign = TextAlign.Center)

/** Lädt noch oder hat nicht geklappt, solange es keine Daten gibt. */
@Composable
fun Warten(fehler: Exception?, nochmal: () -> Unit) {
    val context = LocalContext.current
    Column(Modifier.fillMaxWidth().padding(horizontal = 32.dp, vertical = 64.dp), Arrangement.spacedBy(16.dp), Alignment.CenterHorizontally) {
        if (fehler == null) {
            val text = stringResource(R.string.laedt)
            CircularProgressIndicator(Modifier.size(28.dp).semantics { contentDescription = text }, color = Farben.Gold, strokeWidth = 2.5.dp)
        } else {
            Icon(Symbole.Achtung, null, Modifier.size(24.dp), tint = Farben.Leise)
            Text(context.fehlerText(fehler), style = Schrift.Lauf, color = Farben.Text, textAlign = TextAlign.Center)
            Knopf(stringResource(R.string.nochmal), Modifier.widthIn(min = 200.dp), dunkel = false, onClick = nochmal)
        }
    }
}

/** Es stehen ältere Daten da, das Auffrischen ging aber nicht. */
@Composable
fun FehlerZeile(fehler: Exception?) {
    if (fehler == null) return
    Text(
        LocalContext.current.fehlerText(fehler),
        Modifier.fillMaxWidth().background(Farben.ton("amber").second).padding(horizontal = 16.dp, vertical = 8.dp),
        style = Schrift.Klein, color = Farben.ton("amber").first,
    )
}

@Composable
fun Eingabe(
    wert: String, onWert: (String) -> Unit, platzhalter: String, modifier: Modifier = Modifier, symbol: ImageVector? = null,
    mehrzeilig: Boolean = false, suche: Boolean = false, maxLaenge: Int = 300, zahl: Boolean = false,
    einheit: String? = null, tastatur: KeyboardType = if (zahl) KeyboardType.Number else KeyboardType.Text, umformung: VisualTransformation = VisualTransformation.None,
) {
    val form = RoundedCornerShape(14.dp)
    val feldTastatur = LocalSoftwareKeyboardController.current
    BasicTextField(
        wert, { onWert(it.take(maxLaenge)) }, modifier.fillMaxWidth(), textStyle = Schrift.Lauf, cursorBrush = SolidColor(Farben.Gold),
        visualTransformation = umformung, singleLine = !mehrzeilig, minLines = if (mehrzeilig) 3 else 1,
        keyboardOptions = KeyboardOptions(
            keyboardType = tastatur,
            capitalization = if (suche) KeyboardCapitalization.None else KeyboardCapitalization.Sentences,
            imeAction = if (suche) ImeAction.Search else if (mehrzeilig) ImeAction.Default else ImeAction.Done,
        ),
        keyboardActions = KeyboardActions(onSearch = { feldTastatur?.hide() }, onDone = { feldTastatur?.hide() }),
        decorationBox = { feld ->
            Row(
                Modifier.background(Farben.Weiss, form).border(1.dp, if (suche) Farben.Linie else Farben.KnopfRand, form).heightIn(min = 48.dp).padding(horizontal = 14.dp, vertical = 12.dp),
                Arrangement.spacedBy(10.dp), if (mehrzeilig) Alignment.Top else Alignment.CenterVertically,
            ) {
                if (symbol != null) Icon(symbol, null, Modifier.size(18.dp), tint = Farben.Leise)
                Box(Modifier.weight(1f)) {
                    if (wert.isEmpty()) Text(platzhalter, style = Schrift.Lauf, color = Farben.Leise, maxLines = if (mehrzeilig) 3 else 1, overflow = TextOverflow.Ellipsis)
                    feld()
                }
                if (einheit != null) Text(einheit, style = Schrift.Lauf, color = Farben.Text)
            }
        },
    )
}

/** Sieht aus wie ein Eingabefeld, öffnet aber eine Auswahl. */
@Composable
fun AuswahlFeld(text: String, symbol: ImageVector, leer: Boolean = false, onClick: () -> Unit) {
    val form = RoundedCornerShape(14.dp)
    Row(
        Modifier.fillMaxWidth().clip(form).background(Farben.Weiss).border(1.dp, Farben.KnopfRand, form).clickable(role = Role.Button, onClick = onClick).heightIn(min = 48.dp).padding(horizontal = 14.dp),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Text(text, Modifier.weight(1f), style = Schrift.Lauf, color = if (leer) Farben.Leise else Farben.Tinte, maxLines = 1, overflow = TextOverflow.Ellipsis)
        Icon(symbol, null, Modifier.size(18.dp), tint = Farben.Text)
    }
}

@Composable
fun FeldTitel(text: String) = Text(text, Modifier.padding(top = 18.dp, bottom = 6.dp), style = Schrift.KleinFett, color = Farben.Text)

val Seitenrand = PaddingValues(horizontal = 16.dp)
