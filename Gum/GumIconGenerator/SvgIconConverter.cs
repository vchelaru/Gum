using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using SkiaSharp;

namespace GumIconGenerator;

/// <summary>Path data for one tone of an icon, in the 32x32 GumIcon box, and its fill rule.</summary>
public sealed record IconFigures(string Figures, bool IsEvenOdd);

/// <summary>An icon's primary tone and its optional lower-opacity secondary tone.</summary>
public sealed record IconGeometry(IconFigures? Primary, IconFigures? Secondary);

/// <summary>
/// Flattens an SVG icon into GumIcon geometry: every fill and stroke (widened to its outline, with
/// its caps, joins and dashes) of at least 95% opacity goes into the primary tone, the rest into the
/// secondary tone, each clipped by its clip paths and by the 2..30 live area of the 32x32 box. Colors
/// are ignored; the theme foreground replaces them. A viewBox other than 32x32 (Lucide's 24x24) is
/// scaled onto 1..31, which keeps a 1-unit-padded stroke icon's outer edge inside the live area.
/// </summary>
public static class SvgIconConverter
{
    private const float TargetSize = 32;
    private const float LiveAreaInset = 2;
    private const float ScaledMargin = 1;
    private const double PrimaryOpacity = 0.95;

    private static readonly string[] Shapes = { "path", "rect", "circle", "ellipse", "line", "polyline", "polygon" };

    /// <summary>Converts the SVG text <paramref name="svg"/>.</summary>
    public static IconGeometry Convert(string svg)
    {
        XElement root = XDocument.Parse(svg).Root ?? throw new FormatException("The SVG has no root element.");
        Dictionary<string, XElement> clipPaths = root.Descendants()
            .Where(element => element.Name.LocalName == "clipPath" && element.Attribute("id") != null)
            .ToDictionary(element => element.Attribute("id")!.Value);

        float[] viewBox = ParseViewBox(root);
        SKMatrix toTarget = SKMatrix.Identity;
        if (viewBox[0] != 0 || viewBox[1] != 0 || viewBox[2] != TargetSize || viewBox[3] != TargetSize)
        {
            float scale = (TargetSize - 2 * ScaledMargin) / Math.Max(viewBox[2], viewBox[3]);
            toTarget = SKMatrix.CreateScaleTranslation(scale, scale, ScaledMargin - viewBox[0] * scale, ScaledMargin - viewBox[1] * scale);
        }

        List<SKPath> primary = new List<SKPath>();
        List<SKPath> secondary = new List<SKPath>();
        using SKPathBuilder liveAreaBuilder = new SKPathBuilder();
        liveAreaBuilder.AddRect(SKRect.Create(LiveAreaInset, LiveAreaInset, TargetSize - 2 * LiveAreaInset, TargetSize - 2 * LiveAreaInset));
        using SKPath liveArea = liveAreaBuilder.Detach();
        Walk(root, toTarget, clip: liveArea, opacity: 1, clipPaths, primary, secondary);

        return new IconGeometry(Union(primary), Union(secondary));
    }

    private static void Walk(XElement element, SKMatrix parentWorld, SKPath clip, double opacity,
        Dictionary<string, XElement> clipPaths, List<SKPath> primary, List<SKPath> secondary)
    {
        string name = element.Name.LocalName;
        if (name is "defs" or "clipPath" or "mask" or "title" or "desc")
        {
            return;
        }

        SKMatrix world = Attr(element, "transform") is { } transform ? parentWorld.PreConcat(ParseTransform(transform)) : parentWorld;
        double elementOpacity = opacity * ParseOpacity(Attr(element, "opacity"));

        SKPath? ownedClip = null;
        if (Attr(element, "clip-path") is { } clipReference && ClipId(clipReference) is { } id && clipPaths.TryGetValue(id, out XElement? clipElement))
        {
            using SKPath region = ClipRegion(clipElement, world);
            ownedClip = clip.Op(region, SKPathOp.Intersect) ?? new SKPath();
            clip = ownedClip;
        }

        try
        {
            if (Shapes.Contains(name))
            {
                AddShape(element, world, clip, elementOpacity, primary, secondary);
            }
            foreach (XElement child in element.Elements())
            {
                Walk(child, world, clip, elementOpacity, clipPaths, primary, secondary);
            }
        }
        finally
        {
            ownedClip?.Dispose();
        }
    }

