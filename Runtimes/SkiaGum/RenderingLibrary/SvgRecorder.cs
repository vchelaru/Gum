using SkiaSharp;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace RenderingLibrary.Graphics;

/// <summary>How a texture draw combines the texture with its <see cref="Color"/>.</summary>
internal readonly record struct SvgTint(ColorOperation Operation, SKColor Color)
{
    public static readonly SvgTint None = new SvgTint(ColorOperation.Modulate, SKColors.White);

    // The rows of an SVG feColorMatrix (straight alpha, one row per output channel), or null when nothing changes.
    public string? ToColorMatrix()
    {
        string r = SvgRecorder.Format(Color.Red / 255f);
        string g = SvgRecorder.Format(Color.Green / 255f);
        string b = SvgRecorder.Format(Color.Blue / 255f);
        return Operation switch
        {
            ColorOperation.Add => $"1 0 0 0 {r} 0 1 0 0 {g} 0 0 1 0 {b} 0 0 0 1 0",
            ColorOperation.ColorTextureAlpha => $"0 0 0 0 {r} 0 0 0 0 {g} 0 0 0 0 {b} 0 0 0 1 0",
            _ when Color.WithAlpha(255) == SKColors.White => null,
            _ => $"{r} 0 0 0 0 0 {g} 0 0 0 0 0 {b} 0 0 0 0 0 1 0",
        };
    }
}

/// <summary>
/// A drop shadow: offset and blur (as a Gaussian sigma) in pixels. With <paramref name="IsShadowOnly"/> what casts
/// the shadow is not drawn.
/// </summary>
internal readonly record struct SvgShadow(float OffsetX, float OffsetY, float SigmaX, float SigmaY, SKColor Color,
    bool IsShadowOnly = false);

/// <summary>
/// Draws Gum to an SVG. Shapes and text go through <see cref="Canvas"/>, Skia's own SVG canvas. That canvas embeds a
/// full copy of the image for every image draw, writes a tint only as a fill that browsers ignore on images, and drops
/// DrawAtlas, DrawVertices and everything inside a layer, so renderables hand those draws to this class instead.
/// </summary>
/// <remarks>
/// Each such draw puts a marker rectangle on the canvas, which keeps its place in the draw order and inside the current
/// clip. <see cref="Save"/> replaces the markers with the recorded content and writes each distinct image once.
/// Active for a canvas only through <see cref="global::RenderingLibrary.SystemManagers.SvgRecorderFor"/>.
/// </remarks>
internal sealed class SvgRecorder : IDisposable
{
    private static readonly XNamespace Svg = "http://www.w3.org/2000/svg";
    private static readonly XNamespace XLink = "http://www.w3.org/1999/xlink";

    // A marker is a hairline rectangle whose miter limit is this plus the record's index. Floats hold every whole
    // number up to 2^24 exactly, and Skia's default miter limit is 4.
    private const int FirstMarkerMiter = 1 << 22;

    private const string AdditiveStyle = "mix-blend-mode:plus-lighter";

    private abstract record Record;
    private sealed record ImageRecord(SKMatrix Matrix, SKRect Bounds, List<Piece> Pieces, SvgTint Tint, byte Alpha, bool Nearest) : Record;
    private sealed record GroupStart(SKRect Bounds, SvgTint Tint, byte Alpha, bool IsAdditive, SvgShadow? Shadow) : Record;
    private sealed record TextStyleStart(bool IsBold, float SkewX) : Record;
    private sealed record GroupEnd(int StartIndex) : Record;

    private readonly record struct Piece(int ImageIndex, SKRect Source, SKRect Destination, bool Repeats);

