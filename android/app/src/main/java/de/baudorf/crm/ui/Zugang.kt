package de.baudorf.crm.ui

import android.content.Intent
import android.provider.Settings
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.appcompat.app.AppCompatDelegate
import androidx.biometric.BiometricManager
import androidx.biometric.BiometricManager.Authenticators.BIOMETRIC_WEAK
import androidx.biometric.BiometricManager.Authenticators.DEVICE_CREDENTIAL
import androidx.biometric.BiometricPrompt
import androidx.compose.foundation.Image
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
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.core.content.ContextCompat
import androidx.core.os.LocaleListCompat
import androidx.fragment.app.FragmentActivity
import androidx.lifecycle.compose.LifecycleResumeEffect
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import de.baudorf.crm.CrmApp
import de.baudorf.crm.R
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.launch

fun spracheWaehlen(code: String) = AppCompatDelegate.setApplicationLocales(LocaleListCompat.forLanguageTags(code))

@Composable
fun SprachWahl(app: CrmApp) {
    Row(Modifier.background(Farben.Segment, RoundedCornerShape(20.dp)).padding(2.dp)) {
        for (code in listOf("de", "en")) {
            val gewaehlt = app.sprache() == code
            Box(
                Modifier.clip(RoundedCornerShape(18.dp)).background(if (gewaehlt) Farben.Weiss else Farben.Segment)
                    .selectable(gewaehlt, role = Role.RadioButton) { spracheWaehlen(code) }.padding(horizontal = 16.dp, vertical = 9.dp),
            ) { Text(code.uppercase(), style = Schrift.KleinFett, color = if (gewaehlt) Farben.Tinte else Farben.Text) }
        }
    }
}

/** Anmeldung im Browser starten und ihre Antwort auswerten. */
class Anmelden(val fehler: String?, val laedt: Boolean, val starten: () -> Unit)

@Composable
fun rememberAnmelden(app: CrmApp, fertig: () -> Unit = {}): Anmelden {
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    var fehler by remember { mutableStateOf<String?>(null) }
    var laedt by remember { mutableStateOf(false) }
    val browser = rememberLauncherForActivityResult(ActivityResultContracts.StartActivityForResult()) { ergebnis ->
        scope.launch {
            laedt = true
            fehler = null
            try {
                // Gerade frisch angemeldet: nicht gleich noch einmal nach dem Fingerabdruck fragen.
                app.entsperrt.value = true
                if (app.anmeldung.abschliessen(ergebnis.data) { app.telefonStand(angemeldet = true) }) { app.ablehnung.value = null; fertig() } else app.entsperrt.value = false
            } catch (e: CancellationException) {
                throw e
            } catch (e: Exception) {
                app.entsperrt.value = false
                fehler = context.fehlerText(e)
            } finally {
                laedt = false
            }
        }
    }
    return Anmelden(fehler, laedt) { browser.launch(app.anmeldung.starten(app.sprache())) }
}

@Composable
fun AnmeldenSeite(app: CrmApp) {
    val anmelden = rememberAnmelden(app)
    val ablehnung by app.ablehnung.collectAsStateWithLifecycle()
    Column(Modifier.fillMaxSize().background(Farben.Grund).safeDrawingPadding().padding(horizontal = 20.dp), horizontalAlignment = Alignment.CenterHorizontally) {
        Row(Modifier.fillMaxWidth().padding(top = 8.dp), Arrangement.End) { SprachWahl(app) }
        Spacer(Modifier.weight(1f))
        Image(painterResource(R.drawable.logo), "Baudorf Immobilien GmbH", Modifier.width(150.dp))
        Spacer(Modifier.height(48.dp))
        Text(stringResource(R.string.app_name), style = Schrift.Titel)
        Spacer(Modifier.height(10.dp))
        Text(stringResource(R.string.anmelden_text), style = Schrift.Lauf, color = Farben.Text, textAlign = TextAlign.Center)
        Spacer(Modifier.weight(1f))
        (anmelden.fehler ?: ablehnung?.grund)?.let { Text(it, Modifier.padding(bottom = 16.dp), style = Schrift.Klein, color = Farben.Rot, textAlign = TextAlign.Center) }
        Knopf(stringResource(R.string.anmelden_knopf), Modifier.fillMaxWidth(), Symbole.Schluessel, laedt = anmelden.laedt, onClick = anmelden.starten)
        // Das Telefon gehört jemand anderem: mit einem neuen Code wechselt es die Person.
        if (ablehnung?.stand == "person") Knopf(stringResource(R.string.neuer_code), Modifier.fillMaxWidth().padding(top = 10.dp), dunkel = false) { app.telefon.neuerCode() }
        Text(stringResource(R.string.anmelden_hinweis), Modifier.padding(top = 14.dp, bottom = 24.dp), style = Schrift.Klein, color = Farben.Text, textAlign = TextAlign.Center)
    }
}

