using Gum.DataTypes;
using Gum.Managers;
using Gum.Services;
using Gum.Wireframe;
using Gum.Wireframe.Editors.Handlers;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using RenderingLibrary.Math.Geometry;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Numerics;
using ToolsUtilitiesStandard.Helpers;

namespace Gum.Wireframe.Editors.Visuals;

/// <summary>
/// Visual component that displays dimension measurements (width or height) with endcaps and text:
/// on the first selected object while its resize handle is hovered, and on every object whose
/// Width or Height row is hovered or focused in the Variables tab.
/// </summary>
public class DimensionDisplayVisual : EditorVisualBase
{
    #region Fields

    private readonly WidthOrHeight _dimensionType;
    private readonly string _variableName;
    private readonly ResizeInputHandler _resizeInputHandler;
    private readonly VariableHighlightMatcher _highlightMatcher;
    private readonly IToolFontService _toolFontService;
    private readonly List<DimensionGuide> _guides = new List<DimensionGuide>();
    private readonly List<GraphicalUiElement> _shownObjects = new List<GraphicalUiElement>();
    private Color _lineColor;
    private Color _textColor;

    #endregion

    public DimensionDisplayVisual(EditorContext context,
        WidthOrHeight dimensionType,
        ResizeInputHandler resizeInputHandler,
        IToolFontService toolFontService,
        VariableHighlightMatcher highlightMatcher) : base(context)
    {
        _dimensionType = dimensionType;
        _variableName = dimensionType == WidthOrHeight.Width ? "Width" : "Height";
        _resizeInputHandler = resizeInputHandler;
        _highlightMatcher = highlightMatcher;
        _toolFontService = toolFontService;
        _lineColor = context.LineColor;
        _textColor = context.TextColor;

        // One guide always exists, for the resize handle.
        AddGuide();
    }

    protected override void OnVisibilityChanged(bool isVisible)
    {
        if (!isVisible)
        {
            foreach (DimensionGuide guide in _guides)
            {
                guide.Visible = false;
            }
        }
    }

    public override void Update()
    {
        _shownObjects.Clear();
        if (Context.SelectedObjects.Count > 0)
        {
            if (ShouldShowForSide(_resizeInputHandler.SideOver))
            {
                _shownObjects.Add(Context.SelectedObjects[0]);
            }
            _highlightMatcher.AddHighlighted(Context.SelectedObjects, _variableName, _shownObjects);
        }

        Visible = _shownObjects.Count > 0;

        while (_guides.Count < _shownObjects.Count)
        {
            AddGuide();
        }
        for (int i = 0; i < _guides.Count; i++)
        {
            bool isShown = i < _shownObjects.Count;
            _guides[i].Visible = isShown;
            if (isShown)
            {
                UpdateDimensionDisplay(_guides[i], _shownObjects[i]);
            }
        }
    }

    private bool ShouldShowForSide(ResizeSide sideOver)
    {
        if (_dimensionType == WidthOrHeight.Width)
        {
            return sideOver == ResizeSide.TopLeft ||
                   sideOver == ResizeSide.Left ||
                   sideOver == ResizeSide.BottomLeft ||
                   sideOver == ResizeSide.TopRight ||
                   sideOver == ResizeSide.Right ||
                   sideOver == ResizeSide.BottomRight;
        }
        else // Height
        {
            return sideOver == ResizeSide.TopLeft ||
                   sideOver == ResizeSide.Top ||
                   sideOver == ResizeSide.TopRight ||
                   sideOver == ResizeSide.BottomLeft ||
                   sideOver == ResizeSide.Bottom ||
                   sideOver == ResizeSide.BottomRight;
        }
    }

    public override void UpdateToSelection(ICollection<GraphicalUiElement> selectedObjects)
    {
        if (selectedObjects.Count == 0)
        {
            Visible = false;
            return;
        }

        // The visibility will be controlled externally based on hover state,
        // so we don't set Visible = true here
        UpdateDimensionDisplay(_guides[0], selectedObjects.First());
    }

    /// <summary>
    /// Set the color of the dimension display lines and text.
    /// </summary>
    public void SetColor(Color lineColor, Color textColor)
    {
        _lineColor = lineColor;
        _textColor = textColor;
        foreach (DimensionGuide guide in _guides)
        {
            guide.SetColor(lineColor, textColor);
        }
    }

    public override void Destroy()
    {
        foreach (DimensionGuide guide in _guides)
        {
            guide.Destroy();
        }
        _guides.Clear();
    }

