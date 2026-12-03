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

namespace Gum.Themes.ForestGlade;

/// <summary>
/// Forest Glade styled TabItem visual: a 2px-bordered rounded rectangle (CornerRadius=4) that is CanopyDeep when unselected and the button green when selected.
/// </summary>
public class TabItemVisual : BaseTabItemVisual
{
    internal const float CornerRadius = 4f;
    internal const float BorderThickness = 2f;

    private readonly RectangleRuntime _fill;

    public TabItemVisual(bool fullInstantiation = true, bool tryCreateFormsObject = true)
        : base(fullInstantiation, tryCreateFormsObject)
    {
        // Replace the base NineSlice with the theme's fill and border; the text is reparented last so it draws on top.
        Background.Parent = null;
        TextInstance.Parent = null;

        _fill = CreateFill("ForestGladeTabFill", ForestGladeStyling.ActiveStyle.Colors.CanopyDeep);
        AddChild(_fill);
        AddChild(CreateBorder("ForestGladeTabBorder"));
        AddChild(TextInstance);

        // The base visual's states derive every look (hover, pressed, disabled) from these colors.
        SelectedBackgroundColor = ForestGladeStyling.ActiveStyle.Colors.ButtonRestFillTop;
        SelectedForegroundColor = ForestGladeStyling.ActiveStyle.Colors.Text;
        UnselectedBackgroundColor = ForestGladeStyling.ActiveStyle.Colors.CanopyDeep;
        ForegroundColor = ForestGladeStyling.ActiveStyle.Colors.Text;
        // Disabled matches this theme's disabled RadioButton rather than a grayed copy.
        DisabledBackgroundColor = ForestGladeStyling.ActiveStyle.Colors.InputFillDisabled;
        DisabledForegroundColor = ForestGladeStyling.ActiveStyle.Colors.Disabled;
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
        shape.StrokeColor = ForestGladeStyling.ActiveStyle.Colors.Border;
        return shape;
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
}
