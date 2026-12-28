package de.baudorf.crm.ui

import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Typography
import androidx.compose.material3.lightColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.Font
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.sp
import de.baudorf.crm.R

/** Farben aus dem freigegebenen Entwurf (Figma, Seite Android). */
object Farben {
    val Grund = Color(0xFFFAF9F7)
    val Weiss = Color.White
    val Tinte = Color(0xFF1C1A17)
    val Text = Color(0xFF6B655C)
    val Leise = Color(0xFF79736A) // etwas dunkler als im Entwurf, damit kleine Schrift gut lesbar bleibt
    val Gold = Color(0xFF8F6F35)
    val GoldFlaeche = Color(0xFFF6EFE2)
    val Linie = Color(0xFFE9E5DE)
    val KnopfRand = Color(0xFFD8D2C8)
    val Segment = Color(0xFFF4F2EE)
    val Tasten = Color(0xFFECE9E1)
    val Rot = Color(0xFFB83A32)
    val RotFlaeche = Color(0xFFFBE8E6)
    val Gruen = Color(0xFF2F7D52)

    /** Schrift und Fläche eines Schilds, Namen wie in AppMarke des CRM. */
    fun ton(name: String): Pair<Color, Color> = when (name) {
        "blue" -> Color(0xFF2C64A8) to Color(0xFFE7EFF9)
        "green" -> Color(0xFF27704A) to Color(0xFFE4F2EA)
        "amber" -> Color(0xFF94590A) to Color(0xFFFBF0DC)
        "gold" -> Color(0xFF7F612C) to GoldFlaeche
        "violet" -> Color(0xFF6A48B5) to Color(0xFFEFEAFB)
        "red" -> Rot to RotFlaeche
        else -> Text to Color(0xFFF0EEEA)
    }
}

private val Inter = FontFamily(
    Font(R.font.inter_regular, FontWeight.Normal),
    Font(R.font.inter_medium, FontWeight.Medium),
    Font(R.font.inter_semibold, FontWeight.SemiBold),
)

object Schrift {
    private fun stil(groesse: Int, zeile: Int, gewicht: FontWeight, abstand: Double = 0.0) =
        TextStyle(fontFamily = Inter, fontSize = groesse.sp, lineHeight = zeile.sp, fontWeight = gewicht, letterSpacing = abstand.sp, color = Farben.Tinte)

    val Titel = stil(28, 34, FontWeight.SemiBold, -0.4)
    val Name = stil(20, 26, FontWeight.SemiBold, -0.2)
    val Abschnitt = stil(17, 22, FontWeight.SemiBold, -0.1)
    val Zeile = stil(15, 20, FontWeight.Medium)
    val Lauf = stil(15, 21, FontWeight.Normal)
    val Klein = stil(13, 18, FontWeight.Normal)
    val KleinFett = stil(13, 18, FontWeight.Medium)
    val Mini = stil(12, 16, FontWeight.Medium)
}

@Composable
fun CrmDesign(inhalt: @Composable () -> Unit) {
    MaterialTheme(
        colorScheme = lightColorScheme(
            primary = Farben.Tinte, onPrimary = Farben.Weiss, primaryContainer = Farben.GoldFlaeche, onPrimaryContainer = Farben.Tinte,
            secondary = Farben.Gold, onSecondary = Farben.Weiss, secondaryContainer = Farben.GoldFlaeche, onSecondaryContainer = Farben.Gold,
            tertiary = Farben.Gold, tertiaryContainer = Farben.GoldFlaeche, onTertiaryContainer = Farben.Tinte,
            background = Farben.Grund, onBackground = Farben.Tinte, surface = Farben.Grund, onSurface = Farben.Tinte,
            surfaceVariant = Farben.Segment, onSurfaceVariant = Farben.Text, outline = Farben.KnopfRand, outlineVariant = Farben.Linie,
            surfaceContainerLowest = Farben.Weiss, surfaceContainerLow = Farben.Weiss, surfaceContainer = Farben.Weiss,
            surfaceContainerHigh = Farben.Weiss, surfaceContainerHighest = Farben.Segment, error = Farben.Rot,
        ),
        typography = Typography().run {
            fun TextStyle.inter() = copy(fontFamily = Inter)
            Typography(
                displayLarge.inter(), displayMedium.inter(), displaySmall.inter(), headlineLarge.inter(), headlineMedium.inter(), headlineSmall.inter(),
                titleLarge.inter(), titleMedium.inter(), titleSmall.inter(), bodyLarge.inter(), bodyMedium.inter(), bodySmall.inter(),
                labelLarge.inter(), labelMedium.inter(), labelSmall.inter(),
            )
        },
        content = inhalt,
    )
}