    private readonly MemoryStream _stream = new MemoryStream();
    private readonly List<Record> _records = new List<Record>();
    private readonly Stack<int> _openGroups = new Stack<int>();
    private readonly List<(SKImage Image, string DataUri)> _images = new List<(SKImage, string)>();
    private readonly Dictionary<SKImage, int> _imageIndexes = new Dictionary<SKImage, int>();
    private readonly SKPaint _markerPaint = new SKPaint { Style = SKPaintStyle.Stroke, StrokeJoin = SKStrokeJoin.Miter };
    private List<Piece> _pieces = new List<Piece>();

    public SvgRecorder(SKRect bounds)
    {
        Canvas = SKSvgCanvas.Create(bounds, _stream);
    }

    public SKCanvas Canvas { get; }

    /// <summary>Adds one part of the next <see cref="DrawPieces"/>: <paramref name="source"/> stretched over <paramref name="destination"/>.</summary>
    public void AddPiece(SKImage image, SKRect source, SKRect destination, bool repeats = false) =>
        _pieces.Add(new Piece(GetImageIndex(image), source, destination, repeats));

    /// <summary>
    /// Draws the added pieces under the canvas's current matrix and clip, tinted and faded as one.
    /// <paramref name="bounds"/> holds every piece's destination.
    /// </summary>
    public void DrawPieces(SKRect bounds, SvgTint tint, byte alpha, SKSamplingOptions sampling)
    {
        AddRecord(new ImageRecord(Canvas.TotalMatrix, bounds, _pieces, tint, alpha, sampling.Filter == SKFilterMode.Nearest), bounds);
        _pieces = new List<Piece>();
    }

    /// <summary>Draws a whole image into <paramref name="destination"/>.</summary>
    public void DrawImage(SKImage image, SKRect destination, SvgTint tint, byte alpha, SKSamplingOptions sampling)
    {
        AddPiece(image, SKRect.Create(image.Width, image.Height), destination);
        DrawPieces(destination, tint, alpha, sampling);
    }

    /// <summary>
    /// Starts a group that is tinted, faded and blended as one, in place of a canvas layer. <see cref="EndGroup"/> must
    /// be called under the same clip.
    /// </summary>
    public void BeginGroup(SvgTint tint, byte alpha, bool isAdditive) =>
        BeginGroup(new GroupStart(Canvas.DeviceClipBounds, tint, alpha, isAdditive, Shadow: null));

    /// <summary>Starts a group that casts <paramref name="shadow"/>, if any, and is then blended as one. Ends with <see cref="EndGroup"/>.</summary>
    /// <remarks>The shadow's offset turns with the canvas's current matrix.</remarks>
    public void BeginShadowGroup(SvgShadow? shadow, bool isAdditive)
    {
        if (shadow is { } unmapped)
        {
            SKPoint offset = Canvas.TotalMatrix.MapVector(unmapped.OffsetX, unmapped.OffsetY);
            shadow = unmapped with { OffsetX = offset.X, OffsetY = offset.Y };
        }
        BeginGroup(new GroupStart(Canvas.DeviceClipBounds, SvgTint.None, Alpha: 255, isAdditive, shadow));
    }

    /// <summary>
    /// Starts text drawn with <see cref="SKFont.Embolden"/> and <see cref="SKFont.SkewX"/>, which Skia does not write.
    /// Ends with <see cref="EndGroup"/>.
    /// </summary>
    public void BeginTextStyle(bool isBold, float skewX) => BeginGroup(new TextStyleStart(isBold, skewX));

    private void BeginGroup(Record start)
    {
        _openGroups.Push(_records.Count);
        AddRecord(start, Canvas.LocalClipBounds);
    }

    public void EndGroup() => AddRecord(new GroupEnd(_openGroups.Pop()), Canvas.LocalClipBounds);

    private void AddRecord(Record record, SKRect bounds)
    {
        _markerPaint.StrokeMiter = FirstMarkerMiter + _records.Count;
        _records.Add(record);
        Canvas.DrawRect(bounds, _markerPaint);
    }