    private static void AddShape(XElement element, SKMatrix world, SKPath clip, double opacity, List<SKPath> primary, List<SKPath> secondary)
    {
        using SKPath? local = ToPath(element);
        if (local == null)
        {
            return;
        }

        string fill = Inherited(element, "fill") ?? "black";
        if (fill != "none")
        {
            double alpha = opacity * ParseOpacity(Inherited(element, "fill-opacity")) * ColorAlpha(fill);
            if (alpha > 0)
            {
                using SKPath filled = new SKPath(local);
                filled.FillType = Inherited(element, "fill-rule") == "evenodd" ? SKPathFillType.EvenOdd : SKPathFillType.Winding;
                filled.Transform(world);
                AddRegion(filled, clip, alpha >= PrimaryOpacity ? primary : secondary);
            }
        }

        string stroke = Inherited(element, "stroke") ?? "none";
        float strokeWidth = ParseFloat(Inherited(element, "stroke-width") ?? "1");
        if (stroke != "none" && strokeWidth > 0)
        {
            double alpha = opacity * ParseOpacity(Inherited(element, "stroke-opacity")) * ColorAlpha(stroke);
            if (alpha > 0)
            {
                using SKPaint pen = CreatePen(element, strokeWidth);
                using SKPathBuilder outlineBuilder = new SKPathBuilder();
                // Widened in the shape's own space, so dashes and widths follow its transform.
                pen.GetFillPath(local, outlineBuilder, 8);
                using SKPath outline = outlineBuilder.Detach();
                outline.Transform(world);
                AddRegion(outline, clip, alpha >= PrimaryOpacity ? primary : secondary);
            }
        }
    }

    private static SKPaint CreatePen(XElement element, float strokeWidth)
    {
        SKPaint pen = new SKPaint
        {
            Style = SKPaintStyle.Stroke,
            StrokeWidth = strokeWidth,
            StrokeMiter = ParseFloat(Inherited(element, "stroke-miterlimit") ?? "4"),
            StrokeCap = Inherited(element, "stroke-linecap") switch
            {
                "round" => SKStrokeCap.Round,
                "square" => SKStrokeCap.Square,
                _ => SKStrokeCap.Butt,
            },
            StrokeJoin = Inherited(element, "stroke-linejoin") switch
            {
                "round" => SKStrokeJoin.Round,
                "bevel" => SKStrokeJoin.Bevel,
                _ => SKStrokeJoin.Miter,
            },
        };
        if (Inherited(element, "stroke-dasharray") is { } dashText && dashText != "none")
        {
            float[] dashes = SplitNumbers(dashText);
            if (dashes.Length % 2 == 1)
            {
                dashes = dashes.Concat(dashes).ToArray();
            }
            if (dashes.Length > 0 && dashes.Sum() > 0)
            {
                pen.PathEffect = SKPathEffect.CreateDash(dashes, ParseFloat(Inherited(element, "stroke-dashoffset") ?? "0"));
            }
        }
        return pen;
    }

    // The shape resolved to non-overlapping contours with its own fill rule, then clipped.
    private static void AddRegion(SKPath shape, SKPath clip, List<SKPath> tone)
    {
        using SKPath? simplified = shape.Simplify();
        if (simplified?.Op(clip, SKPathOp.Intersect) is { } clipped && !clipped.IsEmpty)
        {
            tone.Add(clipped);
        }
    }

    private static IconFigures? Union(List<SKPath> regions)
    {
        if (regions.Count == 0)
        {
            return null;
        }
        SKPath accumulated = regions[0];
        for (int i = 1; i < regions.Count; i++)
        {
            SKPath next = accumulated.Op(regions[i], SKPathOp.Union) ?? throw new InvalidOperationException("Skia could not combine the icon's shapes.");
            accumulated.Dispose();
            regions[i].Dispose();
            accumulated = next;
        }
        using (accumulated)
        {
            return accumulated.IsEmpty ? null : new IconFigures(ToFigures(accumulated), accumulated.FillType == SKPathFillType.EvenOdd);
        }
    }

