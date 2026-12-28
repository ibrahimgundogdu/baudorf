package de.baudorf.crm.ui

import android.Manifest
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.graphics.Bitmap
import android.graphics.ImageDecoder
import android.media.MediaMetadataRetriever
import android.net.Uri
import android.provider.Settings
import android.util.Log
import android.util.Size
import android.view.OrientationEventListener
import android.view.Surface
import androidx.activity.compose.BackHandler
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.camera.compose.CameraXViewfinder
import androidx.camera.core.Camera
import androidx.camera.core.CameraSelector
import androidx.camera.core.FocusMeteringAction
import androidx.camera.core.ImageCapture
import androidx.camera.core.ImageCaptureException
import androidx.camera.core.Preview
import androidx.camera.core.SurfaceOrientedMeteringPointFactory
import androidx.camera.core.SurfaceRequest
import androidx.camera.core.resolutionselector.AspectRatioStrategy
import androidx.camera.core.resolutionselector.ResolutionSelector
import androidx.camera.core.resolutionselector.ResolutionStrategy
import androidx.camera.lifecycle.ProcessCameraProvider
import androidx.camera.lifecycle.awaitInstance
import androidx.camera.video.FallbackStrategy
import androidx.camera.video.FileOutputOptions
import androidx.camera.video.Quality
import androidx.camera.video.QualitySelector
import androidx.camera.video.Recorder
import androidx.camera.video.Recording
import androidx.camera.video.VideoCapture
import androidx.camera.video.VideoRecordEvent
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.gestures.detectTapGestures
import androidx.compose.foundation.gestures.detectTransformGestures
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.statusBarsPadding
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalView
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.core.content.ContextCompat
import androidx.core.view.WindowCompat
import androidx.lifecycle.compose.LifecycleResumeEffect
import androidx.lifecycle.compose.LocalLifecycleOwner
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import androidx.navigation.NavHostController
import de.baudorf.crm.CrmApp
import de.baudorf.crm.R
import de.baudorf.crm.daten.Aufnahme
import de.baudorf.crm.daten.Berichte
import de.baudorf.crm.daten.Foto
import de.baudorf.crm.daten.Raum
import java.io.File
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext

/** Längste Seite eines Fotos. Reicht für den Kunden und lädt auch mit schwachem Empfang. */
private const val KANTE = 2000
private const val MAX_SEKUNDEN = 60
private const val MAX_BYTES = 85L * 1024 * 1024
private val Dunkel = Color(0xFF0E0D0C)
private val Feld = Color(0xFF2C2A28)

/** Ohne Aufnahmeort und andere Angaben der Kamera, nur das Bild. */
private fun File.schreiben(b: Bitmap) {
    val halb = File(path + ".teil")
    halb.outputStream().use { b.compress(Bitmap.CompressFormat.JPEG, 85, it) }
    if (!halb.renameTo(this)) throw java.io.IOException("Bild nicht gespeichert")
}

/** Foto aus der Kamera oder der Mediathek in den Ordner des Berichts übernehmen. */
internal suspend fun fotoAblegen(app: CrmApp, bericht: Int, quelle: ImageDecoder.Source, raum: String, punktId: Int?, zeit: Long = System.currentTimeMillis()) {
    val id = Berichte.neueId()
    val datei = app.berichte.bild(bericht, id)!!
    withContext(Dispatchers.IO) { datei.parentFile!!.mkdirs(); datei.schreiben(lesen(quelle, KANTE)) }
    app.berichte.aufnehmen(bericht, Aufnahme(id, raum, zeit, punktId, bytes = datei.length()))
}

/** Das Video liegt schon an seinem Platz, dazu kommt ein Standbild. */
private suspend fun videoAblegen(app: CrmApp, bericht: Int, id: String, raum: String, punktId: Int?, zeit: Long) {
    val video = app.berichte.video(bericht, id)
    val bild = app.berichte.bild(bericht, id)!!
    val dauer = withContext(Dispatchers.IO) {
        MediaMetadataRetriever().run {
            try {
                setDataSource(video.path)
                val ms = extractMetadata(MediaMetadataRetriever.METADATA_KEY_DURATION)?.toLongOrNull() ?: 0
                val b = getFrameAtTime(minOf(ms / 2, 1000) * 1000) ?: throw java.io.IOException("Kein Standbild")
                bild.schreiben(b)
                ((ms + 500) / 1000).toInt().coerceIn(1, MAX_SEKUNDEN)
            } finally {
                release()
            }
        }
    }
    app.berichte.aufnehmen(bericht, Aufnahme(id, raum, zeit, punktId, true, dauer, video.length() + bild.length()))
}

