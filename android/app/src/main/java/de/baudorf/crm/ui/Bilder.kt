package de.baudorf.crm.ui

import android.graphics.Bitmap
import android.graphics.ImageDecoder
import android.util.LruCache
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Box
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.layout.ContentScale
import de.baudorf.crm.CrmApp
import java.io.File
import java.nio.ByteBuffer
import kotlin.math.max
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext

/** Zuletzt gezeigte Bilder, nur im Arbeitsspeicher. */
private object Bildspeicher : LruCache<String, Bitmap>((Runtime.getRuntime().maxMemory() / 8).toInt()) {
    override fun sizeOf(key: String, value: Bitmap) = value.byteCount
}

fun bilderVergessen() = Bildspeicher.evictAll()

/** Dreht nach den Angaben der Kamera und verkleinert auf höchstens [kante] Bildpunkte je Seite. */
internal fun lesen(quelle: ImageDecoder.Source, kante: Int): Bitmap = ImageDecoder.decodeBitmap(quelle) { d, info, _ ->
    d.allocator = ImageDecoder.ALLOCATOR_SOFTWARE
    val lang = max(info.size.width, info.size.height)
    if (lang > kante) d.setTargetSize(max(1, info.size.width * kante / lang), max(1, info.size.height * kante / lang))
}

/**
 * Bild vom Telefon, sonst aus dem CRM.
 * @param pfad Adresse der Schnittstelle, zum Beispiel "care/foto/12"
 */
@Composable
fun Bild(app: CrmApp, datei: File?, pfad: String?, modifier: Modifier = Modifier, kante: Int = 600, beschreibung: String? = null, ganz: Boolean = false) {
    val schluessel = "$kante|${pfad ?: datei?.path}"
    var bild by remember(schluessel) { mutableStateOf(Bildspeicher[schluessel]) }
    LaunchedEffect(schluessel) {
        if (bild == null) bild = try {
            withContext(Dispatchers.IO) {
                if (datei?.exists() == true) lesen(ImageDecoder.createSource(datei), kante)
                else pfad?.let { lesen(ImageDecoder.createSource(ByteBuffer.wrap(app.api.bild(it))), kante) }
            }?.also { Bildspeicher.put(schluessel, it) }
        } catch (e: CancellationException) {
            throw e
        } catch (_: Exception) {
            null // Ohne Netz bleibt die graue Fläche.
        }
    }
    Box(modifier.background(if (ganz) androidx.compose.ui.graphics.Color.Black else Farben.Tasten)) {
        bild?.let { Image(it.asImageBitmap(), beschreibung, Modifier.matchParentSize(), contentScale = if (ganz) ContentScale.Fit else ContentScale.Crop) }
    }
}
