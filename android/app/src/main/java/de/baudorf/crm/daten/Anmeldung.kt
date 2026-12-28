package de.baudorf.crm.daten

import android.content.Context
import android.content.Intent
import androidx.core.content.edit
import androidx.core.net.toUri
import de.baudorf.crm.BuildConfig
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.launch
import kotlinx.coroutines.suspendCancellableCoroutine
import kotlinx.coroutines.withContext
import net.openid.appauth.AuthState
import net.openid.appauth.AuthorizationException
import net.openid.appauth.AuthorizationRequest
import net.openid.appauth.AuthorizationResponse
import net.openid.appauth.AuthorizationService
import net.openid.appauth.AuthorizationServiceConfiguration
import net.openid.appauth.ResponseTypeValues
import okhttp3.FormBody
import okhttp3.OkHttpClient
import okhttp3.Request
import kotlin.coroutines.resume
import kotlin.coroutines.resumeWithException

/** Anmeldung über Baudorf ID im Browser (Authorization Code mit PKCE). Die App sieht nie einen Anmeldecode. */
class Anmeldung(context: Context, private val netz: OkHttpClient, private val scope: CoroutineScope) {
    private val tresor = Tresor(context)
    private val einstellungen = context.getSharedPreferences("app", Context.MODE_PRIVATE)
    private val dienst by lazy { AuthorizationService(context) }
    private val adressen = AuthorizationServiceConfiguration(
        "${BuildConfig.AUTH_URL}/connect/authorize".toUri(),
        "${BuildConfig.AUTH_URL}/connect/token".toUri(),
    )

    private var sitzung: AuthState = tresor.lesen()?.let { runCatching { AuthState.jsonDeserialize(it) }.getOrNull() } ?: AuthState(adressen)

    private val _angemeldet = MutableStateFlow(sitzung.isAuthorized)
    val angemeldet = _angemeldet.asStateFlow()

    /** Vorname aus der Anmeldung, für den Sperrbildschirm der App (ohne Netz verfügbar). */
    val vorname: String?
        get() = (sitzung.parsedIdToken?.additionalClaims?.get("given_name") as? String)?.takeIf { it.isNotBlank() }

    fun starten(sprache: String): Intent {
        val anfrage = AuthorizationRequest.Builder(adressen, CLIENT, ResponseTypeValues.CODE, "de.baudorf.crm:/anmeldung".toUri())
            .setScopes("openid", "profile", "email", "roles", "offline_access")
            .setUiLocales(sprache)
        // Nach einer Abmeldung im Browser nicht still mit demselben Konto weitermachen.
        if (einstellungen.getBoolean(NEU_ANMELDEN, false)) anfrage.setPrompt(AuthorizationRequest.Prompt.LOGIN)
        return dienst.getAuthorizationRequestIntent(anfrage.build())
    }

    /**
     * Antwort des Browsers in eine Sitzung umwandeln. false, wenn die Person abgebrochen hat.
     * @param pruefen meldet die Anmeldung dem CRM. Erst wenn das klappt, geht die App auf.
     */
    suspend fun abschliessen(daten: Intent?, pruefen: suspend () -> Unit): Boolean {
        val fehler = daten?.let(AuthorizationException::fromIntent)
        val antwort = daten?.let(AuthorizationResponse::fromIntent)
        if (antwort == null) {
            if (fehler == null || fehler == AuthorizationException.GeneralErrors.USER_CANCELED_AUTH_FLOW) return false
            throw uebersetzen(fehler)
        }
        val neu = AuthState(antwort, fehler)
        suspendCancellableCoroutine { weiter ->
            dienst.performTokenRequest(antwort.createTokenExchangeRequest()) { token, ex ->
                neu.update(token, ex)
                if (token != null) weiter.resume(Unit) else weiter.resumeWithException(uebersetzen(ex))
            }
        }
        sitzung = neu
        try {
            pruefen()
        } catch (e: Exception) {
            if (sitzung === neu) vergessen()
            throw e
        }
        speichern()
        einstellungen.edit { remove(NEU_ANMELDEN) }
        _angemeldet.value = true
        return true
    }

    /** Gültiges Zugriffstoken, bei Bedarf erneuert. Gleichzeitige Aufrufe teilen sich eine Erneuerung. */
    suspend fun token(erneuern: Boolean = false): String = withContext(Dispatchers.Main.immediate) {
        val s = sitzung
        if (!s.isAuthorized) throw ApiFehler.Abgemeldet()
        if (erneuern) s.needsTokenRefresh = true
        val vorher = s.refreshToken
        try {
            suspendCancellableCoroutine { weiter ->
                s.performActionWithFreshTokens(dienst) { zugriff, _, ex ->
                    if (zugriff != null) weiter.resume(zugriff) else weiter.resumeWithException(uebersetzen(ex))
                }
            }
        } catch (e: ApiFehler.Abgemeldet) {
            if (s === sitzung) vergessen()
            throw e
        } finally {
            // Jede Erneuerung liefert ein neues Refresh-Token, das alte gilt danach nicht mehr.
            if (s === sitzung && s.refreshToken != vorher) speichern()
        }
    }

    fun abmelden() {
        val altes = sitzung.refreshToken
        einstellungen.edit { putBoolean(NEU_ANMELDEN, true) }
        vergessen()
        if (altes == null) return
        scope.launch(Dispatchers.IO) {
            // Auf dem Server ungültig machen. Ohne Netz läuft es nach 14 Tagen von selbst ab.
            runCatching {
                val daten = FormBody.Builder().add("client_id", CLIENT).add("token", altes).add("token_type_hint", "refresh_token").build()
                netz.newCall(Request.Builder().url("${BuildConfig.AUTH_URL}/connect/revoke").post(daten).build()).execute().close()
            }
        }
    }

    private fun vergessen() {
        sitzung = AuthState(adressen)
        tresor.leeren()
        _angemeldet.value = false
    }

    private fun speichern() = tresor.schreiben(sitzung.jsonSerializeString())

    private fun uebersetzen(e: AuthorizationException?): Exception = when {
        e == null -> ApiFehler.Server(0, null)
        e.type == AuthorizationException.TYPE_OAUTH_TOKEN_ERROR && e.error == "invalid_grant" -> ApiFehler.Abgemeldet()
        e == AuthorizationException.GeneralErrors.NETWORK_ERROR || e.code == AuthorizationException.GeneralErrors.NETWORK_ERROR.code -> ApiFehler.KeinNetz(e)
        e.code == AuthorizationException.GeneralErrors.ID_TOKEN_VALIDATION_ERROR.code -> ApiFehler.Uhrzeit()
        else -> ApiFehler.Server(e.code, null)
    }

    private companion object {
        const val CLIENT = "crm-app"
        const val NEU_ANMELDEN = "neu_anmelden"
    }
}
