using System.Globalization;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Baudorf.Web.Models;

/// <summary>
/// Bindet decimal/double/float kulturunabhängig.
///
/// Hintergrund: Browser senden &lt;input type="number"&gt; IMMER mit Punkt ("18.5"),
/// unabhängig von der Spracheinstellung. Die Seite läuft aber mit Kultur "de", in der
/// der Punkt ein Tausendertrennzeichen ist — der Standard-Binder machte daraus 185.
/// (Faktor 20,7 wurde als 207 gespeichert, Wohnfläche 420,5 als 4205.)
///
/// Reihenfolge: zuerst invariant (Punkt = Dezimaltrenner), sonst aktuelle Kultur
/// (z. B. "20,7" oder "1.250.000" aus einem Textfeld).
/// </summary>
public sealed class InvariantNumberModelBinder : IModelBinder
{
    public Task BindModelAsync(ModelBindingContext ctx)
    {
        var result = ctx.ValueProvider.GetValue(ctx.ModelName);
        if (result == ValueProviderResult.None) return Task.CompletedTask;

        ctx.ModelState.SetModelValue(ctx.ModelName, result);
        var raw = result.FirstValue?.Trim();

        var type = Nullable.GetUnderlyingType(ctx.ModelType) ?? ctx.ModelType;
        if (string.IsNullOrEmpty(raw))
        {
            // Leeres Feld: bei nullable → null; bei Pflicht-Werttyp entscheidet die Validierung.
            if (Nullable.GetUnderlyingType(ctx.ModelType) is not null)
                ctx.Result = ModelBindingResult.Success(null);
            return Task.CompletedTask;
        }

        if (TryParse(raw, type, CultureInfo.InvariantCulture, out var value)
            || TryParse(raw, type, CultureInfo.CurrentCulture, out value))
        {
            ctx.Result = ModelBindingResult.Success(value);
        }
        else
        {
            ctx.ModelState.TryAddModelError(ctx.ModelName, $"„{raw}“ ist keine gültige Zahl.");
        }
        return Task.CompletedTask;
    }

    private static bool TryParse(string raw, Type type, CultureInfo culture, out object? value)
    {
        const NumberStyles styles = NumberStyles.Float | NumberStyles.AllowThousands;
        value = null;
        // Invariant: Tausendertrenner NICHT erlauben, sonst wird "1,5" (deutsch) zu 15.
        var s = culture == CultureInfo.InvariantCulture ? NumberStyles.Float : styles;

        if (type == typeof(decimal) && decimal.TryParse(raw, s, culture, out var d)) { value = d; return true; }
        if (type == typeof(double) && double.TryParse(raw, s, culture, out var db)) { value = db; return true; }
        if (type == typeof(float) && float.TryParse(raw, s, culture, out var f)) { value = f; return true; }
        return false;
    }
}

public sealed class InvariantNumberModelBinderProvider : IModelBinderProvider
{
    private static readonly HashSet<Type> Types = [typeof(decimal), typeof(double), typeof(float)];

    public IModelBinder? GetBinder(ModelBinderProviderContext context)
    {
        var t = Nullable.GetUnderlyingType(context.Metadata.ModelType) ?? context.Metadata.ModelType;
        return Types.Contains(t) ? new InvariantNumberModelBinder() : null;
    }
}
