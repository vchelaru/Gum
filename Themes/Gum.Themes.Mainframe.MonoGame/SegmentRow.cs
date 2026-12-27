using System;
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
/// A row of equal segments: the cells of a progress bar, or a dashed line. The number of segments follows the size, and
/// every edge lands on a whole pixel.
/// </summary>
internal sealed class SegmentRow : ContainerRuntime
{
    // Shape of a progress bar cell, relative to the bar's height.
    private const float CellPitchToHeight = 0.85f;
    private const float CellGapToHeight = 0.15f;

    private enum SegmentKind { Dash, UnlitCell, LitCell }

    private readonly List<RectangleRuntime> _segments = new List<RectangleRuntime>();
    private readonly SegmentKind _kind;
    // Only for dashes. Cells follow the row's height.
    private readonly float _dashPitch;
    private readonly float _dashGap;
    private Color _color;

    private SegmentRow(string name, SegmentKind kind, Color color, float dashPitch = 0, float dashGap = 0)
    {
        Name = name;
        _kind = kind;
        _color = color;
        _dashPitch = dashPitch;
        _dashGap = dashGap;
        HasEvents = false;
        Width = 0;
        WidthUnits = DimensionUnitType.RelativeToParent;
        Height = 0;
        HeightUnits = DimensionUnitType.RelativeToParent;
        SizeChanged += (_, _) => PlaceSegments();
    }

    /// <summary>Solid dashes of a fixed length across the parent.</summary>
    public static SegmentRow Dashes(string name, float pitch, float gap, Color color) =>
        new SegmentRow(name, SegmentKind.Dash, color, pitch, gap);

    /// <summary>The outlined cells of a progress bar, across the parent. A taller bar has wider cells.</summary>
    public static SegmentRow UnlitCells(string name, Color color) =>
        new SegmentRow(name, SegmentKind.UnlitCell, color);

    /// <summary>
    /// Solid cells on top of <see cref="UnlitCells"/>. The row's own width says how far the bar is filled, and every cell
    /// that width reaches is lit whole.
    /// </summary>
    public static SegmentRow LitCells(string name, Color color) =>
        new SegmentRow(name, SegmentKind.LitCell, color);

    /// <summary>The color of every segment.</summary>
    public Color Color
    {
        get => _color;
        set
        {
            _color = value;
            foreach (RectangleRuntime segment in _segments)
            {
                ApplyColor(segment);
            }
        }
    }

    private void ApplyColor(RectangleRuntime segment)
    {
        if (_kind == SegmentKind.UnlitCell)
        {
            MainframeShapes.MakeOutline(segment, _color);
        }
        else
        {
            MainframeShapes.MakeSolid(segment, _color);
        }
    }

    private void PlaceSegments()
    {
        float filledWidth = AbsoluteWidth;
        // Lit cells share the grid of the unlit cells behind them, which spans the parent.
        float width = _kind == SegmentKind.LitCell && Parent != null ? Parent.AbsoluteWidth : filledWidth;
        float gap = _dashGap;
        float pitch = _dashPitch;
        if (_kind != SegmentKind.Dash)
        {
            gap = MathF.Max(1, MathF.Round(AbsoluteHeight * CellGapToHeight));
            pitch = MathF.Max(gap + 1, AbsoluteHeight * CellPitchToHeight);
        }
        int count = Math.Max(1, (int)MathF.Round((width + gap) / pitch));

        while (_segments.Count < count)
        {
            RectangleRuntime segment = MainframeShapes.Block(_color, 0, 0, 0, 0, "Segment");
            segment.HeightUnits = DimensionUnitType.RelativeToParent;
            ApplyColor(segment);
            _segments.Add(segment);
            AddChild(segment);
        }

        for (int i = 0; i < _segments.Count; i++)
        {
            RectangleRuntime segment = _segments[i];
            float left = MathF.Round(i * (width + gap) / count);
            float nextLeft = MathF.Round((i + 1) * (width + gap) / count);
            segment.Visible = i < count && left < filledWidth;
            segment.X = left;
            segment.Width = nextLeft - gap - left;
        }
    }
}