    private static SKPath ClipRegion(XElement clipElement, SKMatrix world)
    {
        List<SKPath> parts = new List<SKPath>();
        foreach (XElement shape in clipElement.Elements().Where(child => Shapes.Contains(child.Name.LocalName)))
        {
            using SKPath? local = ToPath(shape);
            if (local == null)
            {
                continue;
            }
            SKMatrix shapeWorld = Attr(shape, "transform") is { } transform ? world.PreConcat(ParseTransform(transform)) : world;
            using SKPath placed = new SKPath(local);
            placed.FillType = Attr(shape, "clip-rule") == "evenodd" ? SKPathFillType.EvenOdd : SKPathFillType.Winding;
            placed.Transform(shapeWorld);
            if (placed.Simplify() is { } simplified)
            {
                parts.Add(simplified);
            }
        }
        if (parts.Count == 0)
        {
            return new SKPath();
        }
        SKPath region = parts[0];
        for (int i = 1; i < parts.Count; i++)
        {
            SKPath next = region.Op(parts[i], SKPathOp.Union) ?? new SKPath();
            region.Dispose();
            parts[i].Dispose();
            region = next;
        }
        return region;
    }

    private static SKPath? ToPath(XElement element)
    {
        if (element.Name.LocalName == "path")
        {
            return SKPath.ParseSvgPathData(Attr(element, "d") ?? "");
        }
        using SKPathBuilder path = new SKPathBuilder();
        switch (element.Name.LocalName)
        {
            case "circle":
                path.AddCircle(Num(element, "cx"), Num(element, "cy"), Num(element, "r"));
                break;
            case "ellipse":
                path.AddOval(SKRect.Create(Num(element, "cx") - Num(element, "rx"), Num(element, "cy") - Num(element, "ry"),
                    2 * Num(element, "rx"), 2 * Num(element, "ry")));
                break;
            case "rect":
                SKRect rect = SKRect.Create(Num(element, "x"), Num(element, "y"), Num(element, "width"), Num(element, "height"));
                float rx = Attr(element, "rx") is { } rxText ? ParseFloat(rxText) : Num(element, "ry");
                float ry = Attr(element, "ry") is { } ryText ? ParseFloat(ryText) : rx;
                rx = Math.Min(rx, rect.Width / 2);
                ry = Math.Min(ry, rect.Height / 2);
                // The SVG spec's outline: from the end of the top-left corner, clockwise, so dashes fall where a
                // browser puts them.
                return SKPath.ParseSvgPathData(FormattableString.Invariant(
                    $"M{rect.Left + rx},{rect.Top} H{rect.Right - rx} A{rx},{ry} 0 0 1 {rect.Right},{rect.Top + ry} V{rect.Bottom - ry} A{rx},{ry} 0 0 1 {rect.Right - rx},{rect.Bottom} H{rect.Left + rx} A{rx},{ry} 0 0 1 {rect.Left},{rect.Bottom - ry} V{rect.Top + ry} A{rx},{ry} 0 0 1 {rect.Left + rx},{rect.Top} Z"));
            case "line":
                path.MoveTo(Num(element, "x1"), Num(element, "y1"));
                path.LineTo(Num(element, "x2"), Num(element, "y2"));
                break;
            case "polyline":
            case "polygon":
                float[] values = SplitNumbers(Attr(element, "points") ?? "");
                for (int i = 0; i + 1 < values.Length; i += 2)
                {
                    if (i == 0)
                    {
                        path.MoveTo(values[0], values[1]);
                    }
                    else
                    {
                        path.LineTo(values[i], values[i + 1]);
                    }
                }
                if (element.Name.LocalName == "polygon")
                {
                    path.Close();
                }
                break;
            default:
                return null;
        }
        return path.Detach();
    }

    // XAML path data: absolute commands, a comma inside each point. XAML has no conic command, so the
    // conics Skia makes for arcs and round caps become quadratic curves.
    private static string ToFigures(SKPath path)
    {
        StringBuilder builder = new StringBuilder();
        using SKPath.RawIterator iterator = path.CreateRawIterator();
        SKPoint[] points = new SKPoint[4];
        SKPathVerb verb;
        while ((verb = iterator.Next(points)) != SKPathVerb.Done)
        {
            switch (verb)
            {
                case SKPathVerb.Move:
                    Append(builder, " M", points[0]);
                    break;
                case SKPathVerb.Line:
                    Append(builder, "L", points[1]);
                    break;
                case SKPathVerb.Quad:
                    Append(builder, "Q", points[1], points[2]);
                    break;
                case SKPathVerb.Conic:
                    SKPoint[] quads = SKPath.ConvertConicToQuads(points[0], points[1], points[2], iterator.ConicWeight(), 2);
                    for (int i = 1; i + 1 < quads.Length; i += 2)
                    {
                        Append(builder, "Q", quads[i], quads[i + 1]);
                    }
                    break;
                case SKPathVerb.Cubic:
                    Append(builder, "C", points[1], points[2], points[3]);
                    break;
                case SKPathVerb.Close:
                    builder.Append('z');
                    break;
            }
        }
        return builder.ToString().Trim();
    }

