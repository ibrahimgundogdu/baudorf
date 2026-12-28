package de.baudorf.crm.ui

import androidx.activity.compose.BackHandler
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.layout.wrapContentHeight
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.itemsIndexed
import androidx.compose.foundation.lazy.rememberLazyListState
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.selection.toggleable
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.Switch
import androidx.compose.material3.SwitchDefaults
import androidx.compose.material3.Text
import androidx.compose.material3.pulltorefresh.PullToRefreshBox
import androidx.compose.material3.rememberModalBottomSheetState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.produceState
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.Saver
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.rotate
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.AnnotatedString
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.input.KeyboardCapitalization
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.input.OffsetMapping
import androidx.compose.ui.text.input.TransformedText
import androidx.compose.ui.text.input.VisualTransformation
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.navigation.NavHostController
import de.baudorf.crm.CrmApp
import de.baudorf.crm.R
import de.baudorf.crm.daten.Auswahl
import de.baudorf.crm.daten.Ort
import de.baudorf.crm.daten.Orte
import de.baudorf.crm.daten.Suchprofil
import de.baudorf.crm.daten.SuchprofilEingabe
import de.baudorf.crm.daten.SuchprofilFormular
import de.baudorf.crm.daten.Suchprofile
import de.baudorf.crm.daten.Treffer
import de.baudorf.crm.daten.Vorschau
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.delay
import kotlinx.serialization.Serializable
import kotlinx.serialization.json.Json

private data class SuchFilter(val tab: String = "alle", val q: String = "", val preis: Int? = null, val klasse: Int? = null)

// ---------------- Liste

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun SuchprofileSeite(app: CrmApp, nav: NavHostController, bearbeiten: Boolean) {
    val modell = listenModell<SuchFilter, Suchprofile, Suchprofil>("suchprofile", SuchFilter()) { f, seite -> app.api.suchprofile(f.tab, f.q, f.preis, f.klasse, seite).let { Blatt(it, it.zeilen, it.mehr) } }
    val f = modell.filter
    val kopf = modell.kopf
    val zeilen = remember(modell.zeilen) { modell.zeilen.distinctBy { it.id } }
    var blatt by remember { mutableStateOf(false) }
    Box(Modifier.fillMaxSize()) {
        Column(Modifier.fillMaxSize()) {
            SuchKopf(stringResource(R.string.suchprofile), stringResource(R.string.suche_suchprofile), f.q, f.preis != null || f.klasse != null, { nav.popBackStack() }, { blatt = true }) { modell.filtern(modell.filter.copy(q = it), warten = 300) }
            ChipLeiste {
                listOf("alle" to R.string.alle, "treffer" to R.string.mit_treffern, "ohne" to R.string.ohne_treffer, "pausiert" to R.string.pausiert)
                    .forEach { (wert, name) -> Chip(stringResource(name), f.tab == wert) { modell.filtern(f.copy(tab = wert)) } }
            }
            if (kopf != null && (f.preis != null || f.klasse != null)) FilterZeile(
                listOfNotNull(kopf.preise.find { it.id == f.preis }?.name, kopf.klassen.find { it.id == f.klasse }?.name).joinToString(", ")
            ) { modell.filtern(f.copy(preis = null, klasse = null)) }
            FehlerZeile(modell.fehler.takeIf { kopf != null })
            PullToRefreshBox(modell.laedt && kopf != null, modell::neuLaden, Modifier.fillMaxSize()) {
                val liste = rememberLazyListState()
                ObenBeiWechsel(f, liste)
                LazyColumn(Modifier.fillMaxSize(), liste, PaddingValues(start = 16.dp, end = 16.dp, top = 4.dp, bottom = 96.dp)) {
                    if (kopf == null) { item { Warten(modell.fehler, modell::neuLaden) }; return@LazyColumn }
                    if (zeilen.isEmpty() && !modell.laedt) item { Hinweis(stringResource(R.string.suchprofile_leer)) }
                    itemsIndexed(zeilen, { _, z -> z.id }) { i, z ->
                        // Ohne Schreibrecht führt die Zeile zum Kontakt, dort steht das Profil zum Lesen.
                        KartenTeil(i == 0, i == zeilen.lastIndex, { nav.navigate(if (bearbeiten) ZielSuchprofil(z.id) else ZielKontakt(z.kontaktId)) }) { ProfilZeile(z) }
                    }
                    if (modell.mehr) item { LaunchedEffect(modell.zeilen.size) { modell.nachladen() }; Hinweis("…") }
                }
            }
        }
        if (bearbeiten) PlusKnopf(stringResource(R.string.neues_suchprofil)) { nav.navigate(ZielSuchprofil()) }
    }
    if (blatt && kopf != null) ProfilFilter(app, f, kopf, { blatt = false }) { modell.filtern(it) }
}