    // Renderables each wrap a shared bitmap in their own SKImage, so images are matched by their pixels.
    private int GetImageIndex(SKImage image)
    {
        if (_imageIndexes.TryGetValue(image, out int index))
        {
            return index;
        }

        index = _images.FindIndex(known => HasSamePixels(known.Image, image));
        if (index < 0)
        {
            index = _images.Count;
            using SKData png = image.Encode(SKEncodedImageFormat.Png, 100);
            _images.Add((image, "data:image/png;base64," + Convert.ToBase64String(png.ToArray())));
        }
        _imageIndexes[image] = index;
        return index;
    }

    private static bool HasSamePixels(SKImage first, SKImage second)
    {
        if (first.Width != second.Width || first.Height != second.Height)
        {
            return false;
        }
        using SKPixmap? firstPixels = first.PeekPixels();
        using SKPixmap? secondPixels = second.PeekPixels();
        return firstPixels != null && secondPixels != null && firstPixels.Info.Equals(secondPixels.Info)
            && firstPixels.RowBytes == secondPixels.RowBytes
            && firstPixels.GetPixelSpan().SequenceEqual(secondPixels.GetPixelSpan());
    }

    /// <summary>Finishes the drawing and writes the SVG. Nothing can be drawn afterwards.</summary>
    public void Save(Stream output)
    {
        // Skia writes the end of the document when the canvas is disposed.
        Canvas.Dispose();
        _stream.Position = 0;

        // Text can hold characters XML does not allow; they pass through as Skia wrote them.
        XDocument document;
        using (XmlReader reader = XmlReader.Create(_stream, new XmlReaderSettings { CheckCharacters = false }))
        {
            document = XDocument.Load(reader, LoadOptions.PreserveWhitespace);
        }

        XElement root = document.Root!;
        XElement definitions = new XElement(Svg + "defs");
        ReplaceMarkers(root, definitions);
        MoveAdditiveGroupsOutOfClips(root);
        if (definitions.HasElements)
        {
            root.AddFirst("\n\t", definitions);
        }

        // The family alone falls back to the browser's default serif font where it is not installed.
        foreach (XAttribute family in root.Descendants(Svg + "text").Attributes("font-family"))
        {
            family.Value += ", sans-serif";
        }

        using XmlWriter writer = XmlWriter.Create(output, new XmlWriterSettings
        {
            CheckCharacters = false,
            Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            NewLineHandling = NewLineHandling.None,
        });
        document.Save(writer);
    }

    private void ReplaceMarkers(XElement root, XElement definitions)
    {
        Dictionary<string, string> filterIds = new Dictionary<string, string>();
        HashSet<string> definedIds = new HashSet<string>();
        Dictionary<int, XElement> groupStarts = new Dictionary<int, XElement>();

        foreach (XElement marker in root.Descendants().ToList())
        {
            if (!TryGetRecordIndex(marker, out int index))
            {
                continue;
            }

            switch (_records[index])
            {
                case ImageRecord image:
                    marker.ReplaceWith(CreateImage(image, definitions, filterIds, definedIds));
                    break;
                case GroupStart:
                case TextStyleStart:
                    groupStarts[index] = marker;
                    break;
                case GroupEnd end:
                    XElement start = groupStarts[end.StartIndex];
                    XNode[] content = start.NodesAfterSelf().TakeWhile(node => node != marker).ToArray();
                    foreach (XNode node in content)
                    {
                        node.Remove();
                    }
                    if (_records[end.StartIndex] is TextStyleStart style)
                    {
                        foreach (XElement text in content.OfType<XElement>().SelectMany(item => item.DescendantsAndSelf(Svg + "text")))
                        {
                            ApplyTextStyle(text, style);
                        }
                        start.ReplaceWith(content);
                    }
                    else
                    {
                        XElement group = CreateGroup((GroupStart)_records[end.StartIndex], definitions, filterIds);
                        group.Add(content);
                        start.ReplaceWith(group);
                    }
                    marker.Remove();
                    break;
            }
        }
    }

