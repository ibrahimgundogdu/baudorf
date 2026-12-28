package de.baudorf.crm.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.consumeWindowInsets
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.navigationBars
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.offset
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.statusBars
import androidx.compose.foundation.layout.windowInsetsPadding
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.selection.selectableGroup
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.DrawerValue
import androidx.compose.material3.Icon
import androidx.compose.material3.ModalNavigationDrawer
import androidx.compose.material3.Scaffold
import androidx.compose.material3.Snackbar
import androidx.compose.material3.SnackbarDuration
import androidx.compose.material3.SnackbarHost
import androidx.compose.material3.SnackbarHostState
import androidx.compose.material3.SnackbarResult
import androidx.compose.material3.Text
import androidx.compose.material3.rememberDrawerState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import androidx.navigation.NavDestination
import androidx.navigation.NavDestination.Companion.hasRoute
import androidx.navigation.NavDestination.Companion.hierarchy
import androidx.navigation.NavGraph.Companion.findStartDestination
import androidx.navigation.NavHostController
import androidx.navigation.compose.NavHost
import androidx.navigation.compose.composable
import androidx.navigation.compose.currentBackStackEntryAsState
import androidx.navigation.compose.rememberNavController
import androidx.navigation.toRoute
import de.baudorf.crm.CrmApp
import de.baudorf.crm.R
import de.baudorf.crm.daten.GelesenEingabe
import de.baudorf.crm.daten.Ich
import de.baudorf.crm.hinweise.Hinweise
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.launch
import kotlinx.serialization.Serializable

@Serializable data object ZielHeute
@Serializable data object ZielEingang
@Serializable data object ZielKontakte
@Serializable data object ZielObjekte
@Serializable data object ZielMehr
@Serializable data object ZielAufgaben
@Serializable data class ZielAnfrage(val id: Int)
@Serializable data class ZielKontakt(val id: Int)
@Serializable data class ZielObjekt(val id: Int)
@Serializable data class ZielGalerie(val objektId: Int, val foto: Int)
@Serializable data class ZielAufgabeNeu(val kontaktId: Int? = null, val objektId: Int? = null, val bezug: String? = null, val datum: String? = null)
@Serializable data class ZielEintragNeu(val anruf: Boolean, val kontaktId: Int? = null, val objektId: Int? = null, val bezug: String? = null, val id: Int? = null)
@Serializable data object ZielKalender
@Serializable data object ZielAktivitaeten
@Serializable data class ZielEintrag(val id: String)
@Serializable data object ZielSuchprofile
@Serializable data object ZielHinweise

// Besuche und Berichte von Property Care
@Serializable data object ZielBesuche
@Serializable data class ZielBesuch(val besuchId: Int? = null, val objektId: Int? = null)
@Serializable data class ZielBericht(val id: Int)
@Serializable data class ZielFotos(val id: Int)
@Serializable data class ZielAufnahme(val bericht: Int, val clientId: String)
@Serializable data class ZielKamera(val bericht: Int, val raum: String? = null, val punktId: Int? = null)
@Serializable data class ZielPunkte(val id: Int)
@Serializable data class ZielZaehler(val id: Int)
@Serializable data class ZielKundenhinweise(val id: Int)
@Serializable data class ZielKundenhinweis(val bericht: Int, val clientId: String? = null, val punktId: Int? = null)
@Serializable data class ZielZusammenfassung(val id: Int)
@Serializable data class ZielVorschau(val id: Int)
/** @param daten Antwort des CRM als JSON. @param wartet es fehlen noch Aufnahmen */
@Serializable data class ZielFertig(val bericht: Int, val daten: String, val wartet: Boolean)
@Serializable data object ZielWarteschlange

/** Einstellungen dazu. */
@Serializable data object ZielBenachrichtigungen
@Serializable data class ZielSuchprofil(val id: Int? = null)
@Serializable data class ZielTermin(val id: Int)

/** Mit id bearbeiten, ohne neu anlegen. */
@Serializable data class ZielTerminForm(val id: Int? = null, val datum: String? = null)

private class Reiter(val ziel: Any, val text: Int, val symbol: ImageVector)

private val Reiterleiste = listOf(
    Reiter(ZielHeute, R.string.heute, Symbole.Haus),
    Reiter(ZielEingang, R.string.eingang, Symbole.Post),
    Reiter(ZielKontakte, R.string.kontakte, Symbole.Personen),
    Reiter(ZielObjekte, R.string.objekte, Symbole.Gebaeude),
    Reiter(ZielMehr, R.string.mehr, Symbole.Mehr),
)

/** Listen ohne eigenen Reiter, die Leiste unten bleibt trotzdem stehen. */
private val Listen = listOf(ZielKalender, ZielAktivitaeten, ZielSuchprofile, ZielHinweise)