@Composable
private fun ProfilZeile(z: Suchprofil) = Row(Modifier.fillMaxWidth().padding(end = 14.dp, top = 12.dp, bottom = 12.dp), Arrangement.spacedBy(12.dp)) {
    Avatar(z.initialen, 36.dp)
    Column(Modifier.weight(1f)) {
        Text(z.name, style = Schrift.Zeile, maxLines = 1, overflow = TextOverflow.Ellipsis)
        Text(z.lage, Modifier.padding(top = 1.dp), style = Schrift.Klein, color = Farben.Text, maxLines = 1, overflow = TextOverflow.Ellipsis)
        if (z.info != null) Text(z.info, Modifier.padding(top = 1.dp), style = Schrift.Klein, color = Farben.Text, maxLines = 2, overflow = TextOverflow.Ellipsis)
    }
    Schild(z.marke)
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun ProfilFilter(app: CrmApp, start: SuchFilter, kopf: Suchprofile, schliessen: () -> Unit, uebernehmen: (SuchFilter) -> Unit) {
    var f by remember { mutableStateOf(start) }
    val anzahl by produceState<Int?>(if (f == start) kopf.gesamt else null, f) {
        if (f == start) { value = kopf.gesamt; return@produceState }
        value = null
        delay(250)
        value = try { app.api.suchprofile(f.tab, f.q, f.preis, f.klasse).gesamt } catch (e: CancellationException) { throw e } catch (_: Exception) { null }
    }
    ModalBottomSheet(schliessen, sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true), containerColor = Farben.Weiss) {
        Column(Modifier.navigationBarsPadding().padding(start = 16.dp, end = 16.dp, bottom = 16.dp)) {
            BlattKopf(stringResource(R.string.filtern), stringResource(R.string.gilt_liste), f.preis != null || f.klasse != null) { f = f.copy(preis = null, klasse = null) }
            Column(Modifier.weight(1f, fill = false).verticalScroll(rememberScrollState())) {
                @Composable
                fun Gruppe(titel: Int, werte: List<Auswahl>, gewaehlt: Int?, waehlen: (Int?) -> Unit) {
                    FeldTitel(stringResource(titel))
                    Auswahlen {
                        Chip(stringResource(R.string.alle), gewaehlt == null) { waehlen(null) }
                        werte.forEach { w -> Chip(w.name, gewaehlt == w.id) { waehlen(w.id) } }
                    }
                }
                Gruppe(R.string.kaufpreis, kopf.preise, f.preis) { f = f.copy(preis = it) }
                Gruppe(R.string.assetklasse, kopf.klassen, f.klasse) { f = f.copy(klasse = it) }
            }
            Knopf(anzahl?.let { pluralStringResource(R.plurals.suchprofile_anzeigen, it, it) } ?: stringResource(R.string.anzeigen), Modifier.fillMaxWidth().padding(top = 16.dp)) { uebernehmen(f); schliessen() }
        }
    }
}

// ---------------- Formular

/** Der Name gehört zum gewählten Kontakt und dient nur der Anzeige. */
@Serializable
private data class ProfilEntwurf(val e: SuchprofilEingabe, val kontakt: String? = null)

