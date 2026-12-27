using System.Collections.Generic;
using Gum.DataTypes;
using Gum.GueDeriving;
#if RAYLIB
using Raylib_cs;
#elif SKIA
using Color = SkiaSharp.SKColor;
#else
using Microsoft.Xna.Framework;
#endif

namespace Gum.Themes.Mainframe;

/// <summary>
/// A small stepped icon built from solid blocks, so a check mark or an arrow needs neither a texture nor an icon font.
/// </summary>
internal sealed class PixelIcon : ContainerRuntime
{
    private readonly List<RectangleRuntime> _blocks = new List<RectangleRuntime>();

    private PixelIcon(string name, float width, float height, Color color, (float X, float Y, float Width, float Height)[] blocks)
    {
        Name = name;
        HasEvents = false;
        Width = width;
        Height = height;
        WidthUnits = DimensionUnitType.Absolute;
        HeightUnits = DimensionUnitType.Absolute;
        foreach ((float x, float y, float blockWidth, float blockHeight) in blocks)
        {
            RectangleRuntime block = MainframeShapes.Block(color, x, y, blockWidth, blockHeight);
            _blocks.Add(block);
            AddChild(block);
        }
    }

    /// <summary>The color of every block.</summary>
    public Color Color
    {
        get => _blocks[0].FillColor;
        set
        {
            foreach (RectangleRuntime block in _blocks)
            {
                block.FillColor = value;
            }
        }
    }

    /// <summary>A 10x10 check mark.</summary>
    public static PixelIcon Check(string name, Color color) => new PixelIcon(name, 10, 10, color, new (float, float, float, float)[]
    {
        (0, 4, 2, 4), (2, 6, 2, 4), (4, 4, 2, 4), (6, 2, 2, 4), (8, 0, 2, 4),
    });

    /// <summary>A 10x6 arrow pointing down.</summary>
    public static PixelIcon ArrowDown(string name, Color color) => new PixelIcon(name, 10, 6, color, new (float, float, float, float)[]
    {
        (0, 0, 10, 2), (2, 2, 6, 2), (4, 4, 2, 2),
    });

    /// <summary>A 6x10 arrow pointing right.</summary>
    public static PixelIcon ArrowRight(string name, Color color) => new PixelIcon(name, 6, 10, color, new (float, float, float, float)[]
    {
        (0, 0, 2, 10), (2, 2, 2, 6), (4, 4, 2, 2),
    });
}