/** Hält die Kamera, solange die Seite offen ist. */
private class Linse(private val context: Context) {
    var bild by mutableStateOf<SurfaceRequest?>(null)
    var kamera by mutableStateOf<Camera?>(null)
    private val vorschau = Preview.Builder().build().apply { setSurfaceProvider { bild = it } }
    val foto = ImageCapture.Builder().setCaptureMode(ImageCapture.CAPTURE_MODE_MINIMIZE_LATENCY).setResolutionSelector(
        ResolutionSelector.Builder().setAspectRatioStrategy(AspectRatioStrategy.RATIO_4_3_FALLBACK_AUTO_STRATEGY)
            .setResolutionStrategy(ResolutionStrategy(Size(2560, 1920), ResolutionStrategy.FALLBACK_RULE_CLOSEST_HIGHER_THEN_LOWER)).build(),
    ).build()
    val video = VideoCapture.withOutput(
        Recorder.Builder().setTargetVideoEncodingBitRate(7_500_000)
            .setQualitySelector(QualitySelector.fromOrderedList(listOf(Quality.FHD, Quality.HD, Quality.SD), FallbackStrategy.lowerQualityOrHigherThan(Quality.SD))).build(),
    )

    suspend fun binden(besitzer: androidx.lifecycle.LifecycleOwner, film: Boolean) {
        val anbieter = ProcessCameraProvider.awaitInstance(context)
        anbieter.unbindAll()
        kamera = anbieter.bindToLifecycle(besitzer, CameraSelector.DEFAULT_BACK_CAMERA, vorschau, if (film) video else foto)
    }

    /** Nur die eigenen: vielleicht ist die nächste Kamera schon offen. */
    suspend fun loesen() = ProcessCameraProvider.awaitInstance(context).unbind(vorschau, foto, video)

    fun drehen(richtung: Int) { foto.targetRotation = richtung; video.targetRotation = richtung }
}