    private bool TryGetRecordIndex(XElement element, out int index)
    {
        index = -1;
        if (element.Attribute("stroke-miterlimit") is XAttribute miter
            && float.TryParse(miter.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float limit)
            && limit >= FirstMarkerMiter)
        {
            index = (int)limit - FirstMarkerMiter;
        }
        return index >= 0 && index < _records.Count;
    }

    private static XElement CreateGroup(GroupStart start, XElement definitions, Dictionary<string, string> filterIds)
    {
        XElement group = new XElement(Svg + "g");
        AddTintAndAlpha(group, start.Tint, start.Alpha, start.Bounds, definitions, filterIds);
        if (start.Shadow is { } shadow)
        {
            group.SetAttributeValue("filter", DefineFilter(start.Bounds, CreateShadow(shadow), definitions, filterIds));
        }
        if (start.IsAdditive)
        {
            group.SetAttributeValue("style", AdditiveStyle);
        }
        return group;
    }

    // A font-weight or font-style would pick the browser's real bold or italic face, which looks different. This is what
    // Skia draws: the regular face, stroked and skewed.
    private static void ApplyTextStyle(XElement text, TextStyleStart style)
    {
        if (style.IsBold && TryReadFloat(text.Attribute("font-size"), out float fontSize))
        {
            float boldWidth = GetSyntheticBoldWidth(fontSize);
            if (TryReadFloat(text.Attribute("stroke-width"), out float outlineWidth))
            {
                text.SetAttributeValue("stroke-width", Format(outlineWidth + boldWidth));
            }
            else
            {
                text.SetAttributeValue("stroke", text.Attribute("fill")?.Value ?? "black");
                text.SetAttributeValue("stroke-width", Format(boldWidth));
                if (text.Attribute("fill-opacity") is XAttribute fillOpacity)
                {
                    // The stroke overlaps the fill, so translucent text fades the two as one.
                    text.SetAttributeValue("opacity", fillOpacity.Value);
                    fillOpacity.Remove();
                }
            }
        }
        if (style.SkewX != 0 && TryReadFloat(text.Attribute("y"), out float baseline))
        {
            string skew = $"matrix(1 0 {Format(style.SkewX)} 1 {Format(-style.SkewX * baseline)} 0)";
            text.SetAttributeValue("transform", $"{text.Attribute("transform")?.Value} {skew}".TrimStart());
        }
    }

    // SkScalerContextRec::useStrokeForFakeBold: 1/24 of the size up to size 9, 1/32 from size 36, linear between.
    private static float GetSyntheticBoldWidth(float fontSize)
    {
        float amount = System.Math.Clamp((fontSize - 9) / (36 - 9), 0, 1);
        return fontSize * (1 / 24f + amount * (1 / 32f - 1 / 24f));
    }

