using Gum.Converters;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Wireframe;
#if RAYLIB
using Raylib_cs;
#elif SKIA
using Color = SkiaSharp.SKColor;
#else
using Microsoft.Xna.Framework;
#endif
using RenderingLibrary.Graphics;

namespace Gum.Themes.Mainframe;

/// <summary>
/// Builds the shapes the theme's visuals are drawn from. Every rectangle has square corners, and unless a method
/// says otherwise a shape is centered on its parent and follows its size.
/// </summary>
internal static class MainframeShapes
{
    /// <summary>A solid rectangle that fills its parent.</summary>
    public static RectangleRuntime Fill(Color color, string name = "Fill")
    {
        RectangleRuntime rect = new RectangleRuntime { Name = name };
        Stretch(rect, extraSize: 0f);
        MakeSolid(rect, color);
        return rect;
    }

    /// <summary>A 1px outline that follows its parent's edge.</summary>
    public static RectangleRuntime Border(Color color, string name = "Border")
    {
        RectangleRuntime rect = new RectangleRuntime { Name = name };
        Stretch(rect, extraSize: 0f);
        MakeOutline(rect, color);
        return rect;
    }

    /// <summary>
    /// A hidden 1px outline <paramref name="inset"/> pixels outside its parent. The gap keeps it visible around a
    /// solid amber block.
    /// </summary>
    public static RectangleRuntime FocusRing(Color color, float inset = 3f, string name = "FocusRing")
    {
        RectangleRuntime ring = new RectangleRuntime { Name = name };
        Stretch(ring, extraSize: inset * 2f);
        MakeOutline(ring, color);
        ring.Visible = false;
        return ring;
    }

    /// <summary>A solid rectangle with a fixed size and position inside its parent.</summary>
    public static RectangleRuntime Block(Color color, float x, float y, float width, float height, string name = "Block")
    {
        RectangleRuntime rect = new RectangleRuntime { Name = name };
        rect.X = x;
        rect.Y = y;
        rect.Width = width;
        rect.Height = height;
        rect.WidthUnits = DimensionUnitType.Absolute;
        rect.HeightUnits = DimensionUnitType.Absolute;
        MakeSolid(rect, color);
        return rect;
    }

    /// <summary>A fixed-size square centered vertically on its parent's left edge, for check boxes.</summary>
    public static void PlaceAtLeft(GraphicalUiElement shape, float x, float size)
    {
        shape.X = x;
        shape.Y = 0;
        shape.XUnits = GeneralUnitType.PixelsFromSmall;
        shape.YUnits = GeneralUnitType.PixelsFromMiddle;
        shape.XOrigin = HorizontalAlignment.Left;
        shape.YOrigin = VerticalAlignment.Center;
        shape.Width = size;
        shape.Height = size;
        shape.WidthUnits = DimensionUnitType.Absolute;
        shape.HeightUnits = DimensionUnitType.Absolute;
    }

    /// <summary>Makes a rectangle solid with square corners.</summary>
    public static void MakeSolid(RectangleRuntime rect, Color color)
    {
        rect.CornerRadius = 0;
        rect.IsFilled = true;
        rect.FillColor = color;
        rect.StrokeWidth = 0;
    }

    /// <summary>Makes a rectangle a 1px outline with square corners.</summary>
    public static void MakeOutline(RectangleRuntime rect, Color color)
    {
        rect.CornerRadius = 0;
        rect.IsFilled = false;
        rect.StrokeWidth = 1f;
        rect.StrokeWidthUnits = DimensionUnitType.Absolute;
        rect.StrokeColor = color;
    }

    /// <summary>
    /// Positions a shape centered on its parent and sized to the parent's dimensions
    /// plus <paramref name="extraSize"/> pixels per axis (0 = exactly the parent size;
    /// a positive value grows it past the parent, as a focus ring needs).
    /// </summary>
    private static void Stretch(GraphicalUiElement shape, float extraSize)
    {
        shape.X = 0;
        shape.Y = 0;
        shape.XUnits = GeneralUnitType.PixelsFromMiddle;
        shape.YUnits = GeneralUnitType.PixelsFromMiddle;
        shape.XOrigin = HorizontalAlignment.Center;
        shape.YOrigin = VerticalAlignment.Center;
        shape.Width = extraSize;
        shape.Height = extraSize;
        shape.WidthUnits = DimensionUnitType.RelativeToParent;
        shape.HeightUnits = DimensionUnitType.RelativeToParent;
    }
}
