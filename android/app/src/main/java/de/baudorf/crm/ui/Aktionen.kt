package de.baudorf.crm.ui

import android.content.ActivityNotFoundException
import android.content.Context
import android.content.Intent
import android.net.Uri
import android.widget.Toast
import androidx.core.net.toUri
import de.baudorf.crm.R

private fun Context.oeffnen(absicht: Intent) {
    try {
        startActivity(absicht)
    } catch (_: ActivityNotFoundException) {
        Toast.makeText(this, R.string.app_fehlt, Toast.LENGTH_LONG).show()
    }
}

/** Öffnet die Telefon-App mit der Nummer. Gewählt wird erst dort, deshalb braucht die App kein Anrufrecht. */
fun Context.anrufen(nummer: String) = oeffnen(Intent(Intent.ACTION_DIAL, Uri.fromParts("tel", nummer, null)))

fun Context.whatsApp(nummer: String) = oeffnen(Intent(Intent.ACTION_VIEW, "https://wa.me/$nummer".toUri()))

fun Context.mailen(adresse: String, betreff: String? = null) = oeffnen(
    Intent(Intent.ACTION_SENDTO, "mailto:".toUri()).putExtra(Intent.EXTRA_EMAIL, arrayOf(adresse)).apply { if (betreff != null) putExtra(Intent.EXTRA_SUBJECT, betreff) }
)

fun Context.karteZeigen(adresse: String) = oeffnen(Intent(Intent.ACTION_VIEW, "geo:0,0?q=${Uri.encode(adresse)}".toUri()))

/** Wegbeschreibung in Google Maps, ohne die App im Browser. */
fun Context.route(adresse: String) = webseite("https://www.google.com/maps/dir/?api=1&destination=${Uri.encode(adresse)}")

fun Context.webseite(adresse: String) {
    val uri = adresse.toUri()
    if (uri.scheme == "https") oeffnen(Intent(Intent.ACTION_VIEW, uri))
}
