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
    private readonly IUiSettingsService _uiSettingsService;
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
        _uiSettingsService = context.UiSettingsService;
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

        var left = asIpso.GetAbsoluteX();
        var absoluteWidth = asIpso.Width;

        var top = asIpso.GetAbsoluteY();
        var absoluteHeight = asIpso.Height;

        var topLeft = new Vector2(left, top);

        // Adjust the Font size based on the UI's scale. Instead of the Editors zoom level.
        // This should have ZERO affect for anyone not using UI level zoom
        float scaleFactor = (float)(_uiSettingsService.BaseFontSize / 12);
        float decreasedScaleFactor = scaleFactor * 0.75f;
        // divide by the global font scale - we don't want the Dimension Display to be affected by global
        // font scale
        float finalizedScaleFactor = (decreasedScaleFactor < 1 ? 1 : decreasedScaleFactor) / GraphicalUiElement.GlobalFontScale;

        // Keeps the text the same on-screen size at any editor zoom, scaled by the OS display scale.
        float adjustedScaleFactorWithEditorZoom = ToWorldOverlaySize(finalizedScaleFactor);

        // Apply zoom factors combined to the offsets and font scale
        float fromBodyOffset = 26 * adjustedScaleFactorWithEditorZoom;
        float endCapLength = 12 * adjustedScaleFactorWithEditorZoom;
        guide.Text.FontScale = adjustedScaleFactorWithEditorZoom;

        float lineWidth = Context.DisplayScale.DisplayScale;
        guide.MiddleLine.LinePixelWidth = lineWidth;
        guide.EndCap1.LinePixelWidth = lineWidth;
        guide.EndCap2.LinePixelWidth = lineWidth;

        var rotationMatrix = asIpso.GetAbsoluteRotationMatrix();
        var rotatedLeftDirection = new Vector2(rotationMatrix.Left().X, rotationMatrix.Left().Y);
        var rotatedRightDirection = new Vector2(rotationMatrix.Right().X, rotationMatrix.Right().Y);
        var rotatedUpDirection = new Vector2(rotationMatrix.Down().X, rotationMatrix.Down().Y);
        var rotatedDownDirection = new Vector2(rotationMatrix.Up().X, rotationMatrix.Up().Y);
        var extraTextOffset = ToWorldOverlaySize(4);

        if (_dimensionType == WidthOrHeight.Width)
        {
            UpdateWidthDisplay(guide, objectToUpdateTo, topLeft, absoluteWidth, fromBodyOffset,
                endCapLength, extraTextOffset, rotatedUpDirection, rotatedRightDirection,
                rotatedDownDirection);
        }
        else // height
        {
            UpdateHeightDisplay(guide, objectToUpdateTo, topLeft, absoluteHeight, fromBodyOffset,
                endCapLength, extraTextOffset, rotatedLeftDirection, rotatedRightDirection,
                rotatedDownDirection);
        }
    }

    private void UpdateWidthDisplay(DimensionGuide guide, GraphicalUiElement objectToUpdateTo, Vector2 topLeft,
        float absoluteWidth, float fromBodyOffset, float endCapLength, float extraTextOffset,
        Vector2 rotatedUpDirection, Vector2 rotatedRightDirection, Vector2 rotatedDownDirection)
    {
        string? suffix = GetDimensionSuffix(objectToUpdateTo.WidthUnits, isWidth: true);
        Text text = guide.Text;

#pragma warning disable CS0618 // these are plain renderables, not GraphicalUiElements, so the X/Y ambiguity does not apply
        guide.MiddleLine.SetPosition(topLeft + rotatedUpDirection * fromBodyOffset);
#pragma warning restore CS0618
        guide.MiddleLine.RelativePoint = rotatedRightDirection * absoluteWidth;

        if (suffix != null)
        {
            text.RawText = $"{objectToUpdateTo.Width:0.0}{suffix}\n({absoluteWidth:0.0} px)";
        }
        else
        {
            text.RawText = absoluteWidth.ToString("0.0");
        }

        var desiredPosition =
            topLeft +
            rotatedUpDirection * (fromBodyOffset + extraTextOffset + text.WrappedTextHeight) +
            rotatedRightDirection * (-text.WrappedTextWidth / 2 + absoluteWidth / 2);

        desiredPosition = ClampPositionToCamera(text, desiredPosition);

#pragma warning disable CS0618 // these are plain renderables, not GraphicalUiElements, so the X/Y ambiguity does not apply
        text.SetPosition(desiredPosition);
        text.HorizontalAlignment = HorizontalAlignment.Center;
        text.VerticalAlignment = VerticalAlignment.Center;

        guide.EndCap1.SetPosition(guide.MiddleLine.GetPosition() + rotatedUpDirection * endCapLength / 2.0f);
        guide.EndCap1.RelativePoint = rotatedDownDirection * endCapLength;

        guide.EndCap2.SetPosition(guide.MiddleLine.GetPosition() + rotatedRightDirection * absoluteWidth + rotatedUpDirection * endCapLength / 2.0f);
#pragma warning restore CS0618
        guide.EndCap2.RelativePoint = rotatedDownDirection * endCapLength;
    }

    private void UpdateHeightDisplay(DimensionGuide guide, GraphicalUiElement objectToUpdateTo, Vector2 topLeft,
        float absoluteHeight, float fromBodyOffset, float endCapLength, float extraTextOffset,
        Vector2 rotatedLeftDirection, Vector2 rotatedRightDirection, Vector2 rotatedDownDirection)
    {
        string? suffix = GetDimensionSuffix(objectToUpdateTo.HeightUnits, isWidth: false);
        Text text = guide.Text;

        // up is 0,1,0, which is actually down for Gum. Confusing, I know, but this results in the correct math
        guide.MiddleLine.X = (topLeft + rotatedLeftDirection * fromBodyOffset).X;
        guide.MiddleLine.Y = (topLeft + rotatedLeftDirection * fromBodyOffset).Y;

        guide.MiddleLine.RelativePoint = rotatedDownDirection * absoluteHeight;

        if (suffix != null)
        {
            text.RawText = $"{objectToUpdateTo.Height:0.0}{suffix}\n({absoluteHeight:0.0} px)";
        }
        else
        {
            text.RawText = absoluteHeight.ToString("0.0");
        }

        var desiredPosition = topLeft + rotatedDownDirection * .5f * absoluteHeight + rotatedLeftDirection * (fromBodyOffset + extraTextOffset);

        desiredPosition.X = desiredPosition.X - text.WrappedTextWidth;
        desiredPosition.Y = desiredPosition.Y - text.WrappedTextHeight / 2.0f;

        desiredPosition = ClampPositionToCamera(text, desiredPosition);

        text.Position = desiredPosition;
        text.VerticalAlignment = VerticalAlignment.Center;

#pragma warning disable CS0618 // these are plain renderables, not GraphicalUiElements, so the X/Y ambiguity does not apply
        guide.EndCap1.SetPosition(guide.MiddleLine.GetPosition() + rotatedLeftDirection * endCapLength / 2.0f);
        guide.EndCap1.RelativePoint = rotatedRightDirection * endCapLength;

        guide.EndCap2.SetPosition(guide.MiddleLine.GetPosition() + guide.MiddleLine.RelativePoint + rotatedLeftDirection * endCapLength / 2.0f);
#pragma warning restore CS0618
        guide.EndCap2.RelativePoint = rotatedRightDirection * endCapLength;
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

    private Vector2 ClampPositionToCamera(Text text, Vector2 desiredPosition)
    {
        var camera = Renderer.Self.Camera;

        if (desiredPosition.X + text.WrappedTextWidth > camera.AbsoluteRight)
        {
            desiredPosition.X = camera.AbsoluteRight - text.WrappedTextWidth;
        }

        float rulerPadding = ToWorldOverlaySize(12);

        if (desiredPosition.X < camera.AbsoluteLeft + rulerPadding)
        {
            desiredPosition.X = camera.AbsoluteLeft + rulerPadding;
        }

        if (desiredPosition.Y < camera.AbsoluteTop + rulerPadding)
        {
            desiredPosition.Y = camera.AbsoluteTop + rulerPadding;
        }
        if (desiredPosition.Y + text.WrappedTextHeight > camera.AbsoluteBottom)
        {
            desiredPosition.Y = camera.AbsoluteBottom - text.WrappedTextHeight;
        }

        return desiredPosition;
    }

    #endregion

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

            Text = new Text(systemManagers)
            {
                RenderBoundary = false,
                Width = null,
                Height = 0,
                Name = "Dimension display text",
                BitmapFont = toolFontService.ToolFont,
                Z = GuideZ,
            };
            systemManagers.TextManager.Add(Text, layer);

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
