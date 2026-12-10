using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Renderables;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Numerics;
using XnaColor = Microsoft.Xna.Framework.Color;
using XnaVector2 = Microsoft.Xna.Framework.Vector2;

namespace Gum.Wireframe.Editors.Visuals;

/// <summary>
/// Shows where a shape's gradient runs while one of its gradient rows is hovered or focused in the
/// Variables tab: the points and connector (linear) or the center and radius circles (radial), with the
/// part the row moves in yellow and its measurement. Non-interactive. Laid out in the shape's own unrotated space
/// (<see cref="GradientGuideLayout"/>), then rotated the way the runtime rotates the gradient.
/// </summary>
public class GradientGuideVisual : EditorVisualBase
{
    // Above the overlay layer's Z 0 parts and the grid (Z 1), like the dimension guide; outlines under
    // their white strokes, dots over lines, text on top.
    internal const float OutlineZ = 2;
    internal const float StrokeZ = 2.1f;
    internal const float DotOutlineZ = 2.2f;
    internal const float DotZ = 2.3f;
    internal const float TextZ = 2.4f;

    private const float DotDiameter = 12;
    private const float OutlineThickness = 1;
    private const float ArrowLength = 10;
    private const float DashLength = 4;

    private readonly IToolFontService _toolFontService;
    private readonly VariableHighlightMatcher _highlightMatcher;
    private readonly List<GradientGuideDrawing> _drawings = new List<GradientGuideDrawing>();
    private readonly List<GraphicalUiElement> _shownObjects = new List<GraphicalUiElement>();
    private readonly List<List<string>> _shownFields = new List<List<string>>();
    private readonly List<GraphicalUiElement> _matches = new List<GraphicalUiElement>();

    public GradientGuideVisual(EditorContext context, IToolFontService toolFontService, VariableHighlightMatcher highlightMatcher)
        : base(context)
    {
        _toolFontService = toolFontService;
        _highlightMatcher = highlightMatcher;
        Visible = false;
    }

    protected override void OnVisibilityChanged(bool isVisible)
    {
        if (!isVisible)
        {
            foreach (GradientGuideDrawing drawing in _drawings)
            {
                drawing.Hide();
            }
        }
    }

    public override void Update()
    {
        _shownObjects.Clear();
        foreach (List<string> fields in _shownFields)
        {
            fields.Clear();
        }

        foreach (string field in GradientGuideLayout.FieldNames)
        {
            _matches.Clear();
            _highlightMatcher.AddHighlighted(Context.SelectedObjects, field, _matches);
            foreach (GraphicalUiElement match in _matches)
            {
                if (GetGradientShape(match) == null)
                {
                    continue;
                }
                int index = _shownObjects.IndexOf(match);
                if (index < 0)
                {
                    index = _shownObjects.Count;
                    _shownObjects.Add(match);
                    if (_shownFields.Count <= index)
                    {
                        _shownFields.Add(new List<string>());
                    }
                }
                _shownFields[index].Add(field);
            }
        }

        Visible = _shownObjects.Count > 0;

        while (_drawings.Count < _shownObjects.Count)
        {
            _drawings.Add(new GradientGuideDrawing(this));
        }
        for (int i = 0; i < _drawings.Count; i++)
        {
            if (i < _shownObjects.Count)
            {
                RenderableShapeBase shape = GetGradientShape(_shownObjects[i])!;
                GradientGuide guide = GradientGuideLayout.Create(GradientGuideInput.From(shape), _shownFields[i]);
                _drawings[i].Show(shape, guide);
            }
            else
            {
                _drawings[i].Hide();
            }
        }
    }

    public override void Destroy()
    {
        foreach (GradientGuideDrawing drawing in _drawings)
        {
            drawing.Destroy();
        }
        _drawings.Clear();
    }

