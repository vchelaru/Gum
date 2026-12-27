using Gum.Forms.DefaultVisuals.V3;
#if RAYLIB
using Raylib_cs;
#elif SKIA
using Color = SkiaSharp.SKColor;
#else
using Microsoft.Xna.Framework;
#endif

namespace Gum.Themes.Mainframe;

/// <summary>
/// The Mainframe theme's colors and text settings. Change <see cref="ActiveStyle"/>'s
/// <see cref="Colors"/> or <see cref="Text"/> before calling <see cref="MainframeTheme.Apply()"/> to restyle the theme.
/// </summary>
public class MainframeStyling
{
    /// <summary>The styling every Mainframe visual reads.</summary>
    public static MainframeStyling ActiveStyle { get; private set; } = new();

    /// <summary>The theme's colors.</summary>
    public MainframeColors Colors { get; } = new();

    /// <summary>The theme's font family and size.</summary>
    public MainframeText Text { get; } = new();
}

/// <summary>
/// The Mainframe palette: one amber hue at several brightnesses on near-black. A control that is active or selected
/// swaps the two (an amber block with dark text).
/// </summary>
public class MainframeColors
{
    /// <summary>Page background, for clearing the screen behind the controls (<c>#120900</c>).</summary>
    public Color Background { get; set; } = new Color(18, 9, 0);

    /// <summary>Fill of fields, lists and windows (<c>#1A0D00</c>).</summary>
    public Color Surface1 { get; set; } = new Color(26, 13, 0);

    /// <summary>Fill of a hovered row and of title bars (<c>#2A1700</c>).</summary>
    public Color Surface2 { get; set; } = new Color(42, 23, 0);

    /// <summary>Outlines and separators at rest (<c>#7A4D10</c>).</summary>
    public Color Border { get; set; } = new Color(122, 77, 16);

    /// <summary>Outlines while hovered (<c>#B87A20</c>).</summary>
    public Color BorderHover { get; set; } = new Color(184, 122, 32);

    /// <summary>The amber of solid blocks, focus outlines and marks (<c>#FFB23E</c>).</summary>
    public Color Accent { get; set; } = new Color(255, 178, 62);

    /// <summary>Solid blocks while hovered, and the row with keyboard focus (<c>#FFE0A0</c>).</summary>
    public Color AccentHover { get; set; } = new Color(255, 224, 160);

    /// <summary>Solid blocks while pressed (<c>#B87A20</c>).</summary>
    public Color AccentPressed { get; set; } = new Color(184, 122, 32);

    /// <summary>Text on the dark surfaces (<c>#FFB23E</c>).</summary>
    public Color Text { get; set; } = new Color(255, 178, 62);

    /// <summary>Text on a solid amber block (<c>#1A0D00</c>).</summary>
    public Color InverseText { get; set; } = new Color(26, 13, 0);

    /// <summary>Secondary text (<c>#B87A20</c>).</summary>
    public Color Muted { get; set; } = new Color(184, 122, 32);

    /// <summary>Placeholder text. A dimmed <see cref="Text"/>.</summary>
    public Color Placeholder => Text.Adjust(-42f);

    /// <summary>
    /// Highlight behind selected text in a TextBox. A dimmed <see cref="Accent"/>, because the selected text keeps its
    /// color.
    /// </summary>
    public Color TextSelection => Accent.Adjust(-58f);

    /// <summary>Fill of a disabled control. Same as <see cref="Background"/>.</summary>
    public Color DisabledFill => Background;

    /// <summary>Outline and marks of a disabled control. A dimmed <see cref="Border"/>.</summary>
    public Color DisabledBorder => Border.Adjust(-25f);

    /// <summary>Text of a disabled control. A dimmed <see cref="Text"/>.</summary>
    public Color DisabledText => Text.Adjust(-42f);

    /// <summary>Same as <see cref="Text"/>. <see cref="MainframeTheme.Apply()"/> copies it to the V3 styling, which Label reads.</summary>
    public Color TextPrimary => Text;

    /// <summary>Same as <see cref="Muted"/>. <see cref="MainframeTheme.Apply()"/> copies it to the V3 styling.</summary>
    public Color TextMuted => Muted;

    /// <summary>Same as <see cref="Surface1"/>. <see cref="MainframeTheme.Apply()"/> copies it to the V3 styling.</summary>
    public Color Primary => Surface1;
}

/// <summary>The Mainframe theme's font selection.</summary>
public class MainframeText
{
    /// <summary>
    /// Font family of every control. Defaults to the bundled Share Tech Mono; any family registered with Gum works.
    /// </summary>
    public string FontFamily { get; set; } = MainframeTheme.BundledFontFamily;

    /// <summary>Default text size.</summary>
    public int FontSize { get; set; } = 16;
}