/** Alles hinter Anmeldung und Sperre. */
@Composable
fun Hauptteil(app: CrmApp) {
    val nav = rememberNavController()
    val scope = rememberCoroutineScope()
    val leiste = remember { SnackbarHostState() }
    val rueckgaengig = stringResource(R.string.rueckgaengig)
    val oeffnen by app.oeffnen.collectAsStateWithLifecycle()
    val neu by app.neu.collectAsStateWithLifecycle()
    var ich by remember { mutableStateOf<Ich?>(null) }
    val hier = nav.currentBackStackEntryAsState().value?.destination
    // Beim Start ohne Netz fehlt die Antwort noch: dann beim nächsten Seitenwechsel wieder versuchen.
    LaunchedEffect(hier?.id) {
        if (ich == null) try {
            ich = app.api.ich().also { app.neu.value = it.neu; app.ungelesen.value = it.ungelesen }
            app.geraetMelden()
        } catch (e: CancellationException) {
            throw e
        } catch (_: Exception) {
            // Ohne Netz zeigt jede Seite ihren eigenen Hinweis.
        }
    }
    val meldung: (String, (() -> Unit)?) -> Unit = remember(rueckgaengig) {
        { text, zurueck ->
            scope.launch {
                leiste.currentSnackbarData?.dismiss()
                if (leiste.showSnackbar(text, if (zurueck != null) rueckgaengig else null, duration = SnackbarDuration.Short) == SnackbarResult.ActionPerformed) zurueck?.invoke()
            }
        }
    }
    val liste = hier != null && Listen.any { hier.hasRoute(it::class) }
    val mitLeiste = hier == null || liste || Reiterleiste.any { hier.hasRoute(it.ziel::class) }

    // Kalender, Aktivitäten, Suchprofile und Benachrichtigungen gehören zu dem Reiter, aus dem sie geöffnet wurden. Dessen Knopf führt dorthin zurück.
    val reiter = if (liste) nav.previousBackStackEntry?.destination else hier
    val wechseln: (Any) -> Unit = { ziel -> if (!liste || reiter?.hasRoute(ziel::class) != true || !nav.popBackStack(ziel, false)) nav.reiter(ziel) }

    val menue = rememberDrawerState(DrawerValue.Closed)
    val menueAuf = remember<() -> Unit> { { scope.launch { menue.open() } } }
    // Wischen vom Rand gehört Android (zurück), das Menü öffnet nur der Knopf.
    CompositionLocalProvider(LocalMeldung provides meldung, LocalMenue provides menueAuf) { ModalNavigationDrawer(
        { Seitenmenue(app, nav, ich, menue, wechseln) { scope.launch { menue.close() } } }, drawerState = menue, gesturesEnabled = menue.isOpen,
    ) {
        VersionBlatt(app)
        Scaffold(
            containerColor = Farben.Grund, contentWindowInsets = WindowInsets.statusBars,
            snackbarHost = {
                // Auf Unterseiten über der Fußleiste, damit die Meldung keine Knöpfe verdeckt.
                SnackbarHost(leiste, if (mitLeiste) Modifier else Modifier.navigationBarsPadding().padding(bottom = 76.dp)) {
                    Snackbar(it, containerColor = Farben.Tinte, contentColor = Farben.Weiss, actionColor = Farben.GoldFlaeche, shape = RoundedCornerShape(14.dp))
                }
            },
            bottomBar = { if (mitLeiste) Navigation(reiter, neu, wechseln) },
        ) { rand ->
            NavHost(nav, ZielHeute, Modifier.fillMaxSize().padding(rand).consumeWindowInsets(rand)) {
                composable<ZielHeute> { HeuteSeite(app, nav) }
                composable<ZielEingang> { EingangSeite(app, nav, ich?.bearbeiten == true) }
                composable<ZielKontakte> { KontakteSeite(app, nav) }
                composable<ZielObjekte> { ObjekteSeite(app, nav) }
                composable<ZielMehr> { MehrSeite(app, nav, ich) }
                composable<ZielAufgaben> { AufgabenSeite(app, nav) }
                composable<ZielKalender> { KalenderSeite(app, nav) }
                composable<ZielAktivitaeten> { AktivitaetenSeite(app, nav) }
                composable<ZielEintrag> { EintragSeite(app, nav, it.toRoute<ZielEintrag>().id) }
                composable<ZielHinweise> { HinweislisteSeite(app, nav) }
                composable<ZielBenachrichtigungen> { BenachrichtigungenSeite(app, nav) }
                composable<ZielSuchprofile> { SuchprofileSeite(app, nav, ich?.bearbeiten == true) }
                composable<ZielSuchprofil> { SuchprofilSeite(app, nav, it.toRoute<ZielSuchprofil>().id) }
                composable<ZielTermin> { TerminSeite(app, nav, it.toRoute<ZielTermin>().id) }
                composable<ZielTerminForm> { TerminFormSeite(app, nav, it.toRoute()) }
                composable<ZielAnfrage> { AnfrageSeite(app, nav, it.toRoute<ZielAnfrage>().id, ich?.bearbeiten == true) }
                composable<ZielKontakt> { KontaktSeite(app, nav, it.toRoute<ZielKontakt>().id) }
                composable<ZielGalerie> { GalerieSeite(app, nav, it.toRoute()) }
                composable<ZielObjekt> { ObjektSeite(app, nav, it.toRoute<ZielObjekt>().id) }
                composable<ZielAufgabeNeu> { AufgabeNeuSeite(app, nav, it.toRoute()) }
                composable<ZielEintragNeu> { EintragNeuSeite(app, nav, it.toRoute()) }
                composable<ZielBesuche> { BesucheSeite(app, nav) }
                composable<ZielBesuch> { BesuchSeite(app, nav, it.toRoute()) }
                composable<ZielBericht> { BerichtSeite(app, nav, it.toRoute<ZielBericht>().id) }
                composable<ZielFotos> { FotosSeite(app, nav, it.toRoute<ZielFotos>().id) }
                composable<ZielAufnahme> { AufnahmeSeite(app, nav, it.toRoute()) }
                composable<ZielKamera> { KameraSeite(app, nav, it.toRoute()) }
                composable<ZielPunkte> { PunkteSeite(app, nav, it.toRoute<ZielPunkte>().id) }
                composable<ZielZaehler> { ZaehlerSeite(app, nav, it.toRoute<ZielZaehler>().id) }
                composable<ZielKundenhinweise> { KundenhinweiseSeite(app, nav, it.toRoute<ZielKundenhinweise>().id) }
                composable<ZielKundenhinweis> { KundenhinweisSeite(app, nav, it.toRoute()) }
                composable<ZielZusammenfassung> { ZusammenfassungSeite(app, nav, it.toRoute<ZielZusammenfassung>().id) }
                composable<ZielVorschau> { VorschauSeite(app, nav, it.toRoute<ZielVorschau>().id) }
                composable<ZielFertig> { FertigSeite(app, nav, it.toRoute()) }
                composable<ZielWarteschlange> { WarteschlangeSeite(app, nav) }
            }
            // Erst hier: vorher kennt der NavController die Seiten noch nicht.
            LaunchedEffect(oeffnen) {
                val daten = oeffnen ?: return@LaunchedEffect
                app.oeffnen.value = null
                val id = daten["id"]?.toIntOrNull()
                when (daten["typ"]) {
                    Hinweise.ANFRAGE, Hinweise.WIDERRUF -> if (id != null) nav.navigate(ZielAnfrage(id))
                    Hinweise.TERMIN -> if (id != null) nav.navigate(ZielTermin(id))
                    Hinweise.MORGEN -> nav.popBackStack<ZielHeute>(false)
                    Hinweise.PROBE -> nav.navigate(ZielHinweise)
                }
                // Anfrage und Termin meldet ihre Seite selbst.
                if (id == null) daten["hinweis"]?.toLongOrNull()?.let { app.gelesen(GelesenEingabe(id = it)) }
            }
        }
    } }
}

