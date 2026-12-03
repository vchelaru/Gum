using Gum.DataTypes;
using Gum.GueDeriving;
#if RAYLIB
using Raylib_cs;
#elif SKIA
using Color = SkiaSharp.SKColor;
#else
using Microsoft.Xna.Framework;
#endif
using BaseTabItemVisual = Gum.Forms.DefaultVisuals.V3.TabItemVisual;

namespace Gum.Themes.Meadow;

/// <summary>
/// Meadow styled TabItem visual: a soft rounded rectangle (CornerRadius=8) with a 2px PeachDark outline that is PeachLight when unselected and Blue (with white text) when selected.
/// </summary>
public class TabItemVisual : BaseTabItemVisual
{
    internal const float CornerRadius = 8f;
    internal const float BorderThickness = 2f;

    private readonly RectangleRuntime _fill;
    private readonly RectangleRuntime _focusRing;

    public TabItemVisual(bool fullInstantiation = true, bool tryCreateFormsObject = true)
        : base(fullInstantiation, tryCreateFormsObject)
    {
        // Replace the base NineSlice with the theme's fill and border; the text is reparented last so it draws on top.
        Background.Parent = null;
        TextInstance.Parent = null;
        FocusedIndicator.Parent = null;

        _focusRing = CreateFocusRing("MeadowTabFocusRing", MeadowStyling.ActiveStyle.Colors.SageFocusRing, inset: 2f, thickness: 3f);
        AddChild(_focusRing);

        _fill = CreateFill("MeadowTabFill", MeadowStyling.ActiveStyle.Colors.PeachLight);
        AddChild(_fill);
        AddChild(CreateBorder("MeadowTabBorder"));
        AddChild(TextInstance);

        // The base visual's states derive every look (hover, pressed, disabled) from these colors.
        SelectedBackgroundColor = MeadowStyling.ActiveStyle.Colors.Blue;
        SelectedForegroundColor = MeadowStyling.ActiveStyle.Colors.White;
        UnselectedBackgroundColor = MeadowStyling.ActiveStyle.Colors.PeachLight;
        ForegroundColor = MeadowStyling.ActiveStyle.Colors.TealDark;
        // Disabled matches this theme's disabled RadioButton rather than a grayed copy.
        DisabledBackgroundColor = MeadowStyling.ActiveStyle.Colors.Cream2;
        DisabledForegroundColor = MeadowStyling.ActiveStyle.Colors.DisabledInk;
        ApplyColors(UnselectedBackgroundColor, ForegroundColor);
    }

    // Shared with TabControlVisual so the strip and the content panel use one set of shapes.
    internal static RectangleRuntime CreateFill(string name, Color color)
    {
        RectangleRuntime shape = NewShape(name);
        shape.IsFilled = true;
        shape.FillColor = color;
        shape.StrokeWidth = 0;
        return shape;
    }

    internal static RectangleRuntime CreateBorder(string name)
    {
        RectangleRuntime shape = NewShape(name);
        shape.IsFilled = false;
        shape.StrokeWidth = BorderThickness;
        shape.StrokeWidthUnits = DimensionUnitType.Absolute;
        shape.StrokeColor = MeadowStyling.ActiveStyle.Colors.PeachDark;
        return shape;
    }

    // A ring just outside the tab, matching this theme's RadioButton focus ring.
    private static RectangleRuntime CreateFocusRing(string name, Color color, float inset, float thickness)
    {
        RectangleRuntime ring = NewShape(name);
        ring.XUnits = Gum.Converters.GeneralUnitType.PixelsFromMiddle;
        ring.YUnits = Gum.Converters.GeneralUnitType.PixelsFromMiddle;
        ring.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Center;
        ring.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
        ring.Width = inset * 2f;
        ring.Height = inset * 2f;
        ring.CornerRadius = CornerRadius + inset;
        ring.IsFilled = false;
        ring.StrokeWidth = thickness;
        ring.StrokeWidthUnits = DimensionUnitType.Absolute;
        ring.StrokeColor = color;
        ring.Visible = false;
        return ring;
    }

    private static RectangleRuntime NewShape(string name)
    {
        RectangleRuntime shape = new RectangleRuntime();
        shape.Name = name;
        shape.Width = 0;
        shape.Height = 0;
        shape.WidthUnits = DimensionUnitType.RelativeToParent;
        shape.HeightUnits = DimensionUnitType.RelativeToParent;
        shape.CornerRadius = CornerRadius;
        return shape;
    }

    /// <inheritdoc/>
    protected override void ApplyColors(Color background, Color foreground)
    {
        // The base constructor applies a state before this constructor has made the fill.
        if (_fill == null)
        {
            return;
        }
        _fill.FillColor = background;
        TextInstance.Color = foreground;
    }

    /// <inheritdoc/>
    protected override void ApplyFocus(bool isFocused)
    {
        // The base constructor applies a state before this constructor has made the ring.
        if (_focusRing == null)
        {
            return;
        }
        _focusRing.Visible = isFocused;
    }
}
