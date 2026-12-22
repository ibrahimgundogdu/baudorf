using Microsoft.AspNetCore.Html;

namespace Baudorf.Auth.Pages.Shared;

/// <summary>Strich-Icons (24er Raster, currentColor) — inline, damit kein Icon-Font nötig ist.</summary>
public static class Icons
{
    private static HtmlString Svg(string paths) => new(
        $"""<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.4" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">{paths}</svg>""");

    public static HtmlString User => Svg("""<circle cx="12" cy="8.5" r="3.5"/><path d="M5 19.5c1.2-3.2 3.8-4.8 7-4.8s5.8 1.6 7 4.8"/>""");
    public static HtmlString Mail => Svg("""<rect x="3.5" y="5.5" width="17" height="13" rx="1.5"/><path d="M4 6.5l8 6 8-6"/>""");
    public static HtmlString Lock => Svg("""<rect x="5" y="10.5" width="14" height="9.5" rx="1.5"/><path d="M8 10.5V8a4 4 0 0 1 8 0v2.5"/>""");
    public static HtmlString Phone => Svg("""<rect x="7" y="3" width="10" height="18" rx="2"/><path d="M10.5 18h3"/>""");
    public static HtmlString Shield => Svg("""<path d="M12 3l7 3v5c0 4.5-3 8-7 10-4-2-7-5.5-7-10V6l7-3z"/>""");
    public static HtmlString Monitor => Svg("""<rect x="3" y="4.5" width="18" height="12" rx="1.5"/><path d="M8 20h8M12 16.5V20"/>""");
    public static HtmlString Check => Svg("""<path d="M5 12.5l4.5 4.5L19 7.5"/>""");
    public static HtmlString App => Svg("""<rect x="4" y="4" width="16" height="16" rx="3"/><path d="M9 12h6M12 9v6"/>""");
    public static HtmlString Search => Svg("""<circle cx="11" cy="11" r="6"/><path d="M20 20l-4.5-4.5"/>""");
    public static HtmlString Plus => Svg("""<path d="M12 5v14M5 12h14"/>""");
    public static HtmlString Key => Svg("""<circle cx="8" cy="15" r="3.5"/><path d="M10.5 12.5L19 4M16 7l2.5 2.5"/>""");
    public static HtmlString Trash => Svg("""<path d="M5 7h14M10 7V5h4v2M7 7l1 12h8l1-12"/>""");
}