    // The first number of a value or of Skia's comma-separated list of positions.
    private static bool TryReadFloat(XAttribute? attribute, out float value)
    {
        value = 0;
        return attribute != null
            && float.TryParse(attribute.Value.Split(',')[0], NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }

    // A group with a clip-path is blended on its own, so an additive group inside one would add to nothing. Each additive
    // group moves out of the clip groups around it, taking a copy of their clips along inside it.
    private static void MoveAdditiveGroupsOutOfClips(XElement root)
    {
        foreach (XElement additive in root.Descendants(Svg + "g").Where(group => (string?)group.Attribute("style") == AdditiveStyle).ToList())
        {
            if (additive.Parent?.Attribute("clip-path") == null)
            {
                continue;
            }

            additive.SetAttributeValue("style", null);
            XElement moved = additive;
            while (moved.Parent is { } clip && clip.Attribute("clip-path") is XAttribute clipPath)
            {
                XElement after = new XElement(clip.Name, clip.Attributes());
                List<XNode> following = moved.NodesAfterSelf().ToList();
                following.ForEach(node => node.Remove());
                after.Add(following);
                moved.Remove();
                moved = new XElement(Svg + "g", new XAttribute(clipPath), moved);
                clip.AddAfterSelf(moved, after);
            }
            XElement blended = new XElement(Svg + "g", new XAttribute("style", AdditiveStyle));
            moved.ReplaceWith(blended);
            blended.Add(moved);
        }
    }

    private XElement CreateImage(ImageRecord record, XElement definitions, Dictionary<string, string> filterIds, HashSet<string> definedIds)
    {
        XElement placed = new XElement(Svg + "g", new XAttribute("transform", Format(record.Matrix)));
        if (record.Nearest)
        {
            placed.SetAttributeValue("image-rendering", "pixelated");
        }

        // Two antialiased edges that meet between pixels leave a line of background; added together they cover it.
        bool hasSeams = record.Pieces.Count > 1;
        if (hasSeams)
        {
            placed.SetAttributeValue("style", "isolation:isolate");
        }

        foreach (Piece piece in record.Pieces)
        {
            string id = DefineImage(piece.ImageIndex, definitions, definedIds);
            // The viewport crops the image to the source rectangle and stretches it over the destination.
            XElement viewport = CreateRectangle("svg", piece.Destination);
            viewport.SetAttributeValue("viewBox", $"{Format(piece.Source.Left)} {Format(piece.Source.Top)} {Format(piece.Source.Width)} {Format(piece.Source.Height)}");
            viewport.SetAttributeValue("preserveAspectRatio", "none");
            SKImage image = _images[piece.ImageIndex].Image;
            if (!piece.Repeats && piece.Source == SKRect.Create(image.Width, image.Height))
            {
                // Nothing to crop, and a crop would antialias the edge a second time.
                viewport.SetAttributeValue("overflow", "visible");
            }
            if (hasSeams)
            {
                viewport.SetAttributeValue("style", AdditiveStyle);
            }
            if (piece.Repeats)
            {
                XElement fill = CreateRectangle("rect", piece.Source);
                fill.SetAttributeValue("fill", $"url(#{DefinePattern(piece.ImageIndex, id, record.Nearest, definitions, definedIds)})");
                viewport.Add(fill);
            }
            else
            {
                viewport.Add(CreateUse(id));
            }
            placed.Add(viewport);
        }

        if (record.Tint.ToColorMatrix() == null && record.Alpha == 255)
        {
            return placed;
        }

        // Outside the transform, so a rotated image is tinted after it is drawn rather than drawn again from a tinted copy.
        XElement tinted = new XElement(Svg + "g", placed);
        SKRect region = record.Matrix.MapRect(record.Bounds);
        AddTintAndAlpha(tinted, record.Tint, record.Alpha, region, definitions, filterIds);
        return tinted;
    }

    private static void AddTintAndAlpha(XElement element, SvgTint tint, byte alpha, SKRect region,
        XElement definitions, Dictionary<string, string> filterIds)
    {
        if (tint.ToColorMatrix() is string colorMatrix)
        {
            XElement tintStep = new XElement(Svg + "feColorMatrix", new XAttribute("type", "matrix"), new XAttribute("values", colorMatrix));
            element.SetAttributeValue("filter", DefineFilter(region, [tintStep], definitions, filterIds));
        }
        if (alpha != 255)
        {
            element.SetAttributeValue("opacity", Format(alpha / 255f));
        }
    }

    private static string DefineFilter(SKRect region, XElement[] steps, XElement definitions, Dictionary<string, string> filterIds)
    {
        // An explicit region: the default one covers the uncropped image. A pixel wider for the antialiased edge.
        XElement filter = CreateRectangle("filter", SKRect.Create(
            MathF.Floor(region.Left) - 1, MathF.Floor(region.Top) - 1,
            MathF.Ceiling(region.Width) + 3, MathF.Ceiling(region.Height) + 3));
        filter.SetAttributeValue("filterUnits", "userSpaceOnUse");
        filter.SetAttributeValue("color-interpolation-filters", "sRGB");
        filter.Add(steps);
        string key = filter.ToString();
        if (!filterIds.TryGetValue(key, out string? id))
        {
            id = "gum-filter-" + filterIds.Count.ToString(CultureInfo.InvariantCulture);
            filterIds[key] = id;
            filter.SetAttributeValue("id", id);
            definitions.Add(filter);
        }
        return $"url(#{id})";
    }

    // Spelled out because Inkscape has no feDropShadow.
    private static XElement[] CreateShadow(SvgShadow shadow) =>
    [
        new XElement(Svg + "feGaussianBlur", new XAttribute("in", "SourceAlpha"),
            new XAttribute("stdDeviation", $"{Format(shadow.SigmaX)} {Format(shadow.SigmaY)}")),
        new XElement(Svg + "feOffset", new XAttribute("dx", Format(shadow.OffsetX)), new XAttribute("dy", Format(shadow.OffsetY)),
            new XAttribute("result", "silhouette")),
        new XElement(Svg + "feFlood",
            new XAttribute("flood-color", $"#{shadow.Color.Red:x2}{shadow.Color.Green:x2}{shadow.Color.Blue:x2}"),
            new XAttribute("flood-opacity", Format(shadow.Color.Alpha / 255f))),
        new XElement(Svg + "feComposite", new XAttribute("operator", "in"), new XAttribute("in2", "silhouette"), new XAttribute("result", "shadow")),
        new XElement(Svg + "feMerge",
            new XElement(Svg + "feMergeNode", new XAttribute("in", "shadow")),
            shadow.IsShadowOnly ? null : new XElement(Svg + "feMergeNode", new XAttribute("in", "SourceGraphic"))),
    ];

    private string DefineImage(int index, XElement definitions, HashSet<string> definedIds)
    {
        string id = "gum-image-" + index.ToString(CultureInfo.InvariantCulture);
        if (definedIds.Add(id))
        {
            (SKImage image, string dataUri) = _images[index];
            definitions.Add(new XElement(Svg + "image",
                new XAttribute("id", id),
                new XAttribute("width", image.Width),
                new XAttribute("height", image.Height),
                new XAttribute(XLink + "href", dataUri)));
        }
        return id;
    }

    private string DefinePattern(int index, string imageId, bool nearest, XElement definitions, HashSet<string> definedIds)
    {
        string id = (nearest ? "gum-tile-nearest-" : "gum-tile-") + index.ToString(CultureInfo.InvariantCulture);
        if (definedIds.Add(id))
        {
            XElement pattern = new XElement(Svg + "pattern",
                new XAttribute("id", id),
                new XAttribute("patternUnits", "userSpaceOnUse"),
                new XAttribute("width", _images[index].Image.Width),
                new XAttribute("height", _images[index].Image.Height),
                CreateUse(imageId));
            if (nearest)
            {
                // A pattern inherits from where it is defined, not from what it fills.
                pattern.SetAttributeValue("image-rendering", "pixelated");
            }
            definitions.Add(pattern);
        }
        return id;
    }

    private static XElement CreateUse(string id) => new XElement(Svg + "use", new XAttribute(XLink + "href", "#" + id));

    private static XElement CreateRectangle(string name, SKRect rectangle) => new XElement(Svg + name,
        new XAttribute("x", Format(rectangle.Left)),
        new XAttribute("y", Format(rectangle.Top)),
        new XAttribute("width", Format(rectangle.Width)),
        new XAttribute("height", Format(rectangle.Height)));

    private static string Format(SKMatrix m) =>
        $"matrix({Format(m.ScaleX)} {Format(m.SkewY)} {Format(m.SkewX)} {Format(m.ScaleY)} {Format(m.TransX)} {Format(m.TransY)})";

    internal static string Format(float value) => value.ToString("0.######", CultureInfo.InvariantCulture);

    public void Dispose()
    {
        Canvas.Dispose();
        _markerPaint.Dispose();
        _stream.Dispose();
    }
}