private const val SPERRARTEN = BIOMETRIC_WEAK or DEVICE_CREDENTIAL

@Composable
fun EntsperrenSeite(app: CrmApp, activity: FragmentActivity) {
    val titel = stringResource(R.string.entsperren_dialog)
    var moeglich by remember { mutableStateOf(true) }
    val frage = remember(activity) {
        BiometricPrompt(activity, ContextCompat.getMainExecutor(activity), object : BiometricPrompt.AuthenticationCallback() {
            override fun onAuthenticationSucceeded(result: BiometricPrompt.AuthenticationResult) { app.entsperrt.value = true }
        })
    }
    fun fragen() {
        moeglich = BiometricManager.from(activity).canAuthenticate(SPERRARTEN) != BiometricManager.BIOMETRIC_ERROR_NONE_ENROLLED
        if (moeglich) frage.authenticate(BiometricPrompt.PromptInfo.Builder().setTitle(titel).setAllowedAuthenticators(SPERRARTEN).build())
    }
    // Einmal von selbst fragen. Wer abbricht, tippt auf den Fingerabdruck.
    var gefragt by remember { mutableStateOf(false) }
    LifecycleResumeEffect(Unit) {
        if (!gefragt || !moeglich) { gefragt = true; fragen() }
        onPauseOrDispose { }
    }
    Column(Modifier.fillMaxSize().background(Farben.Grund).safeDrawingPadding().padding(horizontal = 20.dp), horizontalAlignment = Alignment.CenterHorizontally) {
        Image(painterResource(R.drawable.emblem), null, Modifier.padding(top = 48.dp, bottom = 24.dp).size(64.dp))
        Text(app.anmeldung.vorname?.let { stringResource(R.string.hallo, it) } ?: stringResource(R.string.hallo_ohne), style = Schrift.Titel)
        Text(stringResource(if (moeglich) R.string.entsperren_text else R.string.sperre_fehlt), Modifier.padding(top = 12.dp), style = Schrift.Lauf, color = Farben.Text, textAlign = TextAlign.Center)
        Spacer(Modifier.weight(1f))
        if (moeglich) {
            Column(Modifier.clip(RoundedCornerShape(24.dp)).clickable(role = Role.Button) { fragen() }.padding(16.dp), horizontalAlignment = Alignment.CenterHorizontally) {
                Box(Modifier.size(112.dp).background(Farben.GoldFlaeche, CircleShape), Alignment.Center) { Icon(Symbole.Finger, null, Modifier.size(56.dp), tint = Farben.Gold) }
                Text(stringResource(R.string.entsperren), Modifier.padding(top = 16.dp), style = Schrift.Zeile)
            }
        }
        Spacer(Modifier.weight(1.2f))
        if (moeglich) Knopf(stringResource(R.string.entsperren), Modifier.fillMaxWidth().padding(bottom = 24.dp), Symbole.Schloss, dunkel = false) { fragen() }
        else Knopf(stringResource(R.string.sperre_einrichten), Modifier.fillMaxWidth().padding(bottom = 24.dp), Symbole.Schloss) { activity.startActivity(Intent(Settings.ACTION_SECURITY_SETTINGS)) }
    }
}