@Composable
fun KameraSeite(app: CrmApp, nav: NavHostController, ziel: ZielKamera) {
    val context = LocalContext.current
    val meldung = LocalMeldung.current
    val besitzer = LocalLifecycleOwner.current
    val alle by app.berichte.alle.collectAsStateWithLifecycle()
    val bericht = alle[ziel.bericht]?.sicht
    fun erlaubt() = ContextCompat.checkSelfPermission(context, Manifest.permission.CAMERA) == PackageManager.PERMISSION_GRANTED
    var darf by remember { mutableStateOf(erlaubt()) }
    var abgelehnt by rememberSaveable { mutableStateOf(false) }
    val frage = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { darf = it; abgelehnt = !it }
    LaunchedEffect(Unit) { if (!darf && !abgelehnt) frage.launch(Manifest.permission.CAMERA) }
    // Vielleicht wurde es inzwischen in den Einstellungen erlaubt.
    LifecycleResumeEffect(Unit) { darf = erlaubt(); onPauseOrDispose { } }

    // Ein Prüfpunkt oder Zähler steht vorn, wenn die Aufnahme dazu gehört.
    val raeume = bericht?.raeume.orEmpty().let { r -> if (ziel.raum == null || r.any { it.wert == ziel.raum }) r else listOf(Raum(ziel.raum, ziel.raum)) + r }
    var raum by rememberSaveable { mutableStateOf(ziel.raum ?: raeume.firstOrNull()?.wert.orEmpty()) }
    var film by rememberSaveable { mutableStateOf(false) }
    var licht by rememberSaveable { mutableStateOf(false) }
    var sekunden by remember { mutableIntStateOf(0) }
    var aufnahme by remember { mutableStateOf<Recording?>(null) }
    var speichert by remember { mutableStateOf(false) }
    val linse = remember { Linse(context.applicationContext) }
    val fehler = stringResource(R.string.kamera_fehler)

    LaunchedEffect(darf, film) {
        if (darf) try {
            linse.binden(besitzer, film)
        } catch (e: CancellationException) {
            throw e
        } catch (e: Exception) {
            Log.w("Kamera", "Start", e)
            meldung(fehler, null)
        }
    }
    LaunchedEffect(linse.kamera, licht, film) {
        linse.foto.flashMode = if (licht) ImageCapture.FLASH_MODE_ON else ImageCapture.FLASH_MODE_OFF
        linse.kamera?.cameraControl?.enableTorch(film && licht)
    }
    DisposableEffect(Unit) {
        // Auch bei gesperrter Drehung sollen quer gehaltene Bilder richtig herum sein.
        val lage = object : OrientationEventListener(context) {
            override fun onOrientationChanged(grad: Int) {
                if (grad != ORIENTATION_UNKNOWN) linse.drehen(when (grad) { in 45..134 -> Surface.ROTATION_270; in 135..224 -> Surface.ROTATION_180; in 225..314 -> Surface.ROTATION_90; else -> Surface.ROTATION_0 })
            }
        }
        lage.enable()
        onDispose { lage.disable(); aufnahme?.stop(); app.imHintergrund { linse.loesen() } }
    }
    HelleLeisten()

    // Läuft auch zu Ende, wenn die Seite inzwischen geschlossen ist.
    fun ablegen(tun: suspend () -> Unit) = app.imHintergrund {
        try {
            tun()
        } catch (e: CancellationException) {
            throw e
        } catch (e: Exception) {
            Log.w("Kamera", "Ablegen", e)
            meldung(fehler, null)
        }
    }

    fun knipsen() {
        if (speichert) return
        speichert = true
        val roh = File(context.cacheDir, "${Berichte.neueId()}.jpg")
        val (ort, zeit) = raum to System.currentTimeMillis()
        linse.foto.takePicture(ImageCapture.OutputFileOptions.Builder(roh).build(), ContextCompat.getMainExecutor(context), object : ImageCapture.OnImageSavedCallback {
            override fun onImageSaved(ergebnis: ImageCapture.OutputFileResults) {
                speichert = false
                ablegen { try { fotoAblegen(app, ziel.bericht, ImageDecoder.createSource(roh), ort, ziel.punktId, zeit) } finally { roh.delete() } }
            }
            override fun onError(e: ImageCaptureException) {
                speichert = false
                roh.delete()
                Log.w("Kamera", "Foto", e)
                meldung(fehler, null)
            }
        })
    }

    fun filmen() {
        aufnahme?.let { it.stop(); return }
        if (speichert) return
        val id = Berichte.neueId()
        val datei = app.berichte.video(ziel.bericht, id).apply { parentFile!!.mkdirs() }
        val zeit = System.currentTimeMillis()
        sekunden = 0
        speichert = true
        // Ohne Ton: es gibt dafür nicht einmal eine Berechtigung.
        aufnahme = linse.video.output.prepareRecording(context.applicationContext, FileOutputOptions.Builder(datei).setDurationLimitMillis(MAX_SEKUNDEN * 1000L).setFileSizeLimit(MAX_BYTES).build())
            .start(ContextCompat.getMainExecutor(context)) { e ->
                when (e) {
                    is VideoRecordEvent.Status -> sekunden = (e.recordingStats.recordedDurationNanos / 1_000_000_000).toInt().coerceAtMost(MAX_SEKUNDEN)
                    is VideoRecordEvent.Finalize -> {
                        aufnahme = null
                        speichert = false
                        val brauchbar = !e.hasError() || e.error in setOf(VideoRecordEvent.Finalize.ERROR_DURATION_LIMIT_REACHED, VideoRecordEvent.Finalize.ERROR_FILE_SIZE_LIMIT_REACHED, VideoRecordEvent.Finalize.ERROR_SOURCE_INACTIVE, VideoRecordEvent.Finalize.ERROR_INSUFFICIENT_STORAGE)
                        // Der Raum darf während der Aufnahme noch gewechselt werden, es gilt der letzte.
                        val ort = raum
                        if (brauchbar && datei.length() > 0) ablegen { try { videoAblegen(app, ziel.bericht, id, ort, ziel.punktId, zeit) } catch (x: Exception) { datei.delete(); throw x } }
                        else { datei.delete(); Log.w("Kamera", "Video ${e.error}", e.cause); meldung(fehler, null) }
                    }
                }
            }
    }
    BackHandler(aufnahme != null) { aufnahme?.stop() }

    Column(Modifier.fillMaxSize().background(Dunkel).statusBarsPadding().navigationBarsPadding(), horizontalAlignment = Alignment.CenterHorizontally) {
        Row(Modifier.fillMaxWidth().height(60.dp).padding(horizontal = 16.dp), Arrangement.SpaceBetween, Alignment.CenterVertically) {
            Rund(Symbole.Kreuz, stringResource(R.string.schliessen)) { if (aufnahme != null) aufnahme?.stop() else nav.popBackStack() }
            if (aufnahme != null) Row(Modifier.background(Farben.Rot, RoundedCornerShape(10.dp)).padding(horizontal = 12.dp, vertical = 6.dp), Arrangement.spacedBy(8.dp), Alignment.CenterVertically) {
                Box(Modifier.size(8.dp).background(Color.White, CircleShape))
                Text("${dauer(sekunden)} / ${dauer(MAX_SEKUNDEN)}", style = Schrift.KleinFett, color = Color.White)
            } else Text(bericht?.name.orEmpty(), Modifier.weight(1f, fill = false).padding(horizontal = 10.dp).background(Feld, RoundedCornerShape(10.dp)).padding(horizontal = 12.dp, vertical = 6.dp), style = Schrift.KleinFett, color = Color.White, maxLines = 1)
            Rund(if (licht) Symbole.Blitz else Symbole.BlitzAus, stringResource(if (licht) R.string.licht_an else R.string.licht_aus)) { licht = !licht }
        }
        Box(Modifier.weight(1f).fillMaxWidth().background(Color.Black), Alignment.Center) {
            if (darf) linse.bild?.let { anfrage ->
                CameraXViewfinder(
                    anfrage,
                    Modifier.fillMaxSize()
                        .pointerInput(linse.kamera) {
                            detectTapGestures { p ->
                                val punkt = SurfaceOrientedMeteringPointFactory(size.width.toFloat(), size.height.toFloat()).createPoint(p.x, p.y)
                                linse.kamera?.cameraControl?.startFocusAndMetering(FocusMeteringAction.Builder(punkt).build())
                            }
                        }
                        .pointerInput(linse.kamera) {
                            detectTransformGestures { _, _, zoom, _ -> linse.kamera?.run { cameraInfo.zoomState.value?.let { cameraControl.setZoomRatio((it.zoomRatio * zoom).coerceIn(it.minZoomRatio, it.maxZoomRatio)) } } }
                        },
                    contentScale = ContentScale.Crop,
                )
            } else if (abgelehnt) Column(Modifier.padding(32.dp), Arrangement.spacedBy(16.dp), Alignment.CenterHorizontally) {
                Text(stringResource(R.string.kamera_erlauben), style = Schrift.Lauf, color = Color.White, textAlign = TextAlign.Center)
                Knopf(stringResource(R.string.einstellungen_oeffnen), Modifier.widthIn(min = 200.dp), dunkel = false) {
                    context.startActivity(Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.fromParts("package", context.packageName, null)))
                }
            }
        }
        Row(Modifier.fillMaxWidth().horizontalScroll(rememberScrollState()).padding(horizontal = 16.dp, vertical = 12.dp), Arrangement.spacedBy(8.dp)) {
            raeume.forEach { r ->
                val an = r.wert == raum
                Text(
                    r.name, Modifier.clip(RoundedCornerShape(20.dp)).background(if (an) Color.White else Feld).selectable(an, role = Role.RadioButton) { raum = r.wert }.padding(horizontal = 14.dp, vertical = 9.dp),
                    style = Schrift.KleinFett, color = if (an) Farben.Tinte else Color.White, maxLines = 1,
                )
            }
        }
        Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            listOf(false to R.string.foto, true to R.string.video).forEach { (wert, name) ->
                Text(
                    stringResource(name), Modifier.clip(RoundedCornerShape(8.dp)).selectable(film == wert, enabled = aufnahme == null, role = Role.Tab) { film = wert }.heightIn(min = 40.dp).padding(horizontal = 12.dp, vertical = 9.dp),
                    style = Schrift.Zeile, color = if (film == wert) Color.White else Color(0xFF9A948B),
                )
            }
        }
        Row(Modifier.fillMaxWidth().padding(horizontal = 24.dp, vertical = 4.dp), verticalAlignment = Alignment.CenterVertically) {
            Box(Modifier.weight(1f), Alignment.CenterStart) {
                bericht?.fotos?.maxByOrNull { it.zeit }?.let { f ->
                    val zeigen = stringResource(R.string.fotos_videos)
                    FotoBild(app, ziel.bericht, f, Modifier.size(52.dp).clip(RoundedCornerShape(10.dp)).border(1.5.dp, Color(0xFF9A948B), RoundedCornerShape(10.dp)).clickable(enabled = aufnahme == null, role = Role.Button) { nav.navigate(ZielFotos(ziel.bericht)) { launchSingleTop = true; popUpTo<ZielFotos> { inclusive = true } } }.semantics { contentDescription = zeigen }, 200)
                }
            }
            val name = stringResource(if (!film) R.string.foto_aufnehmen else if (aufnahme == null) R.string.video_starten else R.string.video_beenden)
            Box(
                Modifier.size(76.dp).border(4.dp, Color.White, CircleShape).padding(8.dp).clip(CircleShape).clickable(enabled = darf && linse.kamera != null, role = Role.Button) { if (film) filmen() else knipsen() }.semantics { contentDescription = name },
                Alignment.Center,
            ) {
                if (aufnahme != null) Box(Modifier.size(30.dp).background(Farben.Rot, RoundedCornerShape(7.dp)))
                else Box(Modifier.fillMaxSize().background(if (film) Farben.Rot else if (speichert) Color(0xFFBDB8B0) else Color.White, CircleShape))
            }
            Box(Modifier.weight(1f), Alignment.CenterEnd) {
                if (aufnahme == null) Text(stringResource(R.string.fertig), Modifier.clip(RoundedCornerShape(10.dp)).clickable(role = Role.Button) { nav.popBackStack() }.padding(horizontal = 10.dp, vertical = 14.dp), style = Schrift.Zeile, color = Color.White)
            }
        }
        Text(stringResource(if (film) R.string.kamera_video_text else R.string.kamera_foto_text), Modifier.padding(top = 4.dp, bottom = 10.dp), style = Schrift.Mini, color = Color(0xFFB5AFA6))
        Spacer(Modifier.height(4.dp))
    }
}