    /// <summary>
    /// The renderable that paints <paramref name="element"/>'s gradient, or null when none does. A
    /// RectangleRuntime or CircleRuntime holds a fill slot and, as its child, a stroke slot, and the gradient
    /// paints only the slot that draws (ShapeGradientState.PushGradientGate): the fill when filled, the
    /// stroke when not.
    /// </summary>
    private static RenderableShapeBase? GetGradientShape(GraphicalUiElement element)
    {
        if (element.RenderableComponent is RenderableShapeBase { UseGradient: true } shape)
        {
            return shape;
        }
        if (element.RenderableComponent is IRenderableIpso renderable)
        {
            foreach (IRenderableIpso child in renderable.Children)
            {
                if (child is RenderableShapeBase { UseGradient: true } strokeSlot)
                {
                    return strokeSlot;
                }
            }
        }
        return null;
    }

    /// <summary>
    /// Moves <paramref name="world"/> to the nearest spot where a stroke <paramref name="widthInPixels"/>
    /// device pixels wide, centered on it, covers whole pixels: a pixel center for an odd width, a pixel
    /// edge for an even one.
    /// </summary>
    internal static Vector2 SnapToPixels(Camera camera, Vector2 world, int widthInPixels)
    {
        float offset = widthInPixels % 2 == 1 ? 0.5f : 0;
        camera.WorldToScreen(world.X, world.Y, out float screenX, out float screenY);
        camera.ScreenToWorld(
            MathF.Round(screenX - offset) + offset,
            MathF.Round(screenY - offset) + offset,
            out float snappedX, out float snappedY);
        return new Vector2(snappedX, snappedY);
    }

    /// <summary>The renderables that draw one shape's guide, reused frame to frame.</summary>
    private sealed class GradientGuideDrawing
    {
        private readonly GradientGuideVisual _owner;
        private readonly SystemManagers _systemManagers = SystemManagers.Default;
        private readonly List<(LineRuntime Outline, LineRuntime Stroke)> _lines = new List<(LineRuntime, LineRuntime)>();
        private readonly List<(ArcRuntime Outline, ArcRuntime Stroke)> _arcs = new List<(ArcRuntime, ArcRuntime)>();
        private readonly List<(CircleRuntime Outline, CircleRuntime Fill)> _dots = new List<(CircleRuntime, CircleRuntime)>();
        private readonly List<Text> _texts = new List<Text>();
        private int _usedLines;
        private int _usedArcs;
        private int _usedDots;
        private int _usedTexts;
        private global::RenderingLibrary.Math.Geometry.Line? _offsetLine;
        private bool _isOffsetLineUsed;

        private Vector2 _pivot;
        private float _rotationRadians;

        public GradientGuideDrawing(GradientGuideVisual owner)
        {
            _owner = owner;
        }

        private EditorContext Context => _owner.Context;

        private float World(float overlaySize) => _owner.ToWorldOverlaySize(overlaySize);

        // A stroke a fraction of a pixel wide, or a 1-pixel stroke centered on a pixel edge, is smeared at
        // part strength across two rows of pixels and looks blurry. Widths are whole device pixels, and
        // each stroke's center sits where that width covers whole pixels: an odd width on a pixel center,
        // an even width on a pixel edge. Project content renders at device pixels, so the camera zoom is
        // device pixels per world unit.

        /// <summary><paramref name="overlaySize"/> (see <see cref="World"/>) in whole device pixels, at least 1.</summary>
        private int DevicePixels(float overlaySize) =>
            Math.Max(1, (int)MathF.Round(overlaySize * Context.DisplayScale.DisplayScale));

        private float PixelsToWorld(int devicePixels) => devicePixels / Context.Camera.Zoom;

        private Vector2 SnapToPixels(Vector2 world, int widthInPixels) =>
            GradientGuideVisual.SnapToPixels(Context.Camera, world, widthInPixels);

