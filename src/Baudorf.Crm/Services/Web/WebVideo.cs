using System.Buffers.Binary;
using System.Text;
using System.Text.RegularExpressions;

namespace Baudorf.Crm.Services.Web;

/// <summary>Das Video ist für die Website nicht brauchbar; die Meldung ist ein Schlüssel im Wörterbuch.</summary>
public sealed class VideoFehler(string text) : Exception(text);

/// <summary>
/// MP4 und MOV sind gleich aufgebaut: eine Folge von Blöcken aus Länge, Name und Inhalt. Der Block "moov" beschreibt das Video.
/// Geprüft wird, ob Browser das Format abspielen; Handys schreiben dort auch den Aufnahmeort hinein, er wird mit Nullen überschrieben.
/// </summary>
public static partial class WebVideo
{
    private const string Kaputt = "Das Video ist unvollständig oder beschädigt. Bitte eine andere Datei wählen.";

    public static async Task VorbereitenAsync(Stream s, CancellationToken ct)
    {
        var gefunden = false;
        var kopf = new byte[16];
        for (long pos = 0; pos + 8 <= s.Length;)
        {
            s.Position = pos;
            var gelesen = await s.ReadAtLeastAsync(kopf, 16, false, ct);
            long laenge = BinaryPrimitives.ReadUInt32BigEndian(kopf);
            if (laenge == 1 && gelesen == 16) laenge = BinaryPrimitives.ReadInt64BigEndian(kopf.AsSpan(8));
            else if (laenge == 0) laenge = s.Length - pos;
            if (laenge < 8 || laenge > s.Length - pos) throw new VideoFehler(Kaputt);
            if (Encoding.Latin1.GetString(kopf, 4, 4) == "moov")
            {
                if (laenge > 32 * 1024 * 1024) throw new VideoFehler(Kaputt);
                var block = new byte[laenge];
                s.Position = pos;
                await s.ReadExactlyAsync(block, ct);
                var text = Encoding.Latin1.GetString(block); // ein Zeichen je Byte, Stellen im Text = Stellen im Block
                if (!Abspielbar().IsMatch(text))
                    throw new VideoFehler(Hevc().IsMatch(text)
                        ? "Dieses Video ist im Format HEVC, das viele Browser nicht abspielen. Bitte als MP4 (H.264) speichern. Beim iPhone: Einstellungen, Kamera, Formate, „Maximale Kompatibilität“."
                        : "Dieses Videoformat spielen Browser nicht ab. Bitte als MP4 (H.264) speichern.");
                var orte = Ort().Matches(text);
                foreach (Match o in orte)
                    for (var i = o.Index; i < o.Index + o.Length; i++) if (block[i] is >= (byte)'0' and <= (byte)'9') block[i] = (byte)'0';
                if (orte.Count > 0)
                {
                    s.Position = pos;
                    await s.WriteAsync(block, ct);
                    await s.FlushAsync(ct);
                }
                gefunden = true;
            }
            pos += laenge;
        }
        if (!gefunden) throw new VideoFehler(Kaputt);
    }

    [GeneratedRegex("avc1|avc3|av01|vp09")] private static partial Regex Abspielbar();
    [GeneratedRegex("hvc1|hev1|dvh1")] private static partial Regex Hevc();
    /// <summary>ISO 6709, z. B. "+51.3340+007.0412+150.0/".</summary>
    [GeneratedRegex(@"[+-][0-9]{2}\.[0-9]{2,}[+-][0-9]{3}\.[0-9]{2,}([+-][0-9]+(\.[0-9]+)?)?")] private static partial Regex Ort();
}
