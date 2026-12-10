using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using Gum.Converters;
using Gum.DataTypes;
using Gum.Renderables;
using RenderingLibrary.Graphics;

namespace Gum.Wireframe.Editors;

/// <summary>The gradient variables of a shape, with the shape's unrotated size.</summary>
public readonly record struct GradientGuideInput(
    GradientType Type,
    float Width,
    float Height,
    float X1, GeneralUnitType X1Units,
    float Y1, GeneralUnitType Y1Units,
    float X2, GeneralUnitType X2Units,
    float Y2, GeneralUnitType Y2Units,
    float InnerRadius, DimensionUnitType InnerRadiusUnits,
    float OuterRadius, DimensionUnitType OuterRadiusUnits)
{
    public static GradientGuideInput From(RenderableShapeBase shape) => new GradientGuideInput(
        shape.GradientType, shape.Width, shape.Height,
        shape.GradientX1, shape.GradientX1Units,
        shape.GradientY1, shape.GradientY1Units,
        shape.GradientX2, shape.GradientX2Units,
        shape.GradientY2, shape.GradientY2Units,
        shape.GradientInnerRadius, shape.GradientInnerRadiusUnits,
        shape.GradientOuterRadius, shape.GradientOuterRadiusUnits);
}

/// <summary>A straight piece of a guide, in the shape's local (unrotated, top-left origin) space.</summary>
public readonly record struct GuideSegment(Vector2 Start, Vector2 End);

/// <summary>
/// A piece of a guide circle: angles in radians in local space, measured from +X toward +Y (down).
/// </summary>
public readonly record struct GuideArc(float StartRadians, float SweepRadians);

/// <summary>
/// What the canvas shows for one shape's gradient, all in the shape's local space. Points, the connector
/// and the circles are drawn in full even past the shape's bounds; only the offset line is cut to them.
/// </summary>
public sealed class GradientGuide
{
    public bool IsLinear { get; init; }

    /// <summary>Linear: point 1 (X1/Y1). Radial: the center.</summary>
    public Vector2 Point1 { get; init; }
    public bool IsPoint1Highlighted { get; init; }

    /// <summary>Linear only: point 2 (X2/Y2).</summary>
    public Vector2 Point2 { get; init; }
    public bool IsPoint2Highlighted { get; init; }

    /// <summary>Linear only: whether the arrow toward point 2 shows (the points differ).</summary>
    public bool IsArrowShown { get; init; }

    public float InnerRadius { get; init; }
    public float OuterRadius { get; init; }
    public bool IsInnerHighlighted { get; init; }
    public bool IsOuterHighlighted { get; init; }

    /// <summary>
    /// The highlighted field's measurement line: an offset from its reference edge (cut to the bounds, null
    /// when entirely outside), or a radius (drawn in full).
    /// </summary>
    public GuideSegment? DetailLine { get; init; }

    /// <summary>Whether <see cref="DetailLine"/> is an X or Y offset line (drawn like the origin display's) rather than a radius.</summary>
    public bool IsDetailLineOffset { get; init; }

    public string? DetailText { get; init; }

    /// <summary>
    /// The line the detail text follows, in local space: the offset line inside the bounds (or all of it when
    /// it lies wholly outside), or the radius line.
    /// </summary>
    public GuideSegment DetailTextLine { get; init; }

    /// <summary>The middle of <see cref="DetailTextLine"/>, where the detail text goes when all of it is on screen.</summary>
    public Vector2 DetailTextAnchor => GradientGuideLayout.Middle(DetailTextLine);
}

/// <summary>
/// Works out the gradient guides for the canvas from a shape's gradient variables and the Variables tab
/// fields being hovered or focused, using the runtime's own unit math
/// (<see cref="RenderableShapeBase.ResolveGradientPosition"/>, <see cref="RenderableShapeBase.ResolveRadius"/>).
/// </summary>
public static class GradientGuideLayout
{
    public const string UseGradient = "UseGradient";
    public const string GradientType = "GradientType";
    public const string GradientX1 = "GradientX1";
    public const string GradientY1 = "GradientY1";
    public const string GradientX2 = "GradientX2";
    public const string GradientY2 = "GradientY2";
    public const string GradientInnerRadius = "GradientInnerRadius";
    public const string GradientOuterRadius = "GradientOuterRadius";

    /// <summary>
    /// The Variables tab fields that show the guides, in the order the detail layer picks from when two
    /// are highlighted at once (one hovered, one focused).
    /// </summary>
    public static IReadOnlyList<string> FieldNames { get; } = new[]
    {
        GradientX1, GradientX1 + "Units",
        GradientY1, GradientY1 + "Units",
        GradientX2, GradientX2 + "Units",
        GradientY2, GradientY2 + "Units",
        GradientInnerRadius, GradientInnerRadius + "Units",
        GradientOuterRadius, GradientOuterRadius + "Units",
        UseGradient, GradientType,
    };

