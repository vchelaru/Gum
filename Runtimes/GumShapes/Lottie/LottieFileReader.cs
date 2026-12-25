using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Text.Json;

namespace Gum.Lottie;

/// <summary>Turns the JSON of a Lottie file into a <see cref="LottieFile"/>, noting what it uses that is not drawn.</summary>
internal sealed class LottieFileReader
{
    private readonly JsonElement _root;
    private readonly SortedSet<string> _skipped;
    private readonly Dictionary<string, JsonElement> _compositions;
    private readonly HashSet<string> _openCompositions;
    private readonly float _colorScale;
    private readonly bool _isClosedOnShape;

    // Paints and groups of the layer being read.
    private int _shapeOperationCount;

    public LottieFileReader(JsonElement root)
    {
        _root = root;
        _skipped = new SortedSet<string>(StringComparer.Ordinal);
        _compositions = new Dictionary<string, JsonElement>();
        _openCompositions = new HashSet<string>();
        Version version = Version.TryParse(LottieJson.Text(root, "v"), out Version? parsed) ? parsed : new Version(5, 0, 0);
        // The exporter changed both of these. lottie-web applies the same two version checks.
        _colorScale = version < new Version(4, 1, 9) ? 1 / 255f : 1;
        _isClosedOnShape = version < new Version(4, 4, 18);
    }

    public LottieFile Read()
    {
        if (LottieJson.Get(_root, "assets") is { } assets)
        {
            foreach (JsonElement asset in assets.EnumerateArray())
            {
                if (LottieJson.Get(asset, "layers") is { } layers && LottieJson.Text(asset, "id") is { } id)
                {
                    _compositions[id] = layers;
                }
            }
        }
        LottieLayer[] rootLayers = ReadLayers(_root.GetProperty("layers"));
        FindExpressions(_root);
        LottieFile file = new LottieFile(
            _root.GetProperty("w").GetSingle(),
            _root.GetProperty("h").GetSingle(),
            _root.GetProperty("fr").GetSingle(),
            LottieJson.Number(_root, "ip", 0),
            _root.GetProperty("op").GetSingle(),
            rootLayers,
            _skipped);
        if (file.Width <= 0 || file.Height <= 0 || !(file.Duration > 0))
        {
            throw new FormatException("The animation has no size or no length.");
        }
        return file;
    }

    private void Skip(string feature) => _skipped.Add(feature);

    private LottieLayer[] ReadLayers(JsonElement source)
    {
        LottieLayer[] layers = new LottieLayer[source.GetArrayLength()];
        Dictionary<int, int> positionsByIndex = new Dictionary<int, int>();
        for (int i = 0; i < layers.Length; i++)
        {
            layers[i] = ReadLayer(source[i]);
            if (LottieJson.Integer(source[i], "ind") is { } index)
            {
                positionsByIndex.TryAdd(index, i);
            }
        }
        for (int i = 0; i < layers.Length; i++)
        {
            if (LottieJson.Integer(source[i], "parent") is { } parentIndex
                && positionsByIndex.TryGetValue(parentIndex, out int parent)
                && !IsMovedBy(layers[parent], layers[i]))
            {
                layers[i].Parent = layers[parent];
            }
        }
        return layers;
    }

    private static bool IsMovedBy(LottieLayer layer, LottieLayer candidate)
    {
        for (LottieLayer? current = layer; current != null; current = current.Parent)
        {
            if (ReferenceEquals(current, candidate))
            {
                return true;
            }
        }
        return false;
    }