private val ProfilSpeicher = Saver<ProfilEntwurf?, String>({ it?.let { w -> Json.encodeToString(w) } ?: "" }, { if (it.isEmpty()) null else Json.decodeFromString<ProfilEntwurf>(it) })

@Composable
fun SuchprofilSeite(app: CrmApp, nav: NavHostController, id: Int?) {
    val modell = ladeModell("suchprofil") { app.api.suchprofil(id) }
    val v = modell.daten
    var entwurf by rememberSaveable(stateSaver = ProfilSpeicher) { mutableStateOf<ProfilEntwurf?>(null) }
    LaunchedEffect(v) { if (v != null && entwurf == null) entwurf = ProfilEntwurf(v.eingabe, v.kontaktName) }
    val stand = entwurf
    val titel = stringResource(if (id == null) R.string.neues_suchprofil else R.string.suchprofil)
    if (v == null || stand == null) {
        Column(Modifier.fillMaxSize()) {
            Kopfleiste(titel, { nav.popBackStack() })
            Warten(modell.fehler, modell::neuLaden)
        }
        return
    }
    val e = stand.e
    val setzen: (SuchprofilEingabe) -> Unit = { entwurf = stand.copy(e = it) }
    val context = LocalContext.current
    var seite by rememberSaveable { mutableStateOf("") } // "", "orte" oder "treffer"
    var vorschau by remember { mutableStateOf<Vorschau?>(null) }
    var fehler by remember { mutableStateOf<Exception?>(null) }
    var versuch by remember { mutableStateOf(0) }
    // Bezeichnung und Notiz ändern am Vergleich nichts.
    LaunchedEffect(e.copy(bezeichnung = null, notiz = null), versuch) {
        if (vorschau != null) delay(500)
        try {
            vorschau = app.api.suchprofilVorschau(e)
            fehler = null
        } catch (x: CancellationException) {
            throw x
        } catch (x: Exception) {
            vorschau = null
            fehler = x
        }
    }
    BackHandler(seite != "") { seite = "" }
    val rollen = rememberScrollState()
    when (seite) {
        "orte" -> OrtSeite(app, e.orte, vorschau?.unbekannt.orEmpty(), { seite = "" }) { setzen(e.copy(orte = it)) }
        "treffer" -> TrefferSeite(nav, stand, vorschau, fehler, { versuch++ }) { seite = "" }
        else -> {
            var menue by remember { mutableStateOf(false) }
            var frage by remember { mutableStateOf(false) }
            Formular(
                app, nav, titel, e.kontaktId != null, stringResource(R.string.suchprofil_gespeichert), { app.api.suchprofilSpeichern(e) }, rollen,
                aktionen = {
                    if (id == null) SymbolKnopf(Symbole.Kreuz, stringResource(R.string.schliessen)) { nav.popBackStack() }
                    else Box {
                        SymbolKnopf(Symbole.Mehr, stringResource(R.string.weitere)) { menue = true }
                        DropdownMenu(menue, { menue = false }, containerColor = Farben.Weiss) {
                            DropdownMenuItem({ Text(stringResource(if (e.aktiv) R.string.pausieren else R.string.fortsetzen), style = Schrift.Lauf) }, { menue = false; setzen(e.copy(aktiv = !e.aktiv)) })
                            if (v.loeschbar) DropdownMenuItem({ Text(stringResource(R.string.loeschen), style = Schrift.Lauf, color = Farben.Rot) }, { menue = false; frage = true })
                        }
                    }
                },
                oben = {
                    Row(Modifier.fillMaxWidth().semantics { liveRegion = LiveRegionMode.Polite }, Arrangement.spacedBy(8.dp), Alignment.CenterVertically) {
                        val gut = vorschau?.gut == true
                        Icon(if (gut) Symbole.Haken else Symbole.Suche, null, Modifier.size(18.dp), tint = if (gut) Farben.Gruen else Farben.Leise)
                        Text(fehler?.let { context.fehlerText(it) } ?: vorschau?.kurz ?: "…", Modifier.weight(1f).padding(vertical = 10.dp), style = Schrift.Zeile, maxLines = 2)
                        if (fehler != null || vorschau?.run { passend.isNotEmpty() || daneben.isNotEmpty() } == true) Text(stringResource(R.string.ansehen), Modifier.clip(RoundedCornerShape(8.dp)).clickable(role = Role.Button) { seite = "treffer" }.padding(horizontal = 8.dp, vertical = 10.dp), style = Schrift.Zeile, color = Farben.Gold)
                    }
                },
            ) { ProfilFelder(app, v, stand, vorschau?.unbekannt.orEmpty(), setzen, { entwurf = it }) { seite = "orte" } }
            if (frage && id != null) LoeschenDialog(stringResource(R.string.suchprofil_loeschen_frage), { frage = false }, nav) { app.api.suchprofilLoeschen(id) }
        }
    }
}