    private void AddGuide()
    {
        DimensionGuide guide = new DimensionGuide(SystemManagers.Default, OverlayLayer, _toolFontService);
        guide.SetColor(_lineColor, _textColor);
        guide.Visible = false;
        _guides.Add(guide);
    }

    #region Update Logic

    private void UpdateDimensionDisplay(DimensionGuide guide, GraphicalUiElement objectToUpdateTo)
    {
        var asIpso = objectToUpdateTo as IRenderableIpso;
        bool isWidth = _dimensionType == WidthOrHeight.Width;

        var topLeft = new Vector2(asIpso.GetAbsoluteX(), asIpso.GetAbsoluteY());
        float absoluteWidth = asIpso.Width;
        float absoluteHeight = asIpso.Height;

        float adjustedScaleFactorWithEditorZoom = GetGuideTextScale();

        // Apply zoom factors combined to the offsets and font scale
        float fromBodyOffset = 26 * adjustedScaleFactorWithEditorZoom;
        float endCapLength = 12 * adjustedScaleFactorWithEditorZoom;
        float textOffset = fromBodyOffset + ToWorldOverlaySize(4);
        Text text = guide.Text;
        text.FontScale = adjustedScaleFactorWithEditorZoom;

        float lineWidth = Context.DisplayScale.DisplayScale;
        guide.MiddleLine.LinePixelWidth = lineWidth;
        guide.EndCap1.LinePixelWidth = lineWidth;
        guide.EndCap2.LinePixelWidth = lineWidth;

        // Matrix Down() points up on screen and Up() down, since Gum's Y grows downward.
        var rotationMatrix = asIpso.GetAbsoluteRotationMatrix();
        var rotatedLeftDirection = new Vector2(rotationMatrix.Left().X, rotationMatrix.Left().Y);
        var rotatedRightDirection = new Vector2(rotationMatrix.Right().X, rotationMatrix.Right().Y);
        var rotatedUpDirection = new Vector2(rotationMatrix.Down().X, rotationMatrix.Down().Y);
        var rotatedDownDirection = new Vector2(rotationMatrix.Up().X, rotationMatrix.Up().Y);

        // The width guide runs along the top edge and sits above the object; the height guide runs
        // along the left edge and sits to its left.
        Vector2 along = isWidth ? rotatedRightDirection : rotatedDownDirection;
        Vector2 outward = isWidth ? rotatedUpDirection : rotatedLeftDirection;
        float length = isWidth ? absoluteWidth : absoluteHeight;
        float depth = isWidth ? absoluteHeight : absoluteWidth;

        string? suffix = GetDimensionSuffix(isWidth ? objectToUpdateTo.WidthUnits : objectToUpdateTo.HeightUnits, isWidth);
        float shownValue = isWidth ? objectToUpdateTo.Width : objectToUpdateTo.Height;
        text.RawText = suffix != null
            ? $"{shownValue:0.0}{suffix}\n({length:0.0} px)"
            : length.ToString("0.0");
        var textSize = new Vector2(text.WrappedTextWidth, text.WrappedTextHeight);

        GuideLayout preferred = GuideLayout.Create(topLeft, along, outward, length, fromBodyOffset, endCapLength, textOffset, textSize);
        // The opposite edge, with the guide pointing the other way. On the right, the height guide
        // also clears the rotation handle, which sits off the object's right edge.
        float flippedLineOffset = isWidth
            ? fromBodyOffset
            : Math.Max(fromBodyOffset,
                ToWorldOverlaySize(RotationHandleVisual.MinimumOffsetAtNoZoom + RotationHandleVisual.RadiusAtNoZoom) + endCapLength / 2);
        GuideLayout flipped = GuideLayout.Create(topLeft - outward * depth, along, -outward, length, flippedLineOffset, endCapLength,
            textOffset - fromBodyOffset + flippedLineOffset, textSize);

        // The guide moves as a whole across its line (Y for the width guide, X for the height guide);
        // along its line only the text slides, so the line and end caps stay at the object's edges.
        Vector2 acrossAxis = isWidth ? Vector2.UnitY : Vector2.UnitX;
        Vector2 alongAxis = isWidth ? Vector2.UnitX : Vector2.UnitY;
        var camera = Context.Camera;
        float cameraAcrossMin = isWidth ? camera.AbsoluteTop : camera.AbsoluteLeft;
        float cameraAcrossMax = isWidth ? camera.AbsoluteBottom : camera.AbsoluteRight;
        float cameraAlongMin = isWidth ? camera.AbsoluteLeft : camera.AbsoluteTop;
        float cameraAlongMax = isWidth ? camera.AbsoluteRight : camera.AbsoluteBottom;
        float rulerPadding = ToWorldOverlaySize(12);

        (float preferredMin, float preferredMax) = preferred.GetSpan(acrossAxis);
        (float flippedMin, float flippedMax) = flipped.GetSpan(acrossAxis);
        GuideLayout layout = ChoosePreferredSide(preferredMin, flippedMax, cameraAcrossMin, cameraAcrossMax, rulerPadding)
            ? preferred
            : flipped;
        (float layoutMin, float layoutMax) = layout.GetSpan(acrossAxis);
        layout = layout.Offset(acrossAxis * GetShiftIntoCamera(layoutMin, layoutMax, cameraAcrossMin, cameraAcrossMax, rulerPadding));

        // The text slides only while part of the line is on screen; past that it leaves with the line
        // instead of floating alone at the edge.
        float lineAlongStart = Vector2.Dot(layout.LineStart, alongAxis);
        float lineAlongEnd = Vector2.Dot(layout.LineStart + layout.LineVector, alongAxis);
        bool isLineOnScreen = Math.Max(lineAlongStart, lineAlongEnd) >= cameraAlongMin
            && Math.Min(lineAlongStart, lineAlongEnd) <= cameraAlongMax;
        Vector2 textPosition = layout.TextPosition;
        if (isLineOnScreen)
        {
            float textAlongMin = Vector2.Dot(textPosition, alongAxis);
            textPosition += alongAxis *
                GetShiftIntoCamera(textAlongMin, textAlongMin + Vector2.Dot(textSize, alongAxis), cameraAlongMin, cameraAlongMax, rulerPadding);
        }

#pragma warning disable CS0618 // these are plain renderables, not GraphicalUiElements, so the X/Y ambiguity does not apply
        guide.MiddleLine.SetPosition(layout.LineStart);
        guide.MiddleLine.RelativePoint = layout.LineVector;
        guide.EndCap1.SetPosition(layout.Cap1Start);
        guide.EndCap1.RelativePoint = layout.CapVector;
        guide.EndCap2.SetPosition(layout.Cap2Start);
        guide.EndCap2.RelativePoint = layout.CapVector;
        text.SetPosition(textPosition);
#pragma warning restore CS0618
        text.HorizontalAlignment = isWidth ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        text.VerticalAlignment = VerticalAlignment.Center;
    }