        private Vector2 ToWorld(Vector2 local)
        {
            // The runtime's own rotation of gradient endpoints (RenderableShapeBase.GetGradient).
            XnaVector2 rotated = RenderableShapeBase.RotateAround(
                new XnaVector2(_pivot.X + local.X, _pivot.Y + local.Y),
                new XnaVector2(_pivot.X, _pivot.Y),
                _rotationRadians);
            return new Vector2(rotated.X, rotated.Y);
        }

        public void Show(RenderableShapeBase shape, GradientGuide guide)
        {
            _usedLines = 0;
            _usedArcs = 0;
            _usedDots = 0;
            _usedTexts = 0;
            _isOffsetLineUsed = false;
            _pivot = new Vector2(shape.GetAbsoluteLeft(), shape.GetAbsoluteTop());
            _rotationRadians = Microsoft.Xna.Framework.MathHelper.ToRadians(-shape.GetAbsoluteRotation());

            Color lineColor = Context.LineColor;
            float dotRadius = World(DotDiameter) / 2;

            if (guide.IsLinear)
            {
                AddLine(new GuideSegment(guide.Point1, guide.Point2), lineColor);
                if (guide.IsArrowShown)
                {
                    AddArrow(guide.Point1, guide.Point2, dotRadius, lineColor);
                }
            }
            else
            {
                float dash = World(DashLength);
                GuideArc[] fullCircle = { new GuideArc(0, MathF.PI * 2) };
                foreach (GuideArc dashArc in GradientGuideLayout.SplitIntoDashes(fullCircle, guide.InnerRadius, dash, dash))
                {
                    AddArc(guide.Point1, guide.InnerRadius, dashArc, guide.IsInnerHighlighted ? Color.Yellow : lineColor);
                }
                AddArc(guide.Point1, guide.OuterRadius, fullCircle[0], guide.IsOuterHighlighted ? Color.Yellow : lineColor);
            }

            if (guide.DetailLine is { } detailLine)
            {
                if (guide.IsDetailLineOffset)
                {
                    AddOffsetLine(detailLine);
                }
                else
                {
                    AddLine(detailLine, lineColor);
                }
            }

            AddDot(guide.Point1, guide.IsPoint1Highlighted);
            if (guide.IsLinear)
            {
                AddPointLabel("1", guide.Point1, dotRadius);
            }
            if (guide.IsLinear)
            {
                AddDot(guide.Point2, guide.IsPoint2Highlighted);
                AddPointLabel("2", guide.Point2, dotRadius);
            }
            if (guide.DetailText != null)
            {
                GuideSegment textLine = guide.DetailTextLine;
                bool isVertical = textLine.Start.X == textLine.End.X && textLine.Start.Y != textLine.End.Y;
                AddDetailLabel(guide.DetailText, textLine, isVertical);
            }

            HideUnused();
        }

        public void Hide()
        {
            _usedLines = 0;
            _usedArcs = 0;
            _usedDots = 0;
            _usedTexts = 0;
            _isOffsetLineUsed = false;
            HideUnused();
        }

        private void HideUnused()
        {
            if (_offsetLine != null && !_isOffsetLineUsed)
            {
                _offsetLine.Visible = false;
            }
            for (int i = _usedLines; i < _lines.Count; i++)
            {
                _lines[i].Outline.Visible = false;
                _lines[i].Stroke.Visible = false;
            }
            for (int i = _usedArcs; i < _arcs.Count; i++)
            {
                _arcs[i].Outline.Visible = false;
                _arcs[i].Stroke.Visible = false;
            }
            for (int i = _usedDots; i < _dots.Count; i++)
            {
                _dots[i].Outline.Visible = false;
                _dots[i].Fill.Visible = false;
            }
            for (int i = _usedTexts; i < _texts.Count; i++)
            {
                _texts[i].Visible = false;
            }
        }

        #region Parts