/** Reiter wechseln, jeder Reiter merkt sich seine Stelle. */
fun NavHostController.reiter(ziel: Any) = navigate(ziel) {
    popUpTo(graph.findStartDestination().id) { saveState = true }
    launchSingleTop = true
    restoreState = true
}

@Composable
private fun Navigation(hier: NavDestination?, neu: Int, wechseln: (Any) -> Unit) {
    Column(Modifier.background(Farben.Weiss)) {
        Trennlinie()
        Row(Modifier.fillMaxWidth().windowInsetsPadding(WindowInsets.navigationBars).height(66.dp).padding(horizontal = 8.dp).selectableGroup(), verticalAlignment = Alignment.CenterVertically) {
            Reiterleiste.forEach { r ->
                val gewaehlt = hier?.hierarchy?.any { it.hasRoute(r.ziel::class) } ?: (r.ziel == ZielHeute)
                val name = stringResource(r.text)
                val neuText = stringResource(R.string.neu_zahl, neu)
                val zeigeZahl = r.ziel == ZielEingang && neu > 0
                Column(
                    Modifier.weight(1f).selectable(gewaehlt, role = Role.Tab) { wechseln(r.ziel) }
                        .semantics { if (zeigeZahl) contentDescription = "$name, $neuText" },
                    horizontalAlignment = Alignment.CenterHorizontally,
                ) {
                    Box(Modifier.size(58.dp, 32.dp).background(if (gewaehlt) Farben.GoldFlaeche else Color.Transparent, RoundedCornerShape(16.dp)), Alignment.Center) {
                        Icon(r.symbol, null, Modifier.size(22.dp), tint = if (gewaehlt) Farben.Gold else Farben.Text)
                        if (zeigeZahl) Zahl(neu, Modifier.offset(12.dp, (-9).dp))
                    }
                    Spacer(Modifier.height(4.dp))
                    Text(name, style = Schrift.Mini, color = if (gewaehlt) Farben.Tinte else Farben.Text, maxLines = 1)
                }
            }
        }
    }
}