    /// <summary>
    /// Whether the guide stays on its default side (above the object for width, left for height).
    /// It flips to the other side only when the default side would pass the camera's top/left (plus
    /// the ruler padding) and the other side fits before the camera's bottom/right; when neither side
    /// fits, it stays on the default side and slides over the object.
    /// </summary>
    internal static bool ChoosePreferredSide(float preferredMin, float flippedMax, float cameraMin, float cameraMax, float rulerPadding) =>
        preferredMin >= cameraMin + rulerPadding || flippedMax > cameraMax;

    /// <summary>
    /// How far to move a span so it ends inside the camera: no further than the camera's bottom/right
    /// edge, and no closer to the top/left edge than the ruler padding, which wins when both apply.
    /// </summary>
    internal static float GetShiftIntoCamera(float min, float max, float cameraMin, float cameraMax, float rulerPadding)
    {
        float shift = 0;
        if (max > cameraMax)
        {
            shift = cameraMax - max;
        }
        if (min + shift < cameraMin + rulerPadding)
        {
            shift = cameraMin + rulerPadding - min;
        }
        return shift;
    }

    internal static string? GetDimensionSuffix(DimensionUnitType unitType, bool isWidth)
    {
        return unitType switch
        {
            DimensionUnitType.MaintainFileAspectRatio => " File Aspect Ratio",
            DimensionUnitType.PercentageOfParent => "% Parent",
            DimensionUnitType.PercentageOfOtherDimension => isWidth ? "% Height" : "% Width",
            DimensionUnitType.PercentageOfSourceFile => "% File",
            DimensionUnitType.Ratio => " Ratio of Parent",
            DimensionUnitType.RelativeToChildren => " Relative to Children",
            DimensionUnitType.RelativeToParent => " Relative to Parent",
            DimensionUnitType.AbsoluteMultipliedByFontScale => " x Font Scale",
            DimensionUnitType.RelativeToMaxParentOrChildren => " Relative to Max of Parent or Children",
            _ => null
        };
    }