        private void AddArrow(Vector2 point1, Vector2 point2, float dotRadius, Color color)
        {
            Vector2 direction = Vector2.Normalize(point2 - point1);
            Vector2 tip = point2 - direction * dotRadius;
            float length = World(ArrowLength);
            const float HalfAngle = 0.45f;
            foreach (float angle in new[] { HalfAngle, -HalfAngle })
            {
                Vector2 wing = Vector2.Transform(-direction, Matrix3x2.CreateRotation(angle));
                AddLine(new GuideSegment(tip, tip + wing * length), color);
            }
        }

        private void AddLine(GuideSegment localSegment, Color color)
        {
            if (_usedLines == _lines.Count)
            {
                LineRuntime outline = CreateLine("Gradient guide line outline", OutlineZ);
                outline.Color = XnaColor.Black;
                LineRuntime stroke = CreateLine("Gradient guide line", StrokeZ);
                _lines.Add((outline, stroke));
            }
            (LineRuntime outlineLine, LineRuntime strokeLine) = _lines[_usedLines++];
            int strokePixels = DevicePixels(1);
            Vector2 start = SnapToPixels(ToWorld(localSegment.Start), strokePixels);
            Vector2 end = SnapToPixels(ToWorld(localSegment.End), strokePixels);
            PlaceLine(strokeLine, start, end, PixelsToWorld(strokePixels));
            PlaceLine(outlineLine, start, end, PixelsToWorld(strokePixels + 2 * DevicePixels(OutlineThickness)));
            strokeLine.Color = new XnaColor(color.R, color.G, color.B, color.A);
        }

        private static void PlaceLine(LineRuntime line, Vector2 start, Vector2 end, float strokeWidth)
        {
            // A Line runs from its box's top-left to its bottom-right corner.
            line.X = start.X;
            line.Y = start.Y;
            line.Width = end.X - start.X;
            line.Height = end.Y - start.Y;
            line.StrokeWidth = strokeWidth;
            line.Visible = true;
        }

        /// <summary>
        /// Draws an X or Y offset line the way the origin display draws a selected instance's X and Y
        /// (<see cref="OriginDisplay"/>): a plain Line one display-scaled pixel wide, red across for X and
        /// green down for Y, with no outline.
        /// </summary>
        private void AddOffsetLine(GuideSegment localSegment)
        {
            if (_offsetLine == null)
            {
                _offsetLine = new global::RenderingLibrary.Math.Geometry.Line(_systemManagers) { Name = "Gradient guide offset line", Z = StrokeZ };
                _systemManagers.ShapeManager.Add(_offsetLine, _owner.OverlayLayer);
            }
            Vector2 start = ToWorld(localSegment.Start);
            Vector2 end = ToWorld(localSegment.End);
            bool isAlongX = localSegment.Start.Y == localSegment.End.Y;
            _offsetLine.Color = isAlongX ? OriginDisplay.XOffsetLineColor : OriginDisplay.YOffsetLineColor;
            _offsetLine.LinePixelWidth = Context.DisplayScale.DisplayScale;
            _offsetLine.X = start.X;
            _offsetLine.Y = start.Y;
            _offsetLine.RelativePoint = end - start;
            _offsetLine.Visible = true;
            _isOffsetLineUsed = true;
        }

        private LineRuntime CreateLine(string name, float z)
        {
            LineRuntime line = new LineRuntime
            {
                Name = name,
                Z = z,
                IsFilled = false,
                // PlaceLine sets a world width already divided by the zoom; a LineRuntime defaults to
                // ScreenPixel, which would divide by the zoom a second time.
                StrokeWidthUnits = DimensionUnitType.Absolute,
                Visible = false,
            };
            line.AddToManagers(_systemManagers, _owner.OverlayLayer);
            return line;
        }