    /// <summary>The guides for <paramref name="input"/> while <paramref name="highlightedFields"/> are hovered or focused.</summary>
    public static GradientGuide Create(GradientGuideInput input, IReadOnlyCollection<string> highlightedFields)
    {
        float width = input.Width;
        float height = input.Height;
        Vector2 point1 = new Vector2(
            RenderableShapeBase.ResolveGradientPosition(input.X1, input.X1Units, width),
            RenderableShapeBase.ResolveGradientPosition(input.Y1, input.Y1Units, height));

        string? detailField = null;
        foreach (string field in FieldNames)
        {
            if (Contains(highlightedFields, field))
            {
                detailField = WithoutUnits(field);
                break;
            }
        }

        bool IsHighlighted(string field) => Contains(highlightedFields, field) || Contains(highlightedFields, field + "Units");

        if (input.Type == global::RenderingLibrary.Graphics.GradientType.Linear)
        {
            Vector2 point2 = new Vector2(
                RenderableShapeBase.ResolveGradientPosition(input.X2, input.X2Units, width),
                RenderableShapeBase.ResolveGradientPosition(input.Y2, input.Y2Units, height));

            GuideSegment? detailLine = null;
            string? detailText = null;
            GuideSegment textLine = default;
            switch (detailField)
            {
                case GradientX1:
                    (detailLine, detailText, textLine) = HorizontalOffset(point1, input.X1, input.X1Units, width, height);
                    break;
                case GradientY1:
                    (detailLine, detailText, textLine) = VerticalOffset(point1, input.Y1, input.Y1Units, width, height);
                    break;
                case GradientX2:
                    (detailLine, detailText, textLine) = HorizontalOffset(point2, input.X2, input.X2Units, width, height);
                    break;
                case GradientY2:
                    (detailLine, detailText, textLine) = VerticalOffset(point2, input.Y2, input.Y2Units, width, height);
                    break;
            }

            return new GradientGuide
            {
                IsLinear = true,
                Point1 = point1,
                IsPoint1Highlighted = IsHighlighted(GradientX1) || IsHighlighted(GradientY1),
                Point2 = point2,
                IsPoint2Highlighted = IsHighlighted(GradientX2) || IsHighlighted(GradientY2),
                IsArrowShown = point1 != point2,
                DetailLine = detailLine,
                IsDetailLineOffset = true,
                DetailText = detailText,
                DetailTextLine = textLine,
            };
        }
        else
        {
            float innerRadius = RenderableShapeBase.ResolveRadius(input.InnerRadius, input.InnerRadiusUnits, width);
            float outerRadius = RenderableShapeBase.ResolveGradientOuterRadius(input.OuterRadius, input.OuterRadiusUnits, width);

            GuideSegment? detailLine = null;
            string? detailText = null;
            GuideSegment textLine = default;
            bool isOffset = true;
            switch (detailField)
            {
                case GradientX1:
                    (detailLine, detailText, textLine) = HorizontalOffset(point1, input.X1, input.X1Units, width, height);
                    break;
                case GradientY1:
                    (detailLine, detailText, textLine) = VerticalOffset(point1, input.Y1, input.Y1Units, width, height);
                    break;
                case GradientInnerRadius:
                    (detailLine, detailText, textLine) = RadiusLine(point1, innerRadius,
                        RadiusText(input.InnerRadius, input.InnerRadiusUnits, innerRadius, isFallback: false));
                    isOffset = false;
                    break;
                case GradientOuterRadius:
                    bool isFallback = RenderableShapeBase.ResolveRadius(input.OuterRadius, input.OuterRadiusUnits, width) <= 0;
                    (detailLine, detailText, textLine) = RadiusLine(point1, outerRadius,
                        RadiusText(input.OuterRadius, input.OuterRadiusUnits, outerRadius, isFallback));
                    isOffset = false;
                    break;
            }

            return new GradientGuide
            {
                IsLinear = false,
                Point1 = point1,
                IsPoint1Highlighted = IsHighlighted(GradientX1) || IsHighlighted(GradientY1),
                InnerRadius = innerRadius,
                OuterRadius = outerRadius,
                IsInnerHighlighted = IsHighlighted(GradientInnerRadius),
                IsOuterHighlighted = IsHighlighted(GradientOuterRadius),
                DetailLine = detailLine,
                IsDetailLineOffset = isOffset,
                DetailText = detailText,
                DetailTextLine = textLine,
            };
        }
    }

    #region Labels

    private static (GuideSegment?, string, GuideSegment) HorizontalOffset(Vector2 point, float value, GeneralUnitType units, float width, float height)
    {
        float referenceX = units switch
        {
            GeneralUnitType.PixelsFromMiddle => width / 2,
            GeneralUnitType.PixelsFromLarge => width,
            _ => 0,
        };
        GuideSegment offset = new GuideSegment(new Vector2(referenceX, point.Y), point);
        GuideSegment? line = ClipSegment(offset, width, height);
        return (line, PositionText(value, units, point.X, isX: true), line ?? offset);
    }