    private LottieLayer ReadLayer(JsonElement source)
    {
        LottieTransform transform = new LottieTransform(LottieJson.Get(source, "ks") ?? default);
        // A matte source (td) is only ever seen through the layer that uses it.
        if (LottieJson.Flag(source, "hd") || LottieJson.Flag(source, "td"))
        {
            return new LottieLayer(LottieLayerKind.None, transform);
        }

        LottieLayerKind kind = ReadLayerKind(source);
        SkipLayerFeatures(source);
        _shapeOperationCount = 0;
        ShapeItem[] shapes = kind == LottieLayerKind.Shapes && LottieJson.Get(source, "shapes") is { } items
            ? ReadItems(items)
            : Array.Empty<ShapeItem>();
        MarkUsedOutlines(shapes, isUsedOutside: false);
        float stretch = LottieJson.Number(source, "sr", 1);
        bool isSolid = kind == LottieLayerKind.Solid;
        LottieLayer layer = new LottieLayer(kind, transform)
        {
            InPoint = LottieJson.Number(source, "ip", 0),
            OutPoint = LottieJson.Number(source, "op", float.MaxValue),
            StartTime = LottieJson.Number(source, "st", 0),
            Stretch = stretch != 0 ? stretch : 1,
            Shapes = shapes,
            ShapeOperationCount = _shapeOperationCount,
            Masks = ReadMasks(source),
            TimeRemap = LottieJson.Get(source, "tm") is { } remap ? AnimatedValue.Parse(remap, 0) : null,
            Size = new Vector2(
                LottieJson.Number(source, isSolid ? "sw" : "w", 0),
                LottieJson.Number(source, isSolid ? "sh" : "h", 0)),
            SolidColor = isSolid ? ReadHexColor(LottieJson.Text(source, "sc")) : Vector4.Zero,
        };
        if (kind == LottieLayerKind.Composition)
        {
            layer.Composition = ReadComposition(LottieJson.Text(source, "refId"));
        }
        return layer;
    }

    private LottieLayer[] ReadComposition(string? id)
    {
        // A composition that plays itself would never end, so the inner one is left out.
        if (id == null || !_compositions.TryGetValue(id, out JsonElement source) || !_openCompositions.Add(id))
        {
            return Array.Empty<LottieLayer>();
        }
        LottieLayer[] layers = ReadLayers(source);
        _openCompositions.Remove(id);
        return layers;
    }

    private LottieLayerKind ReadLayerKind(JsonElement source)
    {
        int type = LottieJson.Integer(source, "ty") ?? 3;
        switch (type)
        {
            case 0:
                return LottieLayerKind.Composition;
            case 1:
                return LottieLayerKind.Solid;
            case 3:
                return LottieLayerKind.None;
            case 4:
                return LottieLayerKind.Shapes;
            case 2:
                Skip("image layer");
                break;
            case 5:
                Skip("text layer");
                break;
            case 6:
                Skip("audio layer");
                break;
            case 13:
                Skip("camera layer");
                break;
            default:
                Skip($"layer type {type}");
                break;
        }
        return LottieLayerKind.None;
    }

    private void SkipLayerFeatures(JsonElement source)
    {
        if (LottieJson.Number(source, "tt", 0) != 0)
        {
            Skip("matte");
        }
        if (LottieJson.HasItems(source, "ef"))
        {
            Skip("layer effect");
        }
        if (LottieJson.HasItems(source, "sy"))
        {
            Skip("layer style");
        }
        SkipBlendMode(source);
        if (LottieJson.Flag(source, "ddd"))
        {
            Skip("3D layer");
        }
        if (LottieJson.Flag(source, "ao"))
        {
            Skip("auto-orient");
        }
    }

    private void SkipBlendMode(JsonElement source)
    {
        if (LottieJson.Number(source, "bm", 0) != 0)
        {
            Skip("blend mode");
        }
    }

    private LottieMask[] ReadMasks(JsonElement layer)
    {
        if (!LottieJson.HasItems(layer, "masksProperties"))
        {
            return Array.Empty<LottieMask>();
        }
        List<LottieMask> masks = new List<LottieMask>();
        foreach (JsonElement source in layer.GetProperty("masksProperties").EnumerateArray())
        {
            string modeName = LottieJson.Text(source, "mode") ?? "a";
            MaskMode mode;
            switch (modeName)
            {
                case "a":
                    mode = MaskMode.Add;
                    break;
                case "s":
                    mode = MaskMode.Subtract;
                    break;
                case "i":
                    mode = MaskMode.Intersect;
                    break;
                case "n":
                    continue;
                default:
                    Skip("mask mode: " + modeName switch
                    {
                        "l" => "lighten",
                        "d" => "darken",
                        "f" => "difference",
                        _ => modeName
                    });
                    continue;
            }
            if (IsUsed(source, "x"))
            {
                Skip("mask expansion");
            }
            if (IsUsed(source, "f"))
            {
                Skip("mask feather");
            }
            // Old files say on the mask whether its outline is closed. A mask always covers an area, so it is.
            masks.Add(new LottieMask(
                mode,
                LottieJson.Flag(source, "inv"),
                AnimatedPath.Parse(source.GetProperty("pt"), isClosedByDefault: true),
                AnimatedValue.Parse(LottieJson.Get(source, "o"), 100)));
        }
        return masks.ToArray();
    }