        private void AddArc(Vector2 localCenter, float radius, GuideArc arc, Color color)
        {
            if (_usedArcs == _arcs.Count)
            {
                ArcRuntime outline = CreateArc("Gradient guide circle outline", OutlineZ);
                outline.Color = XnaColor.Black;
                ArcRuntime stroke = CreateArc("Gradient guide circle", StrokeZ);
                _arcs.Add((outline, stroke));
            }
            (ArcRuntime outlineArc, ArcRuntime strokeArc) = _arcs[_usedArcs++];
            // The circle's left, right, top and bottom land on whole pixels like a straight stroke:
            // its center snapped like a line's end, its radius a whole number of pixels.
            int strokePixels = DevicePixels(1);
            Vector2 center = SnapToPixels(ToWorld(localCenter), strokePixels);
            radius = PixelsToWorld(Math.Max(1, (int)MathF.Round(radius * Context.Camera.Zoom)));

            // Local angles run from +X toward +Y (down); the rotation adds to them. The Arc draws from
            // -StartAngle to -StartAngle - SweepAngle in those same screen terms.
            float startDegrees = -Microsoft.Xna.Framework.MathHelper.ToDegrees(arc.StartRadians + _rotationRadians);
            float sweepDegrees = -Microsoft.Xna.Framework.MathHelper.ToDegrees(arc.SweepRadians);

            PlaceArc(strokeArc, center, radius, PixelsToWorld(strokePixels), startDegrees, sweepDegrees);
            PlaceArc(outlineArc, center, radius, PixelsToWorld(strokePixels + 2 * DevicePixels(OutlineThickness)), startDegrees, sweepDegrees);
            strokeArc.Color = new XnaColor(color.R, color.G, color.B, color.A);
        }

        private static void PlaceArc(ArcRuntime arc, Vector2 center, float radius, float strokeWidth, float startDegrees, float sweepDegrees)
        {
            // The Arc's radius is half its box less half its stroke.
            float side = radius * 2 + strokeWidth;
            arc.Thickness = strokeWidth;
            arc.Width = side;
            arc.Height = side;
            arc.X = center.X - side / 2;
            arc.Y = center.Y - side / 2;
            arc.StartAngle = startDegrees;
            arc.SweepAngle = sweepDegrees;
            arc.Visible = true;
        }

        private ArcRuntime CreateArc(string name, float z)
        {
            ArcRuntime arc = new ArcRuntime
            {
                Name = name,
                Z = z,
                Visible = false,
            };
            arc.AddToManagers(_systemManagers, _owner.OverlayLayer);
            return arc;
        }

        private void AddDot(Vector2 localCenter, bool isHighlighted)
        {
            if (_usedDots == _dots.Count)
            {
                CircleRuntime outline = CreateCircle("Gradient guide point outline", DotOutlineZ);
                outline.FillColor = XnaColor.Black;
                CircleRuntime fill = CreateCircle("Gradient guide point", DotZ);
                _dots.Add((outline, fill));
            }
            (CircleRuntime outlineDot, CircleRuntime fillDot) = _dots[_usedDots++];
            int diameterPixels = DevicePixels(DotDiameter);
            Vector2 center = SnapToPixels(ToWorld(localCenter), diameterPixels);
            PlaceCircle(fillDot, center, PixelsToWorld(diameterPixels) / 2);
            PlaceCircle(outlineDot, center, PixelsToWorld(diameterPixels + 2 * DevicePixels(OutlineThickness)) / 2);
            Color fillColor = isHighlighted ? Color.Yellow : Color.White;
            fillDot.FillColor = new XnaColor(fillColor.R, fillColor.G, fillColor.B, fillColor.A);
        }

        private static void PlaceCircle(CircleRuntime circle, Vector2 center, float radius)
        {
            circle.Width = radius * 2;
            circle.Height = radius * 2;
            circle.X = center.X - radius;
            circle.Y = center.Y - radius;
            circle.Visible = true;
        }

        private CircleRuntime CreateCircle(string name, float z)
        {
            CircleRuntime circle = new CircleRuntime
            {
                Name = name,
                Z = z,
                IsFilled = true,
                StrokeWidth = 0,
                Visible = false,
            };
            circle.AddToManagers(_systemManagers, _owner.OverlayLayer);
            return circle;
        }