    private static (GuideSegment?, string, GuideSegment) VerticalOffset(Vector2 point, float value, GeneralUnitType units, float width, float height)
    {
        float referenceY = units switch
        {
            GeneralUnitType.PixelsFromMiddle => height / 2,
            GeneralUnitType.PixelsFromLarge => height,
            _ => 0,
        };
        GuideSegment offset = new GuideSegment(new Vector2(point.X, referenceY), point);
        GuideSegment? line = ClipSegment(offset, width, height);
        return (line, PositionText(value, units, point.Y, isX: false), line ?? offset);
    }

    private static (GuideSegment?, string, GuideSegment) RadiusLine(Vector2 center, float radius, string text)
    {
        GuideSegment line = new GuideSegment(center, center + new Vector2(radius, 0));
        return (line, text, line);
    }

    internal static Vector2 Middle(GuideSegment segment) => (segment.Start + segment.End) / 2;

    /// <summary>The label for a gradient X or Y value, naming the edge it is measured from.</summary>
    public static string PositionText(float value, GeneralUnitType units, float resolved, bool isX)
    {
        string number = Format(value);
        return units switch
        {
            GeneralUnitType.PixelsFromSmall => $"{number} px from {(isX ? "left" : "top")}",
            GeneralUnitType.PixelsFromMiddle => $"{number} px from center",
            GeneralUnitType.PixelsFromLarge => $"{number} px from {(isX ? "right" : "bottom")}",
            GeneralUnitType.Percentage => $"{number}% of {(isX ? "width" : "height")} ({Format(resolved)} px)",
            _ => $"{number} px",
        };
    }

    /// <summary>The label for a radius value; <paramref name="isFallback"/> marks the 100 px default for an unset outer radius.</summary>
    public static string RadiusText(float value, DimensionUnitType units, float resolved, bool isFallback)
    {
        if (isFallback)
        {
            return $"{Format(resolved)} px (default)";
        }
        string number = Format(value);
        return units switch
        {
            DimensionUnitType.PercentageOfParent => $"{number}% of width ({Format(resolved)} px)",
            DimensionUnitType.RelativeToParent => $"width + {number} ({Format(resolved)} px)",
            _ => $"{number} px",
        };
    }

    private static string Format(float value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    #endregion

    #region Clipping

    /// <summary>The part of <paramref name="segment"/> inside 0..width, 0..height (Liang-Barsky), or null when none is.</summary>
    /// <summary>The part of <paramref name="segment"/> inside the rectangle from <paramref name="min"/> to <paramref name="max"/>, or null.</summary>
    public static GuideSegment? ClipSegment(GuideSegment segment, Vector2 min, Vector2 max)
    {
        GuideSegment? clipped = ClipSegment(new GuideSegment(segment.Start - min, segment.End - min), max.X - min.X, max.Y - min.Y);
        return clipped is { } part ? new GuideSegment(part.Start + min, part.End + min) : null;
    }

    public static GuideSegment? ClipSegment(GuideSegment segment, float width, float height)
    {
        Vector2 start = segment.Start;
        Vector2 delta = segment.End - start;
        float enter = 0;
        float exit = 1;

        bool Clip(float p, float q)
        {
            if (p == 0)
            {
                return q >= 0;
            }
            float t = q / p;
            if (p < 0)
            {
                if (t > exit) return false;
                if (t > enter) enter = t;
            }
            else
            {
                if (t < enter) return false;
                if (t < exit) exit = t;
            }
            return true;
        }

        if (Clip(-delta.X, start.X) && Clip(delta.X, width - start.X) &&
            Clip(-delta.Y, start.Y) && Clip(delta.Y, height - start.Y))
        {
            if (exit < enter || (exit == enter && delta != Vector2.Zero))
            {
                return null;
            }
            return new GuideSegment(start + delta * enter, start + delta * exit);
        }
        return null;
    }

    /// <summary>
    /// Splits <paramref name="arcs"/> into dashes <paramref name="dashLength"/> long with
    /// <paramref name="gapLength"/> gaps, measured along a circle of <paramref name="radius"/>.
    /// </summary>
    public static List<GuideArc> SplitIntoDashes(IReadOnlyList<GuideArc> arcs, float radius, float dashLength, float gapLength)
    {
        List<GuideArc> dashes = new List<GuideArc>();
        if (radius <= 0 || dashLength <= 0)
        {
            return dashes;
        }
        float dashAngle = dashLength / radius;
        float stepAngle = (dashLength + Math.Max(0, gapLength)) / radius;
        foreach (GuideArc arc in arcs)
        {
            float end = arc.StartRadians + arc.SweepRadians;
            for (float start = arc.StartRadians; start < end; start += stepAngle)
            {
                dashes.Add(new GuideArc(start, Math.Min(dashAngle, end - start)));
            }
        }
        return dashes;
    }

    #endregion

    private static bool Contains(IReadOnlyCollection<string> fields, string field)
    {
        foreach (string item in fields)
        {
            if (item == field)
            {
                return true;
            }
        }
        return false;
    }

    private static string WithoutUnits(string field) =>
        field.EndsWith("Units", StringComparison.Ordinal) ? field.Substring(0, field.Length - "Units".Length) : field;
}