@Composable
private fun ProfilFelder(app: CrmApp, v: SuchprofilFormular, stand: ProfilEntwurf, unbekannt: List<String>, setzen: (SuchprofilEingabe) -> Unit, aendern: (ProfilEntwurf) -> Unit, orte: () -> Unit) {
    val e = stand.e
    var dialog by rememberSaveable { mutableStateOf("") }
    var mehr by rememberSaveable {
        mutableStateOf(!v.eingabe.aktiv || listOf(e.flaecheVon, e.flaecheBis, e.faktorVon, e.notiz).any { it != null } || e.objektartIds.isNotEmpty() || v.strategien.any { it.id in e.merkmalIds })
    }
    if (!e.aktiv) Text(
        stringResource(R.string.pausiert_text), Modifier.fillMaxWidth().padding(top = 6.dp).background(Farben.ton("amber").second, RoundedCornerShape(12.dp)).padding(12.dp),
        style = Schrift.Klein, color = Farben.ton("amber").first,
    )
    FeldTitel(stringResource(R.string.kontakt))
    AuswahlFeld(stand.kontakt ?: stringResource(R.string.kontakt_waehlen), Symbole.Person, stand.kontakt == null) { dialog = "kontakt" }
    FeldTitel(stringResource(R.string.kauf_oder_miete))
    Auswahlen {
        listOf("Kauf" to R.string.kauf, "Miete" to R.string.miete, null to R.string.beides).forEach { (wert, name) -> Chip(stringResource(name), e.vermarktungsart == wert) { setzen(e.copy(vermarktungsart = wert)) } }
    }
    FeldTitel(stringResource(R.string.orte_regionen))
    WortFeld(e.orte, unbekannt, stringResource(R.string.ort_punkte), { setzen(e.copy(orte = e.orte - it)) }, orte)
    if (e.orte.any { it in unbekannt }) Text(stringResource(R.string.ort_unbekannt), Modifier.padding(start = 4.dp, top = 6.dp), style = Schrift.Klein, color = Farben.ton("amber").first)
    FeldTitel(stringResource(R.string.umkreis))
    var eigener by rememberSaveable { mutableStateOf(e.umkreis != null && e.umkreis !in v.umkreise) }
    Auswahlen {
        Chip(stringResource(R.string.nur_ort), e.umkreis == null && !eigener) { eigener = false; setzen(e.copy(umkreis = null)) }
        v.umkreise.forEach { km -> Chip("$km km", e.umkreis == km && !eigener) { eigener = false; setzen(e.copy(umkreis = km)) } }
        Chip(stringResource(R.string.eigener), eigener) { eigener = true }
    }
    if (eigener) Box(Modifier.padding(top = 10.dp)) { ZahlFeld(e.umkreis?.toString(), { setzen(e.copy(umkreis = it?.filter(Char::isDigit)?.take(4)?.toIntOrNull())) }, "km") }
    Paar(R.string.kaufpreis_von, R.string.kaufpreis_bis, e.kaufpreisVon, e.kaufpreisBis, "€", { setzen(e.copy(kaufpreisVon = it)) }) { setzen(e.copy(kaufpreisBis = it)) }
    FeldTitel(stringResource(R.string.faktor_bis))
    ZahlFeld(e.faktorBis, { setzen(e.copy(faktorBis = it)) }, null)

    @Composable
    fun Merkmale(titel: Int, wahl: String, werte: List<Auswahl>, gewaehlt: List<Int>, neu: (List<Int>) -> Unit) {
        FeldTitel(stringResource(titel))
        val namen = werte.filter { it.id in gewaehlt }
        WortFeld(namen.map { it.name }, emptyList(), stringResource(R.string.hinzufuegen), { name -> neu(gewaehlt - namen.first { it.name == name }.id) }) { dialog = wahl }
        if (dialog == wahl) MehrfachBlatt(stringResource(titel), werte, gewaehlt, { dialog = "" }, neu)
    }
    Merkmale(R.string.assetklasse, "klassen", v.klassen, e.merkmalIds) { setzen(e.copy(merkmalIds = it)) }

    Karte(Modifier.padding(top = 18.dp), { mehr = !mehr }) {
        Row(Modifier.fillMaxWidth().padding(horizontal = 16.dp, vertical = 14.dp), verticalAlignment = Alignment.CenterVertically) {
            Text(stringResource(R.string.weitere_angaben), Modifier.weight(1f), style = Schrift.Zeile)
            Icon(Symbole.Winkel, stringResource(if (mehr) R.string.zuklappen else R.string.aufklappen), Modifier.size(18.dp).rotate(if (mehr) -90f else 90f), tint = Farben.Text)
        }
    }
    if (mehr) {
        FeldTitel(stringResource(R.string.faktor_von))
        ZahlFeld(e.faktorVon, { setzen(e.copy(faktorVon = it)) }, null)
        Paar(R.string.flaeche_von, R.string.flaeche_bis, e.flaecheVon, e.flaecheBis, "m²", { setzen(e.copy(flaecheVon = it)) }) { setzen(e.copy(flaecheBis = it)) }
        Merkmale(R.string.objektart, "objektarten", v.objektarten, e.objektartIds) { setzen(e.copy(objektartIds = it)) }
        if (v.strategien.isNotEmpty()) Merkmale(R.string.strategie, "strategien", v.strategien, e.merkmalIds) { setzen(e.copy(merkmalIds = it)) }
        FeldTitel(stringResource(R.string.bezeichnung))
        Eingabe(e.bezeichnung.orEmpty(), { setzen(e.copy(bezeichnung = it)) }, stringResource(R.string.bezeichnung_text), maxLaenge = 200)
        FeldTitel(stringResource(R.string.notiz))
        Eingabe(e.notiz.orEmpty(), { setzen(e.copy(notiz = it)) }, stringResource(R.string.notiz), mehrzeilig = true, maxLaenge = 4000)
        Row(
            Modifier.fillMaxWidth().padding(top = 18.dp).clip(RoundedCornerShape(16.dp)).background(Farben.Weiss).border(1.dp, Farben.Linie, RoundedCornerShape(16.dp))
                .toggleable(e.aktiv, role = Role.Switch) { setzen(e.copy(aktiv = it)) }.padding(horizontal = 16.dp, vertical = 10.dp),
            Arrangement.spacedBy(12.dp), Alignment.CenterVertically,
        ) {
            Column(Modifier.weight(1f)) {
                Text(stringResource(R.string.aktiv), style = Schrift.Zeile)
                Text(stringResource(R.string.aktiv_text), style = Schrift.Klein, color = Farben.Text)
            }
            Switch(e.aktiv, null, colors = SwitchDefaults.colors(checkedTrackColor = Farben.Tinte, uncheckedTrackColor = Farben.Segment, uncheckedThumbColor = Farben.Leise, uncheckedBorderColor = Farben.KnopfRand))
        }
    }
    if (v.angelegt != null) Text(v.angelegt, Modifier.padding(start = 4.dp, top = 18.dp), style = Schrift.Klein, color = Farben.Leise)
    if (dialog == "kontakt") BezugBlatt(app, stringResource(R.string.kontakt_waehlen), true, false, { dialog = "" }) { aendern(stand.copy(e = e.copy(kontaktId = it.kontaktId), kontakt = it.name)) }
}