        private Text NextText(string rawText)
        {
            if (_usedTexts == _texts.Count)
            {
                _texts.Add(CreateGuideText(_systemManagers, _owner.OverlayLayer, _owner._toolFontService, "Gradient guide text", TextZ));
            }
            Text text = _texts[_usedTexts++];
            text.RawText = rawText;
            text.FontScale = _owner.GetGuideTextScale();
            text.Color = Context.TextColor;
            text.Visible = true;
            return text;
        }

        private void AddPointLabel(string label, Vector2 localPoint, float dotRadius)
        {
            Text text = NextText(label);
            Vector2 point = ToWorld(localPoint);
#pragma warning disable CS0618 // a plain renderable, not a GraphicalUiElement, so the X/Y ambiguity does not apply
            text.SetPosition(new Vector2(point.X + dotRadius + World(2), point.Y - text.WrappedTextHeight / 2));
#pragma warning restore CS0618
        }

        private void AddDetailLabel(string label, GuideSegment localTextLine, bool isBesideVerticalLine)
        {
            Text text = NextText(label);
            GuideSegment textLine = new GuideSegment(ToWorld(localTextLine.Start), ToWorld(localTextLine.End));

            // Zoomed in, the line can run off the canvas. While any of it is on screen, the label is centered
            // on that part and kept on screen along the line; across the line it may still leave the view.
            Camera camera = Context.Camera;
            Vector2 viewMin = new Vector2(camera.AbsoluteLeft, camera.AbsoluteTop);
            Vector2 viewMax = new Vector2(camera.AbsoluteRight, camera.AbsoluteBottom);
            GuideSegment? visiblePart = GradientGuideLayout.ClipSegment(textLine, viewMin, viewMax);
            Vector2 anchor = GradientGuideLayout.Middle(visiblePart ?? textLine);

            float gap = World(4);
            Vector2 position = isBesideVerticalLine
                ? new Vector2(anchor.X + gap, anchor.Y - text.WrappedTextHeight / 2)
                : new Vector2(anchor.X - text.WrappedTextWidth / 2, anchor.Y - text.WrappedTextHeight - gap);
            if (visiblePart != null)
            {
                if (isBesideVerticalLine)
                {
                    position.Y = KeepInside(position.Y, text.WrappedTextHeight, viewMin.Y, viewMax.Y);
                }
                else
                {
                    position.X = KeepInside(position.X, text.WrappedTextWidth, viewMin.X, viewMax.X);
                }
            }
#pragma warning disable CS0618 // a plain renderable, not a GraphicalUiElement, so the X/Y ambiguity does not apply
            text.SetPosition(position);
#pragma warning restore CS0618
        }

        /// <summary>Moves a span starting at <paramref name="start"/> into the view; a span longer than the view starts at its start.</summary>
        private static float KeepInside(float start, float size, float viewStart, float viewEnd) =>
            MathF.Max(viewStart, MathF.Min(start, viewEnd - size));

        #endregion

        public void Destroy()
        {
            foreach ((LineRuntime outline, LineRuntime stroke) in _lines)
            {
                outline.RemoveFromManagers();
                stroke.RemoveFromManagers();
            }
            foreach ((ArcRuntime outline, ArcRuntime stroke) in _arcs)
            {
                outline.RemoveFromManagers();
                stroke.RemoveFromManagers();
            }
            foreach ((CircleRuntime outline, CircleRuntime fill) in _dots)
            {
                outline.RemoveFromManagers();
                fill.RemoveFromManagers();
            }
            foreach (Text text in _texts)
            {
                _systemManagers.TextManager.Remove(text);
            }
            if (_offsetLine != null)
            {
                _systemManagers.ShapeManager.Remove(_offsetLine);
            }
        }
    }
}
