using Gum.GueDeriving;
#if RAYLIB
using Raylib_cs;
#elif SKIA
using Color = SkiaSharp.SKColor;
#else
using Microsoft.Xna.Framework;
#endif
using BaseScrollViewerVisual = Gum.Forms.DefaultVisuals.V3.ScrollViewerVisual;

namespace Gum.Themes.Mainframe;

/// <summary>Mainframe styled ScrollViewer visual: the same outlined panel as <see cref="ListBoxVisual"/>.</summary>
public class ScrollViewerVisual : BaseScrollViewerVisual
{
    private readonly RectangleRuntime _focusRing;
    private readonly RectangleRuntime _fill;
    private readonly RectangleRuntime _border;

    public ScrollViewerVisual(bool fullInstantiation = true, bool tryCreateFormsObject = true)
        : base(fullInstantiation, tryCreateFormsObject)
    {
        MainframeColors colors = MainframeStyling.ActiveStyle.Colors;
        Background.Parent = null;
        FocusedIndicator.Parent = null;
        ScrollAndClipContainer.Parent = null;

        _focusRing = MainframeShapes.FocusRing(colors.Accent);
        AddChild(_focusRing);
        _fill = MainframeShapes.Fill(colors.Surface1);
        AddChild(_fill);
        _border = MainframeShapes.Border(colors.Border);
        AddChild(_border);
        AddChild(ScrollAndClipContainer);

        // Keeps the scroll bar off the outline.
        VerticalScrollBarInstance.X = -1f;

        WireStates();
    }

    private void WireStates()
    {
        MainframeColors colors = MainframeStyling.ActiveStyle.Colors;
        States.Enabled.Apply = () => Apply(colors.Surface1, colors.Border, ring: false);
        States.Focused.Apply = () => Apply(colors.Surface1, colors.Accent, ring: true);
    }

    private void Apply(Color fill, Color border, bool ring)
    {
        _fill.FillColor = fill;
        _border.StrokeColor = border;
        _focusRing.Visible = ring;
    }
}
