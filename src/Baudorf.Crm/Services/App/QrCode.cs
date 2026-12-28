using QRCoder;

namespace Baudorf.Crm.Services.App;

public static class QrCode
{
    /// <summary>QR-Code als SVG ohne Rand, füllt den Platz, den ihm die Seite gibt.</summary>
    public static string Svg(string text)
    {
        using var g = new QRCodeGenerator();
        using var daten = g.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
        return new SvgQRCode(daten).GetGraphic(6, "#1C1A17", "#FFFFFF", drawQuietZones: false, SvgQRCode.SizingMode.ViewBoxAttribute);
    }
}