    private static bool IsUsed(JsonElement element, string name)
    {
        if (LottieJson.Get(element, name) is not { } property)
        {
            return false;
        }
        AnimatedValue value = AnimatedValue.Parse(property, 0);
        return value.IsAnimated || value.VectorAt(0) != Vector2.Zero;
    }

    private static Vector4 ReadHexColor(string? text)
    {
        int.TryParse(text?.TrimStart('#'), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int rgb);
        return new Vector4((rgb >> 16 & 255) / 255f, (rgb >> 8 & 255) / 255f, (rgb & 255) / 255f, 1);
    }

    // A paint covers the outlines above it, including those of the groups above it.
    private static void MarkUsedOutlines(ShapeItem[] items, bool isUsedOutside)
    {
        bool isUsed = isUsedOutside;
        for (int i = items.Length - 1; i >= 0; i--)
        {
            if (items[i] is PaintItem)
            {
                isUsed = true;
            }
            else if (items[i] is GroupItem group)
            {
                group.AreOutlinesUsedOutside = isUsed;
                MarkUsedOutlines(group.Items, isUsed);
            }
        }
    }

    private ShapeItem[] ReadItems(JsonElement source)
    {
        List<ShapeItem> items = new List<ShapeItem>();
        int pathCount = 0;
        foreach (JsonElement item in source.EnumerateArray())
        {
            if (LottieJson.Flag(item, "hd"))
            {
                continue;
            }
            string type = LottieJson.Text(item, "ty") ?? "";
            if (type == "mm")
            {
                SkipMerge(item, pathCount);
            }
            else if (ReadItem(item, type) is { } read)
            {
                items.Add(read);
                if (read is GeometryItem or GroupItem)
                {
                    pathCount++;
                }
            }
        }
        return items.ToArray();
    }

    // Merging one path changes nothing, and mode 1 only puts the paths together, which a paint does with them anyway.
    private void SkipMerge(JsonElement item, int pathCount)
    {
        int mode = LottieJson.Integer(item, "mm") ?? 1;
        if (mode == 1 || pathCount <= 1)
        {
            return;
        }
        Skip("merge paths: " + mode switch
        {
            2 => "add",
            3 => "subtract",
            4 => "intersect",
            _ => "exclude"
        });
    }

    private ShapeItem? ReadItem(JsonElement item, string type)
    {
        SkipBlendMode(item);
        bool isReversed = LottieJson.Get(item, "d") is { ValueKind: JsonValueKind.Number } direction && direction.GetSingle() == 3;
        switch (type)
        {
            case "gr":
                return ReadGroup(item);
            case "tr":
                return null;
            case "sh":
                return new PathItem(
                    AnimatedPath.Parse(item.GetProperty("ks"), _isClosedOnShape && LottieJson.Flag(item, "closed")));
            case "el":
                return new EllipseItem(
                    AnimatedValue.Parse(LottieJson.Get(item, "p"), 0, 0),
                    AnimatedValue.Parse(LottieJson.Get(item, "s"), 0, 0),
                    isReversed);
            case "rc":
                return new RectangleItem(
                    AnimatedValue.Parse(LottieJson.Get(item, "p"), 0, 0),
                    AnimatedValue.Parse(LottieJson.Get(item, "s"), 0, 0),
                    AnimatedValue.Parse(LottieJson.Get(item, "r"), 0),
                    isReversed);
            case "tm":
                return new TrimItem(
                    AnimatedValue.Parse(LottieJson.Get(item, "s"), 0),
                    AnimatedValue.Parse(LottieJson.Get(item, "e"), 100),
                    AnimatedValue.Parse(LottieJson.Get(item, "o"), 0),
                    LottieJson.Integer(item, "m") == 2);
            case "fl":
                return ReadPaint(item, isStroke: false, isGradient: false);
            case "st":
                return ReadPaint(item, isStroke: true, isGradient: false);
            case "gf":
                return ReadPaint(item, isStroke: false, isGradient: true);
            case "gs":
                return ReadPaint(item, isStroke: true, isGradient: true);
            case "sr":
                Skip("star or polygon");
                return null;
            case "rp":
                Skip("repeater");
                return null;
            case "rd":
                Skip("rounded corners");
                return null;
            default:
                Skip($"shape \"{type}\"");
                return null;
        }
    }

