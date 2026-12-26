using System.ComponentModel.DataAnnotations;

namespace Baudorf.Web.Models.Validation;

/// <summary>
/// Telefonnummer in den üblichen Schreibweisen, auch "0202 / 555-01 99" oder "+49 (0)202 555".
/// Das eingebaute [Phone] lehnt den in Deutschland verbreiteten Schrägstrich ab. Leer ist erlaubt.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class TelefonAttribute() : DataTypeAttribute(DataType.PhoneNumber)
{
    public override bool IsValid(object? value)
    {
        if (value is not string s || string.IsNullOrWhiteSpace(s)) return true;
        s = s.Trim();
        return s.All(c => char.IsAsciiDigit(c) || char.IsWhiteSpace(c) || "+()/-.–".Contains(c))
            && s.LastIndexOf('+') <= 0
            && s.Count(char.IsAsciiDigit) is >= 5 and <= 20;
    }
}