@Composable
private fun Paar(titelVon: Int, titelBis: Int, von: String?, bis: String?, einheit: String, setzeVon: (String?) -> Unit, setzeBis: (String?) -> Unit) = Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
    Column(Modifier.weight(1f)) { FeldTitel(stringResource(titelVon)); ZahlFeld(von, setzeVon, einheit) }
    Column(Modifier.weight(1f)) { FeldTitel(stringResource(titelBis)); ZahlFeld(bis, setzeBis, einheit) }
}

/** Ziffern mit höchstens einem Komma. Mit Einheit gibt es Tausenderpunkte, beim Faktor ist auch der Punkt ein Komma. */
@Composable
private fun ZahlFeld(wert: String?, setzen: (String?) -> Unit, einheit: String?) = Eingabe(
    wert.orEmpty(),
    { roh ->
        val t = (if (einheit == null) roh.replace('.', ',') else roh).filter { it in '0'..'9' || it == ',' }
        val ganz = t.substringBefore(',').take(if (einheit == null) 3 else 10)
        setzen((if (',' in t && ganz != "") ganz + "," + t.substringAfter(',').filter(Char::isDigit).take(2) else ganz).ifEmpty { null })
    },
    "", einheit = einheit, tastatur = KeyboardType.Decimal, umformung = if (einheit == null) VisualTransformation.None else Tausender, maxLaenge = 40,
)

