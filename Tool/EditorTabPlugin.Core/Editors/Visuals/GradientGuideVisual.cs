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
/// part the row moves in yellow and its measurement. Non-interactive. Everything is clipped to the shape's
/// bounds, in the shape's own unrotated space (<see cref="GradientGuideLayout"/>), then rotated the way the
/// runtime rotates the gradient.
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
                if (match.RenderableComponent is not RenderableShapeBase { UseGradient: true })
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
                RenderableShapeBase shape = (RenderableShapeBase)_shownObjects[i].RenderableComponent!;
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

        private Vector2 _pivot;
        private float _rotationRadians;

        public GradientGuideDrawing(GradientGuideVisual owner)
        {
            _owner = owner;
        }

        private EditorContext Context => _owner.Context;

        private float World(float overlaySize) => _owner.ToWorldOverlaySize(overlaySize);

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
            _pivot = new Vector2(shape.GetAbsoluteLeft(), shape.GetAbsoluteTop());
            _rotationRadians = Microsoft.Xna.Framework.MathHelper.ToRadians(-shape.GetAbsoluteRotation());

            Color lineColor = Context.LineColor;
            float dotRadius = World(DotDiameter) / 2;

            if (guide.IsLinear)
            {
                if (guide.Connector is { } connector)
                {
                    AddLine(connector, lineColor, isDotted: false);
                }
                if (guide.IsArrowShown)
                {
                    AddArrow(guide.Point1, guide.Point2, dotRadius, shape.Width, shape.Height, lineColor);
                }
            }
            else
            {
                float dash = World(DashLength);
                foreach (GuideArc dashArc in GradientGuideLayout.SplitIntoDashes(guide.InnerArcs, guide.InnerRadius, dash, dash))
                {
                    AddArc(guide.Point1, guide.InnerRadius, dashArc, guide.IsInnerHighlighted ? Color.Yellow : lineColor);
                }
                foreach (GuideArc arc in guide.OuterArcs)
                {
                    AddArc(guide.Point1, guide.OuterRadius, arc, guide.IsOuterHighlighted ? Color.Yellow : lineColor);
                }
            }

            if (guide.DetailLine is { } detailLine)
            {
                AddLine(detailLine, guide.IsDetailLineOffset ? Color.Yellow : lineColor, isDotted: guide.IsDetailLineOffset);
            }

            if (guide.IsPoint1Shown)
            {
                AddDot(guide.Point1, dotRadius, guide.IsPoint1Highlighted);
                if (guide.IsLinear)
                {
                    AddPointLabel("1", guide.Point1, dotRadius);
                }
            }
            if (guide.IsLinear && guide.IsPoint2Shown)
            {
                AddDot(guide.Point2, dotRadius, guide.IsPoint2Highlighted);
                AddPointLabel("2", guide.Point2, dotRadius);
            }
            if (guide.DetailText != null)
            {
                bool isVertical = guide.DetailLine is { } line && line.Start.X == line.End.X && line.Start.Y != line.End.Y;
                AddDetailLabel(guide.DetailText, guide.DetailTextAnchor, isVertical);
            }

            HideUnused();
        }

        public void Hide()
        {
            _usedLines = 0;
            _usedArcs = 0;
            _usedDots = 0;
            _usedTexts = 0;
            HideUnused();
        }

        private void HideUnused()
        {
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

        private void AddArrow(Vector2 point1, Vector2 point2, float dotRadius, float width, float height, Color color)
        {
            Vector2 direction = Vector2.Normalize(point2 - point1);
            Vector2 tip = point2 - direction * dotRadius;
            float length = World(ArrowLength);
            const float HalfAngle = 0.45f;
            foreach (float angle in new[] { HalfAngle, -HalfAngle })
            {
                Vector2 wing = Vector2.Transform(-direction, Matrix3x2.CreateRotation(angle));
                if (GradientGuideLayout.ClipSegment(new GuideSegment(tip, tip + wing * length), width, height) is { } clipped)
                {
                    AddLine(clipped, color, isDotted: false);
                }
            }
        }

        private void AddLine(GuideSegment localSegment, Color color, bool isDotted)
        {
            if (_usedLines == _lines.Count)
            {
                LineRuntime outline = CreateLine("Gradient guide line outline", OutlineZ);
                outline.Color = XnaColor.Black;
                LineRuntime stroke = CreateLine("Gradient guide line", StrokeZ);
                _lines.Add((outline, stroke));
            }
            (LineRuntime outlineLine, LineRuntime strokeLine) = _lines[_usedLines++];
            Vector2 start = ToWorld(localSegment.Start);
            Vector2 end = ToWorld(localSegment.End);
            float dash = isDotted ? World(DashLength) : 0;
            PlaceLine(strokeLine, start, end, World(1), dash);
            PlaceLine(outlineLine, start, end, World(1 + 2 * OutlineThickness), dash);
            strokeLine.Color = new XnaColor(color.R, color.G, color.B, color.A);
        }

        private static void PlaceLine(LineRuntime line, Vector2 start, Vector2 end, float strokeWidth, float dashLength)
        {
            // A Line runs from its box's top-left to its bottom-right corner.
            line.X = start.X;
            line.Y = start.Y;
            line.Width = end.X - start.X;
            line.Height = end.Y - start.Y;
            line.StrokeWidth = strokeWidth;
            line.StrokeDashLength = dashLength;
            line.StrokeGapLength = dashLength;
            line.Visible = true;
        }

        private LineRuntime CreateLine(string name, float z)
        {
            LineRuntime line = new LineRuntime
            {
                Name = name,
                Z = z,
                IsFilled = false,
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
            Vector2 center = ToWorld(localCenter);

            // Local angles run from +X toward +Y (down); the rotation adds to them. The Arc draws from
            // -StartAngle to -StartAngle - SweepAngle in those same screen terms.
            float startDegrees = -Microsoft.Xna.Framework.MathHelper.ToDegrees(arc.StartRadians + _rotationRadians);
            float sweepDegrees = -Microsoft.Xna.Framework.MathHelper.ToDegrees(arc.SweepRadians);

            float strokeWidth = World(1);
            PlaceArc(strokeArc, center, radius, strokeWidth, startDegrees, sweepDegrees);
            PlaceArc(outlineArc, center, radius, World(1 + 2 * OutlineThickness), startDegrees, sweepDegrees);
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

        private void AddDot(Vector2 localCenter, float radius, bool isHighlighted)
        {
            if (_usedDots == _dots.Count)
            {
                CircleRuntime outline = CreateCircle("Gradient guide point outline", DotOutlineZ);
                outline.FillColor = XnaColor.Black;
                CircleRuntime fill = CreateCircle("Gradient guide point", DotZ);
                _dots.Add((outline, fill));
            }
            (CircleRuntime outlineDot, CircleRuntime fillDot) = _dots[_usedDots++];
            Vector2 center = ToWorld(localCenter);
            PlaceCircle(fillDot, center, radius);
            PlaceCircle(outlineDot, center, radius + World(OutlineThickness));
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

        private void AddDetailLabel(string label, Vector2 localAnchor, bool isBesideVerticalLine)
        {
            Text text = NextText(label);
            Vector2 anchor = ToWorld(localAnchor);
            float gap = World(4);
            Vector2 position = isBesideVerticalLine
                ? new Vector2(anchor.X + gap, anchor.Y - text.WrappedTextHeight / 2)
                : new Vector2(anchor.X - text.WrappedTextWidth / 2, anchor.Y - text.WrappedTextHeight - gap);
#pragma warning disable CS0618 // a plain renderable, not a GraphicalUiElement, so the X/Y ambiguity does not apply
            text.SetPosition(position);
#pragma warning restore CS0618
        }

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
        }
    }
}