    #endregion

    /// <summary>Where one guide's line, end caps and text go, in world units.</summary>
    private readonly record struct GuideLayout(Vector2 LineStart, Vector2 LineVector, Vector2 Cap1Start, Vector2 Cap2Start,
        Vector2 CapVector, Vector2 TextPosition, Vector2 TextSize)
    {
        /// <summary>
        /// A guide along the object edge that starts at <paramref name="edgeStart"/> and runs
        /// <paramref name="length"/> along <paramref name="along"/>, drawn <paramref name="lineOffset"/>
        /// out along <paramref name="outward"/>, with its text centered past the line.
        /// </summary>
        public static GuideLayout Create(Vector2 edgeStart, Vector2 along, Vector2 outward, float length,
            float lineOffset, float endCapLength, float textOffset, Vector2 textSize)
        {
            Vector2 lineStart = edgeStart + outward * lineOffset;
            Vector2 lineVector = along * length;
            Vector2 cap1Start = lineStart + outward * endCapLength / 2;
            float textDepth = Math.Abs(outward.X) * textSize.X + Math.Abs(outward.Y) * textSize.Y;
            Vector2 textCenter = edgeStart + lineVector / 2 + outward * (textOffset + textDepth / 2);
            return new GuideLayout(lineStart, lineVector, cap1Start, cap1Start + lineVector, -outward * endCapLength,
                textCenter - textSize / 2, textSize);
        }

        /// <summary>The smallest and largest coordinate of the line, caps and text along <paramref name="axis"/>.</summary>
        public (float Min, float Max) GetSpan(Vector2 axis)
        {
            float min = float.MaxValue;
            float max = float.MinValue;
            foreach (Vector2 point in new[]
            {
                LineStart, LineStart + LineVector, Cap1Start, Cap1Start + CapVector, Cap2Start, Cap2Start + CapVector,
                TextPosition, TextPosition + TextSize
            })
            {
                float value = Vector2.Dot(point, axis);
                min = Math.Min(min, value);
                max = Math.Max(max, value);
            }
            return (min, max);
        }

        public GuideLayout Offset(Vector2 offset) => this with
        {
            LineStart = LineStart + offset,
            Cap1Start = Cap1Start + offset,
            Cap2Start = Cap2Start + offset,
            TextPosition = TextPosition + offset
        };
    }

    /// <summary>The line, end caps and text that measure one object.</summary>
    private sealed class DimensionGuide
    {
        // Above the overlay layer's Z 0 parts, such as the selection's origin lines (made on selection,
        // after the guide), and above the grid (Z 1).
        private const float GuideZ = 2;

        private readonly SystemManagers _systemManagers;

        public DimensionGuide(SystemManagers systemManagers, Layer layer, IToolFontService toolFontService)
        {
            _systemManagers = systemManagers;

            MiddleLine = new Line(systemManagers) { Name = "MiddleLine", Z = GuideZ };
            systemManagers.ShapeManager.Add(MiddleLine, layer);

            Text = CreateGuideText(systemManagers, layer, toolFontService, "Dimension display text", GuideZ);

            EndCap1 = new Line(systemManagers) { Name = "EndCap 1", Z = GuideZ };
            systemManagers.ShapeManager.Add(EndCap1, layer);

            EndCap2 = new Line(systemManagers) { Name = "EndCap 2", Z = GuideZ };
            systemManagers.ShapeManager.Add(EndCap2, layer);
        }

        public Line MiddleLine { get; }
        public Line EndCap1 { get; }
        public Line EndCap2 { get; }
        public Text Text { get; }

        public bool Visible
        {
            set
            {
                MiddleLine.Visible = value;
                EndCap1.Visible = value;
                EndCap2.Visible = value;
                Text.Visible = value;
            }
        }

        public void SetColor(Color lineColor, Color textColor)
        {
            EndCap1.Color = lineColor;
            EndCap2.Color = lineColor;
            MiddleLine.Color = lineColor;
            Text.Color = textColor;
        }

        public void Destroy()
        {
            _systemManagers.ShapeManager.Remove(EndCap1);
            _systemManagers.ShapeManager.Remove(EndCap2);
            _systemManagers.ShapeManager.Remove(MiddleLine);
            _systemManagers.TextManager.Remove(Text);
        }
    }
}