/** Zeigt 2000000 als 2.000.000, der Wert selbst bleibt ohne Punkte. */
private object Tausender : VisualTransformation {
    override fun filter(text: AnnotatedString): TransformedText {
        val ganz = text.text.substringBefore(',').length
        fun punkte(bis: Int) = (1 until ganz).count { it < bis && (ganz - it) % 3 == 0 }
        val neu = buildString { text.text.forEachIndexed { i, z -> if (i in 1 until ganz && (ganz - i) % 3 == 0) append('.'); append(z) } }
        return TransformedText(AnnotatedString(neu), object : OffsetMapping {
            override fun originalToTransformed(offset: Int) = offset + punkte(offset)
            override fun transformedToOriginal(offset: Int) = (0..text.length).first { it == text.length || originalToTransformed(it) >= offset }
        })
    }
}

/** Gewählte Wörter mit Kreuz, ein Tipp daneben öffnet die Auswahl. */
@Composable
private fun WortFeld(worte: List<String>, unbekannt: List<String>, platzhalter: String, entfernen: (String) -> Unit, oeffnen: () -> Unit) {
    val form = RoundedCornerShape(14.dp)
    FlowRow(
        Modifier.fillMaxWidth().clip(form).background(Farben.Weiss).border(1.dp, Farben.KnopfRand, form).clickable(role = Role.Button, onClick = oeffnen).heightIn(min = 48.dp).padding(horizontal = 12.dp, vertical = 7.dp),
        Arrangement.spacedBy(6.dp), Arrangement.spacedBy(6.dp), Alignment.CenterVertically,
    ) {
        worte.forEach { w -> Wort(w, w in unbekannt) { entfernen(w) } }
        Text(platzhalter, Modifier.padding(horizontal = 2.dp).heightIn(min = 34.dp).wrapContentHeight(), style = Schrift.Lauf, color = Farben.Leise)
    }
}

