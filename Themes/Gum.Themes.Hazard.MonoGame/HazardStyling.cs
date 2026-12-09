#if RAYLIB
using Raylib_cs;
#elif SKIA
using Color = SkiaSharp.SKColor;
#else
using Microsoft.Xna.Framework;
#endif
// Brings in ColorExtensions.Adjust (lighten/darken helper shipped with V3
// styling). Used below to COMPUTE derived state colors instead of
// hand-storing them.
using Gum.Forms.DefaultVisuals.V3;

namespace Gum.Themes.Hazard;

/// <summary>
/// Root of the Hazard theme's mutable per-theme styling. Mutate
/// <see cref="ActiveStyle"/>'s <see cref="Colors"/>/<see cref="Text"/> before calling
/// <see cref="HazardTheme.Apply"/> to restyle the theme without forking its source —
/// mirrors the "mutate before construct" ordering of Gum's own
/// <see cref="Gum.Forms.DefaultVisuals.V3.Styling.ActiveStyle"/>.
/// </summary>
public class HazardStyling
{
    /// <summary>
    /// The active Hazard styling instance. Get-only from outside this assembly so ordinary
    /// code can't construct a second instance and forget to activate it; still a settable
    /// property internally so a future theme-variant loader has a path to replace it.
    /// </summary>
    public static HazardStyling ActiveStyle { get; private set; } = new();

    public HazardColors Colors { get; } = new();
    public HazardText Text { get; } = new();
}

/// <summary>
/// The Hazard theme's color tokens - the one place colors are declared. Every
/// visual in this theme reads its colors from <see cref="HazardStyling.ActiveStyle"/>,
/// so a restyle touches one file.
///
/// Transcribed from the "Salvage" design (an industrial space-salvage HUD inspired
/// by Hardspace: Shipbreaker): signature hazard-yellow on warm near-black, muted
/// gold borders, olive header bands. The base tokens below map 1:1 to that design's
/// CSS custom properties (the <c>.sv</c> :root block); each keeps its
/// <c>--var #hex</c> comment so the mapping back to the mockup stays auditable.
/// Derived state colors are computed from the base tokens via
/// <see cref="ColorExtensions.Adjust"/>.
/// </summary>
public class HazardColors
{
    // ---- Palette: 8 swatches. The tool's Components/Hazard/Styles.gucx mirrors these names. ----

    /// <summary>Signature hazard yellow: accent fills, focus rings, checks, the selected row
    /// (<c>--acc</c>, <c>#F4C81A</c>).</summary>
    public Color Accent { get; set; } = new Color(244, 200, 26);

    /// <summary>Deep amber for a pressed accent element (<c>--accd</c>, <c>#C9A30C</c>).</summary>
    public Color AccentDark { get; set; } = new Color(201, 163, 12);

    /// <summary>Primary text, gold body and label text (<c>--txt</c>, <c>#E3B528</c>).</summary>
    public Color Text { get; set; } = new Color(227, 181, 40);

    /// <summary>Muted gold: placeholder text, dividers, hovered borders, quiet glyphs
    /// (<c>--mu</c>, <c>#786626</c>).</summary>
    public Color Muted { get; set; } = new Color(120, 102, 38);

    /// <summary>Default border, also hovered rows, the text selection highlight, disabled text and
    /// disabled accents (<c>--bd</c>, <c>#4A3F16</c>).</summary>
    public Color Border { get; set; } = new Color(74, 63, 22);

    /// <summary>Raised surface: control, field and panel fills, and disabled borders
    /// (<c>--s2</c>, <c>#1E1A0A</c>).</summary>
    public Color Raised { get; set; } = new Color(30, 26, 10);

    /// <summary>Near-black warm background: the app background, disabled fills, and the ink drawn
    /// on an accent-yellow fill (<c>--bg</c>, <c>#0A0A08</c>).</summary>
    public Color Background { get; set; } = new Color(10, 10, 8);

    /// <summary>Brighter accent for hover on an accent-filled element and for hovered text.</summary>
    public Color AccentHover => Accent.Adjust(+15f);

    // --- 4-token guardrail ---------------------------------------------------
    // Every theme's Apply() pushes these into V3.Styling.ActiveStyle.Colors for the stock,
    // un-subclassed V3 visuals (e.g. Label) Hazard leaves in place. Hazard already carries a
    // token named "Accent" that matches the guardrail name exactly, so only the other 3
    // need get-only aliases onto Hazard's real, settable tokens (Text/Muted/Raised) —
    // mutating those is reflected automatically, the same "reactivity is free" behavior as
    // any other derived color.

    /// <summary>Alias for <see cref="Text"/> — the guardrail-canonical name synced to <c>V3.Styling.ActiveStyle.Colors.TextPrimary</c>.</summary>
    public Color TextPrimary => Text;

    /// <summary>Alias for <see cref="Muted"/> — the guardrail-canonical name synced to <c>V3.Styling.ActiveStyle.Colors.TextMuted</c>.</summary>
    public Color TextMuted => Muted;

    /// <summary>Alias for <see cref="Raised"/> — the guardrail-canonical name synced to <c>V3.Styling.ActiveStyle.Colors.Primary</c>.</summary>
    public Color Primary => Raised;
}

/// <summary>
/// Font selection for the Hazard theme. Registration of the bundled TTF bytes is
/// separate (see <see cref="HazardTheme.RegisterBundledFonts"/>) — reassigning
/// these before <see cref="HazardTheme.Apply"/> only changes which
/// already-registered family visuals select.
/// </summary>
public class HazardText
{
    /// <summary>
    /// Family visuals use for body/control text. Defaults to the bundled
    /// Saira Condensed family.
    /// </summary>
    public string FontFamily { get; set; } = HazardTheme.BundledFontFamily;

    /// <summary>
    /// Family used for glyphs Saira Condensed doesn't cover (check marks,
    /// combo/scrollbar arrows — Dingbats and Geometric Shapes blocks). Defaults
    /// to the bundled DejaVu Sans Mono icon family.
    /// </summary>
    public string IconFontFamily { get; set; } = HazardTheme.BundledIconFontFamily;

    /// <summary>Default text size used by the theme (the design's <c>--fs: 15px</c>).</summary>
    public int FontSize { get; set; } = 15;
}