    private static void Append(StringBuilder builder, string command, params SKPoint[] points)
    {
        builder.Append(command);
        builder.Append(string.Join(" ", points.Select(point => $"{Format(point.X)},{Format(point.Y)}")));
    }

    private static string Format(float value) => Math.Round(value, 3).ToString("0.###", CultureInfo.InvariantCulture);

    private static SKMatrix ParseTransform(string text)
    {
        SKMatrix result = SKMatrix.Identity;
        foreach (System.Text.RegularExpressions.Match match in System.Text.RegularExpressions.Regex.Matches(text, @"(\w+)\s*\(([^)]*)\)"))
        {
            float[] v = SplitNumbers(match.Groups[2].Value);
            SKMatrix step = match.Groups[1].Value switch
            {
                "matrix" when v.Length == 6 => new SKMatrix(v[0], v[2], v[4], v[1], v[3], v[5], 0, 0, 1),
                "translate" => SKMatrix.CreateTranslation(v[0], v.Length > 1 ? v[1] : 0),
                "scale" => SKMatrix.CreateScale(v[0], v.Length > 1 ? v[1] : v[0]),
                "rotate" when v.Length == 3 => SKMatrix.CreateRotationDegrees(v[0], v[1], v[2]),
                "rotate" => SKMatrix.CreateRotationDegrees(v[0]),
                _ => throw new FormatException($"Unsupported transform: {match.Value}"),
            };
            result = result.PreConcat(step);
        }
        return result;
    }

    private static string? ClipId(string reference)
    {
        int start = reference.IndexOf('#');
        int end = reference.IndexOf(')');
        return start >= 0 && end > start ? reference.Substring(start + 1, end - start - 1) : null;
    }

    private static double ColorAlpha(string color)
    {
        string text = color.Trim();
        if (text.StartsWith('#') && text.Length == 9)
        {
            return System.Convert.ToInt32(text.Substring(7, 2), 16) / 255.0;
        }
        if (text.StartsWith("rgba(", StringComparison.Ordinal))
        {
            float[] parts = SplitNumbers(text.Substring(5).TrimEnd(')'));
            return parts.Length == 4 ? parts[3] : 1;
        }
        return text == "transparent" ? 0 : 1;
    }

    private static double ParseOpacity(string? text) => text == null ? 1 : Math.Clamp(ParseFloat(text), 0, 1);

    private static float[] ParseViewBox(XElement root)
    {
        if (Attr(root, "viewBox") is { } text && SplitNumbers(text) is { Length: 4 } parts)
        {
            return parts;
        }
        float width = Attr(root, "width") is { } w ? ParseFloat(w) : TargetSize;
        float height = Attr(root, "height") is { } h ? ParseFloat(h) : TargetSize;
        return new[] { 0f, 0f, width, height };
    }

    // A presentation attribute on the element or the nearest ancestor that sets it.
    private static string? Inherited(XElement element, string name)
    {
        for (XElement? current = element; current != null; current = current.Parent)
        {
            if (Attr(current, name) is { } value)
            {
                return value;
            }
        }
        return null;
    }

    private static string? Attr(XElement element, string name) => element.Attribute(name)?.Value;

    private static float Num(XElement element, string name) => Attr(element, name) is { } text ? ParseFloat(text) : 0;

    private static float[] SplitNumbers(string text) =>
        text.Split(new[] { ' ', ',', '\n', '\t', '\r' }, StringSplitOptions.RemoveEmptyEntries).Select(ParseFloat).ToArray();

    private static float ParseFloat(string text) => float.Parse(text.Trim().TrimEnd('p', 'x', '%'), CultureInfo.InvariantCulture);
}