@Composable
private fun Wort(text: String, warnen: Boolean, entfernen: () -> Unit) {
    val (schrift, flaeche) = if (warnen) Farben.ton("amber") else Farben.Tinte to Farben.Segment
    Row(Modifier.clip(RoundedCornerShape(8.dp)).background(flaeche), verticalAlignment = Alignment.CenterVertically) {
        Text(text, Modifier.weight(1f, fill = false).padding(start = 10.dp), style = Schrift.KleinFett, color = schrift, maxLines = 1, overflow = TextOverflow.Ellipsis)
        Box(Modifier.size(34.dp).clickable(role = Role.Button, onClick = entfernen), Alignment.Center) { Icon(Symbole.Kreuz, "$text: ${stringResource(R.string.entfernen)}", Modifier.size(13.dp), tint = Farben.Text) }
    }
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun MehrfachBlatt(titel: String, werte: List<Auswahl>, gewaehlt: List<Int>, schliessen: () -> Unit, aendern: (List<Int>) -> Unit) {
    ModalBottomSheet(schliessen, sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true), containerColor = Farben.Weiss) {
        Column(Modifier.navigationBarsPadding().padding(start = 16.dp, end = 16.dp, bottom = 16.dp)) {
            Text(titel, Modifier.padding(bottom = 6.dp), style = Schrift.Name)
            Column(Modifier.weight(1f, fill = false).verticalScroll(rememberScrollState())) {
                werte.forEach { w ->
                    val an = w.id in gewaehlt
                    Row(Modifier.fillMaxWidth().toggleable(an, role = Role.Checkbox) { aendern(if (it) gewaehlt + w.id else gewaehlt - w.id) }.heightIn(min = 52.dp).padding(vertical = 8.dp), verticalAlignment = Alignment.CenterVertically) {
                        Text(w.name, Modifier.weight(1f), style = if (an) Schrift.Zeile else Schrift.Lauf)
                        Kaestchen(an)
                    }
                    Trennlinie()
                }
            }
            Knopf(stringResource(R.string.fertig), Modifier.fillMaxWidth().padding(top = 16.dp), onClick = schliessen)
        }
    }
}

// ---------------- Ort oder Region

@Composable
private fun OrtSeite(app: CrmApp, orte: List<String>, unbekannt: List<String>, zurueck: () -> Unit, setzen: (List<String>) -> Unit) {
    var q by rememberSaveable { mutableStateOf("") }
    var fehler by remember { mutableStateOf<Exception?>(null) }
    val liste by produceState<Orte?>(null, q) {
        if (value != null) delay(200)
        try {
            value = app.api.orte(q.trim())
            fehler = null
        } catch (e: CancellationException) {
            throw e
        } catch (e: Exception) {
            fehler = e
        }
    }
    fun dazu(o: Ort) { if (o.name !in orte) setzen(orte + o.name); q = "" }
    fun frei(o: List<Ort>) = o.filter { it.name !in orte }
    Column(Modifier.fillMaxSize().imePadding()) {
        Kopfleiste(stringResource(R.string.ort_oder_region), zurueck) { SymbolKnopf(Symbole.Kreuz, stringResource(R.string.schliessen), onClick = zurueck) }
        Column(Modifier.weight(1f).verticalScroll(rememberScrollState()).navigationBarsPadding().padding(start = 16.dp, end = 16.dp, bottom = 24.dp)) {
            val form = RoundedCornerShape(14.dp)
            FlowRow(
                Modifier.fillMaxWidth().background(Farben.Weiss, form).border(1.dp, Farben.KnopfRand, form).heightIn(min = 48.dp).padding(horizontal = 12.dp, vertical = 7.dp),
                Arrangement.spacedBy(6.dp), Arrangement.spacedBy(6.dp), Alignment.CenterVertically,
            ) {
                orte.forEach { o -> Wort(o, o in unbekannt) { setzen(orte - o) } }
                BasicTextField(
                    // Das Komma trennt Orte, im Namen kommt es nicht vor.
                    q, { q = it.replace(",", "").take(100) }, mitFokus().weight(1f).widthIn(min = 140.dp).padding(horizontal = 2.dp).heightIn(min = 34.dp).wrapContentHeight(), textStyle = Schrift.Lauf, cursorBrush = SolidColor(Farben.Gold), singleLine = true,
                    keyboardOptions = KeyboardOptions(capitalization = KeyboardCapitalization.Words, imeAction = ImeAction.Done),
                    keyboardActions = KeyboardActions(onDone = { liste?.treffer?.let(::frei)?.firstOrNull()?.takeIf { q.isNotBlank() }?.let(::dazu) }),
                    decorationBox = { feld -> Box { if (q.isEmpty()) Text(stringResource(R.string.ort_eingeben), style = Schrift.Lauf, color = Farben.Leise, maxLines = 1); feld() } },
                )
            }
            FehlerZeile(fehler)
            val treffer = frei(liste?.treffer.orEmpty())
            if (treffer.isNotEmpty()) OrtKarte(treffer, Modifier.padding(top = 16.dp), ::dazu)
            else if (q.trim().length >= 2 && liste != null && fehler == null) Hinweis(stringResource(R.string.nichts_gefunden))
            val regionen = frei(liste?.regionen.orEmpty()).filter { r -> treffer.none { it.name == r.name } }
            if (regionen.isNotEmpty()) {
                GruppenTitel(stringResource(R.string.regionen))
                OrtKarte(regionen, Modifier, ::dazu)
            }
        }
    }
}