    private GroupItem ReadGroup(JsonElement item)
    {
        int index = _shapeOperationCount++;
        JsonElement children = item.GetProperty("it");
        LottieTransform? transform = null;
        foreach (JsonElement child in children.EnumerateArray())
        {
            if (LottieJson.Text(child, "ty") == "tr")
            {
                transform = new LottieTransform(child);
            }
        }
        return new GroupItem(index, transform, ReadItems(children));
    }

    private PaintItem ReadPaint(JsonElement item, bool isStroke, bool isGradient)
    {
        AnimatedValue? dash = null;
        AnimatedValue? gap = null;
        AnimatedValue? dashOffset = null;
        if (isStroke && LottieJson.HasItems(item, "d"))
        {
            foreach (JsonElement part in item.GetProperty("d").EnumerateArray())
            {
                AnimatedValue value = AnimatedValue.Parse(LottieJson.Get(part, "v"), 0);
                switch (LottieJson.Text(part, "n"))
                {
                    case "d" when dash != null:
                        Skip("dash pattern with several dashes");
                        break;
                    case "d":
                        dash = value;
                        break;
                    case "g":
                        gap ??= value;
                        break;
                    case "o":
                        dashOffset ??= value;
                        break;
                }
            }
        }
        if (isGradient && IsUsed(item, "h"))
        {
            Skip("radial gradient highlight");
        }
        return new PaintItem(_shapeOperationCount++, isStroke, AnimatedValue.Parse(LottieJson.Get(item, "o"), 100))
        {
            Color = isGradient ? null : AnimatedValue.Parse(LottieJson.Get(item, "c"), 0, 0, 0),
            ColorScale = _colorScale,
            Gradient = isGradient ? ReadGradient(item) : null,
            IsEvenOdd = LottieJson.Integer(item, "r") == 2,
            Width = isStroke ? AnimatedValue.Parse(LottieJson.Get(item, "w"), 0) : null,
            Cap = (LineCap)(LottieJson.Integer(item, "lc") ?? (int)LineCap.Round),
            Join = (LineJoin)(LottieJson.Integer(item, "lj") ?? (int)LineJoin.Round),
            MiterLimit = LottieJson.Number(item, "ml", 4),
            Dash = dash,
            Gap = gap,
            DashOffset = dashOffset,
        };
    }

    private static LottieGradient ReadGradient(JsonElement item)
    {
        JsonElement stops = item.GetProperty("g");
        return new LottieGradient(
            LottieJson.Integer(item, "t") == 2,
            AnimatedValue.Parse(LottieJson.Get(item, "s"), 0, 0),
            AnimatedValue.Parse(LottieJson.Get(item, "e"), 0, 0),
            AnimatedValue.Parse(stops.GetProperty("k")),
            stops.GetProperty("p").GetInt32());
    }

    private void FindExpressions(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            if (LottieJson.Get(element, "k") != null && LottieJson.Text(element, "x") != null)
            {
                Skip("expression");
            }
            foreach (JsonProperty property in element.EnumerateObject())
            {
                FindExpressions(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement child in element.EnumerateArray())
            {
                if (child.ValueKind == JsonValueKind.Number)
                {
                    return;
                }
                FindExpressions(child);
            }
        }
    }
}