internal fun dauer(sekunden: Int) = "%d:%02d".format(sekunden / 60, sekunden % 60)

/** Foto oder Standbild eines Videos. */
@Composable
internal fun FotoBild(app: CrmApp, bericht: Int, f: Foto, modifier: Modifier, kante: Int = 600) =
    Bild(app, app.berichte.bild(bericht, f.clientId), if (f.id > 0) "care/foto/${f.id}" else null, modifier, kante)

@Composable
private fun Rund(symbol: androidx.compose.ui.graphics.vector.ImageVector, text: String, onClick: () -> Unit) =
    Box(Modifier.size(44.dp).clip(CircleShape).background(Feld).clickable(role = Role.Button, onClick = onClick), Alignment.Center) { Icon(symbol, text, Modifier.size(20.dp), tint = Color.White) }

/** Helle Zeichen in der Statusleiste, solange die dunkle Seite offen ist. */
@Composable
internal fun HelleLeisten() {
    val view = LocalView.current
    DisposableEffect(view) {
        val leisten = (view.context as? android.app.Activity)?.window?.let { WindowCompat.getInsetsController(it, view) }
        leisten?.isAppearanceLightStatusBars = false
        leisten?.isAppearanceLightNavigationBars = false
        onDispose { leisten?.isAppearanceLightStatusBars = true; leisten?.isAppearanceLightNavigationBars = true }
    }
}