@Composable
private fun OrtKarte(orte: List<Ort>, modifier: Modifier, waehlen: (Ort) -> Unit) = Karte(modifier) {
    orte.forEachIndexed { i, o ->
        if (i > 0) Trennlinie()
        Row(Modifier.fillMaxWidth().clickable { waehlen(o) }.heightIn(min = 52.dp).padding(horizontal = 16.dp, vertical = 10.dp), Arrangement.spacedBy(12.dp), Alignment.CenterVertically) {
            Text(o.name, Modifier.weight(1f), style = Schrift.Lauf)
            Text(o.zusatz, style = Schrift.Klein, color = Farben.Leise)
        }
    }
}

// ---------------- Passende Objekte

@Composable
private fun TrefferSeite(nav: NavHostController, stand: ProfilEntwurf, vorschau: Vorschau?, fehler: Exception?, nochmal: () -> Unit, zurueck: () -> Unit) = Column(Modifier.fillMaxSize()) {
    Kopfleiste(vorschau?.titel ?: stringResource(R.string.passende_objekte), zurueck)
    if (vorschau == null) { Warten(fehler, nochmal); return@Column }
    Column(Modifier.weight(1f).verticalScroll(rememberScrollState()).navigationBarsPadding().padding(start = 16.dp, end = 16.dp, bottom = 24.dp)) {
        val oben = (listOfNotNull(stand.kontakt) + stand.e.orte + listOfNotNull(stand.e.umkreis?.takeIf { stand.e.orte.isNotEmpty() }?.let { "$it km" })).joinToString(", ")
        if (oben != "") GruppenTitel(oben)
        if (vorschau.passend.isNotEmpty()) TrefferKarte(vorschau.passend, nav)
        if (vorschau.hinweis != null) Hinweis(vorschau.hinweis)
        if (vorschau.daneben.isNotEmpty()) {
            GruppenTitel(stringResource(R.string.knapp_daneben))
            TrefferKarte(vorschau.daneben, nav)
            Text(stringResource(R.string.knapp_text), Modifier.padding(start = 4.dp, top = 10.dp), style = Schrift.Klein, color = Farben.Leise)
        }
    }
}

@Composable
private fun TrefferKarte(zeilen: List<Treffer>, nav: NavHostController) = Karte {
    zeilen.forEachIndexed { i, t ->
        if (i > 0) Trennlinie()
        val farbe = if (t.passt) Farben.Gruen else Farben.ton("amber").first
        Row(Modifier.fillMaxWidth().clickable { nav.navigate(ZielObjekt(t.objektId)) }.padding(horizontal = 14.dp, vertical = 12.dp), Arrangement.spacedBy(10.dp)) {
            Column(Modifier.weight(1f)) {
                Text(t.name, style = Schrift.Zeile)
                Text(t.info, Modifier.padding(top = 1.dp), style = Schrift.Klein, color = Farben.Text)
                Row(Modifier.padding(top = 3.dp), Arrangement.spacedBy(6.dp)) {
                    Icon(if (t.passt) Symbole.Haken else Symbole.Kreuz, null, Modifier.padding(top = 2.dp).size(14.dp), tint = farbe)
                    Text(t.grund, style = Schrift.Klein, color = farbe)
                }
            }
            Schild(t.marke)
        }
    }
}
