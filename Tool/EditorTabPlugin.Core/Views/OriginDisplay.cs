using Gum.Services;
using Gum.Plugins.InternalPlugins.EditorTab.Services;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using RenderingLibrary.Math.Geometry;
using ToolsUtilitiesStandard.Helpers;
using MathHelper = ToolsUtilitiesStandard.Helpers.MathHelper;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;
using Color = System.Drawing.Color;
using Matrix = System.Numerics.Matrix4x4;

namespace Gum.Wireframe
{
    public class OriginDisplay
    {
        const float RadiusAtNoZoom = 5;

        Line mXLine1;
        Line mXLine2;

        /// <summary>The horizontal (X) offset line's color; the gradient guide's X offset line uses it too.</summary>
        public static readonly Color XOffsetLineColor = Color.Red;

        /// <summary>The vertical (Y) offset line's color; the gradient guide's Y offset line uses it too.</summary>
        public static readonly Color YOffsetLineColor = Color.Green;

        Line mXOriginLine; // red, horizontal
        Line mYOriginLine; // green, vertical

        Line mTopConnectorLine;  // dotted, closes the top of the offset box
        Line mLeftConnectorLine; // dotted, closes the left of the offset box

        bool _visible = true;
        bool _showOriginMarker = true;
        bool _showXOffsetLine = true;
        bool _showYOffsetLine = true;

        /// <summary>
        /// Master switch; nothing draws while false, whatever the per-part flags say.
        /// </summary>
        public bool Visible
        {
            get => _visible;
            set
            {
                _visible = value;
                ApplyVisibility();
            }
        }

        /// <summary>
        /// Whether the cross at the object's origin point draws.
        /// </summary>
        public bool ShowOriginMarker
        {
            get => _showOriginMarker;
            set
            {
                _showOriginMarker = value;
                ApplyVisibility();
            }
        }

        /// <summary>
        /// Whether the red horizontal line (parent origin to the object's X) and its dotted connector draw.
        /// </summary>
        public bool ShowXOffsetLine
        {
            get => _showXOffsetLine;
            set
            {
                _showXOffsetLine = value;
                ApplyVisibility();
            }
        }

        /// <summary>
        /// Whether the green vertical line (parent origin to the object's Y) and its dotted connector draw.
        /// </summary>
        public bool ShowYOffsetLine
        {
            get => _showYOffsetLine;
            set
            {
                _showYOffsetLine = value;
                ApplyVisibility();
            }
        }

        private void ApplyVisibility()
        {
            mXLine1.Visible = _visible && _showOriginMarker;
            mXLine2.Visible = _visible && _showOriginMarker;

            bool isXLineVisible = _visible && _showXOffsetLine;
            mXOriginLine.Visible = isXLineVisible;
            mTopConnectorLine.Visible = isXLineVisible;

            bool isYLineVisible = _visible && _showYOffsetLine;
            mYOriginLine.Visible = isYLineVisible;
            mLeftConnectorLine.Visible = isYLineVisible;
        }

        readonly ICanvasDisplayScale _displayScale;

        public OriginDisplay(Layer layer, ICanvasDisplayScale displayScale)
        {
            _displayScale = displayScale;

            mXLine1 = new Line();
            mXLine2 = new Line();
            mXLine1.Name = "Resize Handle X Line 1";
            mXLine2.Name = "Resize Handle X Line 2";

            mXOriginLine = new Line();
            mXOriginLine.Name = "Origin X Line";
            mXOriginLine.Color = XOffsetLineColor;
            ShapeManager.Self.Add(mXOriginLine, layer);

            mYOriginLine = new Line();
            mYOriginLine.Name = "Origin Y Line";
            mYOriginLine.Color = YOffsetLineColor;
            ShapeManager.Self.Add(mYOriginLine, layer);

            mTopConnectorLine = new Line();
            mTopConnectorLine.Name = "Origin Top Connector";
            mTopConnectorLine.Color = Color.FromArgb(127, 0, 128, 0); // transparent green, matches Y axis
            mTopConnectorLine.IsDotted = true;
            ShapeManager.Self.Add(mTopConnectorLine, layer);

            mLeftConnectorLine = new Line();
            mLeftConnectorLine.Name = "Origin Left Connector";
            mLeftConnectorLine.Color = Color.FromArgb(127, 255, 0, 0); // transparent red, matches X axis
            mLeftConnectorLine.IsDotted = true;
            ShapeManager.Self.Add(mLeftConnectorLine, layer);

            // Added last so the X draws in front of the offset lines that meet at its center;
            // the layer draws equal-Z renderables in the order they were added.
            ShapeManager.Self.Add(mXLine1, layer);
            ShapeManager.Self.Add(mXLine2, layer);
        }

        public void Destroy()
        {
            ShapeManager.Self.Remove(mXLine1);
            ShapeManager.Self.Remove(mXLine2);
            ShapeManager.Self.Remove(mXOriginLine);
            ShapeManager.Self.Remove(mYOriginLine);
            ShapeManager.Self.Remove(mTopConnectorLine);
            ShapeManager.Self.Remove(mLeftConnectorLine);
        }

        public void UpdateTo(GraphicalUiElement asGue)
        {
            ApplyVisibility();

            float lineWidth = _displayScale.DisplayScale;
            mXOriginLine.LinePixelWidth = lineWidth;
            mYOriginLine.LinePixelWidth = lineWidth;
            mTopConnectorLine.LinePixelWidth = lineWidth;
            mLeftConnectorLine.LinePixelWidth = lineWidth;

            GetOffsetLineStart(asGue, out float startX, out float startY, out bool parentFlips);

            GetSelectedAbsoluteXAndY(asGue, parentFlips, out float selectedObjectX, out float selectedObjectY);

            // Green vertical line: at child's X, from parent Y down to child's Y
            mYOriginLine.X = selectedObjectX;
            mYOriginLine.Y = startY;
            mYOriginLine.RelativePoint.X = 0;
            mYOriginLine.RelativePoint.Y = selectedObjectY - startY;

            // Red horizontal line: at child's Y, from parent X across to child's X position
            mXOriginLine.X = startX;
            mXOriginLine.Y = selectedObjectY;
            mXOriginLine.RelativePoint.X = selectedObjectX - startX;
            mXOriginLine.RelativePoint.Y = 0;

            // Dotted top connector: from parent origin horizontally to top of Y-axis line
            mTopConnectorLine.X = startX;
            mTopConnectorLine.Y = startY;
            mTopConnectorLine.RelativePoint.X = selectedObjectX - startX;
            mTopConnectorLine.RelativePoint.Y = 0;

            // Dotted left connector: from parent origin vertically down to start of X-axis line
            mLeftConnectorLine.X = startX;
            mLeftConnectorLine.Y = startY;
            mLeftConnectorLine.RelativePoint.X = 0;
            mLeftConnectorLine.RelativePoint.Y = selectedObjectY - startY;
        }

        /// <summary>
        /// The point the offset lines start from: the parent's origin point that the child's
        /// position is relative to.
        /// </summary>
        private static void GetOffsetLineStart(GraphicalUiElement asGue, out float startX, out float startY, out bool parentFlips)
        {
            var parent = asGue.EffectiveParentGue;

            // The child's position is relative
            // to the parent, but not always the
            // top left - depending on the XUnits
            // and YUnits. ParentOriginOffset contains
            // the point that the child is relative to, 
            // relative to the top-left of the parent.
            // In other words, if the child's XUnits is
            // PixelsFromRight, then the parentOriginOffsetX
            // will be the width of the parent.
            float parentOriginOffsetX;
            float parentOriginOffsetY;

            asGue.GetParentOffsets(out parentOriginOffsetX, out parentOriginOffsetY);

            // This currently has some confusing behavior:
            // If an object is part of a stacked parent, then
            // the offset line is correct if the parent is either
            // not wrapping, or if the object is not the first item
            // in a row/column. 
            // If the object is the first item in a row or column that
            // isn't the first, then the origin returned is the previous 
            // item's point, but the row/column index is added.

            float parentAbsoluteX = 0;
            float parentAbsoluteY = 0;

            parentFlips = false;

            // Offset of the child's row or column in a wrapping stack, in the parent's unrotated space.
            float rowOffsetX = 0;
            float rowOffsetY = 0;

            if (parent != null)
            {
                parentAbsoluteX = parent.GetAbsoluteX();
                parentAbsoluteY = parent.GetAbsoluteY();

                parentFlips = parent.GetAbsoluteFlipHorizontal();
                // Vic says - I believe this is all handled in asGue.GetParentOffsets above
                //if (parentFlips)
                //{
                //    var rotationMatrix = parent.GetAbsoluteRotationMatrix();
                //    Vector3 offset = new Vector3(parent.AbsoluteWidth, 0, 0);
                //    offset = Vector3.Transform(offset, rotationMatrix);
                //    parentOriginOffsetX += offset.X;
                //    parentOriginOffsetY += offset.Y;
                //}


                if (parent.ChildrenLayout != Managers.ChildrenLayout.Regular &&
                    parent.WrapsChildren &&
                    // Filled by the parent's stacking layout; null until it has stacked a visible child.
                    parent.StackedRowOrColumnDimensions is { } stackedDimensions)
                {
                    // The origin may actually be a new row/column, so let's get that:
                    if (parent.ChildrenLayout == Managers.ChildrenLayout.LeftToRightStack)
                    {
                        for (int i = 0; i < asGue.StackedRowOrColumnIndex; i++)
                        {
                            rowOffsetY += stackedDimensions[i] + parent.StackSpacing;
                        }
                    }
                    if (parent.ChildrenLayout == Managers.ChildrenLayout.TopToBottomStack)
                    {
                        for (int i = 0; i < asGue.StackedRowOrColumnIndex; i++)
                        {
                            rowOffsetX += stackedDimensions[i] + parent.StackSpacing;
                        }
                    }
                }

                // A reversing parent mirrors the child across itself, so the spot its offset is measured
                // from mirrors too.
                if (asGue.IsReversedByParentOn(Gum.Converters.XOrY.X))
                {
                    parentOriginOffsetX = asGue.GetReverseMirrorSize(Gum.Converters.XOrY.X) - parentOriginOffsetX - rowOffsetX;
                    rowOffsetX = 0;
                }
                if (asGue.IsReversedByParentOn(Gum.Converters.XOrY.Y))
                {
                    parentOriginOffsetY = asGue.GetReverseMirrorSize(Gum.Converters.XOrY.Y) - parentOriginOffsetY - rowOffsetY;
                    rowOffsetY = 0;
                }

                parentAbsoluteX += rowOffsetX;
                parentAbsoluteY += rowOffsetY;
            }

            var parentAbsoluteRotation = 0.0f;

            if (parent != null)
            {
                parentAbsoluteRotation = parent.GetAbsoluteRotation();
            }

            if (parentAbsoluteRotation == 0)
            {
                startX = parentOriginOffsetX + parentAbsoluteX;
                startY = parentOriginOffsetY + parentAbsoluteY;
            }
            else
            {
                var matrix = Matrix.CreateRotationZ(-MathHelper.ToRadians(parentAbsoluteRotation));

                var rotatedVector = parentOriginOffsetX * matrix.Right() + parentOriginOffsetY * matrix.Up();

                startX = rotatedVector.X + parentAbsoluteX;
                startY = rotatedVector.Y + parentAbsoluteY;
            }
        }

        public void SetColor(Color color)
        {
            mXLine1.Color = color;
            mXLine2.Color = color;
            // mXOriginLine and mYOriginLine have fixed colors (red and green)
        }

        private static void GetSelectedAbsoluteXAndY(GraphicalUiElement asGue, bool parentFlips, out float selectedObjectX, out float selectedObjectY)
        {
            selectedObjectX = asGue.AbsoluteX;
            selectedObjectY = asGue.AbsoluteY;

            // A flipping or reversing parent measures the child's offset to its opposite edge.
            bool usesRightEdge = parentFlips != asGue.IsReversedByParentOn(Gum.Converters.XOrY.X);
            bool usesBottomEdge = asGue.IsReversedByParentOn(Gum.Converters.XOrY.Y);

            if (usesRightEdge || usesBottomEdge)
            {
                var rotationMatrix = asGue.GetAbsoluteRotationMatrix();
                Vector3 offset = new Vector3(
                    usesRightEdge ? asGue.AbsoluteWidth : 0,
                    usesBottomEdge ? asGue.AbsoluteHeight : 0,
                    0);
                offset = Vector3.Transform(offset, rotationMatrix);
                selectedObjectX += offset.X;
                selectedObjectY += offset.Y;
            }
        }

        public void SetOriginXPosition(GraphicalUiElement asGue)
        {
            GetOffsetLineStart(asGue, out float startX, out float startY, out bool parentFlips);
            GetSelectedAbsoluteXAndY(asGue, parentFlips, out float selectedObjectX, out float selectedObjectY);

            Camera camera = Renderer.Self.Camera;
            float thicknessInPixels = _displayScale.DisplayScale;

            // The X crosses on the pixel where the green and red offset lines meet. Each of those
            // lines draws its thickness to one side: the green one to the left while it runs down
            // and to the right while it runs up, the red one below while it runs right and above
            // while it runs left.
            camera.WorldToScreen(selectedObjectX, selectedObjectY, out float screenX, out float screenY);
            float crossingX = PixelCenterInBand(screenX, thicknessInPixels, isBandBeforeEdge: selectedObjectY >= startY);
            float crossingY = PixelCenterInBand(screenY, thicknessInPixels, isBandBeforeEdge: selectedObjectX < startX);
            camera.ScreenToWorld(crossingX, crossingY, out float centerX, out float centerY);
            Vector2 center = new Vector2(centerX, centerY);

            // Each arm is shifted half its thickness back across itself, and the arm ends a whole
            // pixel plus a quarter from the crossing, so no edge of either arm passes through a
            // pixel center and both rasterize to the same mirrored staircase (#8690).
            float offsetInPixels = System.MathF.Floor(RadiusAtNoZoom * 1.5f * _displayScale.DisplayScale) + 0.25f;
            float offset = offsetInPixels / camera.Zoom;
            float halfThicknessAlongAxis = _displayScale.ToWorld(0.5f, camera.Zoom) / System.MathF.Sqrt(2);

            mXLine1.X = center.X - offset + halfThicknessAlongAxis;
            mXLine1.Y = center.Y - offset - halfThicknessAlongAxis;

            mXLine2.X = center.X - offset - halfThicknessAlongAxis;
            mXLine2.Y = center.Y + offset - halfThicknessAlongAxis;

            mXLine1.LinePixelWidth = _displayScale.DisplayScale;
            mXLine2.LinePixelWidth = _displayScale.DisplayScale;

            mXLine1.RelativePoint = new Vector2(offset * 2, offset * 2);
            mXLine2.RelativePoint = new Vector2(offset * 2, -offset * 2);
        }

        /// <summary>
        /// The middle pixel center a line of <paramref name="thickness"/> pixels covers when its
        /// edge is at <paramref name="edge"/> and its thickness is before or after that edge. A
        /// pixel counts when its center is inside the band, its first edge included and its last
        /// excluded.
        /// </summary>
        private static float PixelCenterInBand(float edge, float thickness, bool isBandBeforeEdge)
        {
            float start = isBandBeforeEdge ? edge - thickness : edge;
            float firstCenter = System.MathF.Ceiling(start - 0.5f) + 0.5f;
            float centerCount = System.MathF.Ceiling(start + thickness - 0.5f) - System.MathF.Ceiling(start - 0.5f);
            return firstCenter + System.MathF.Max(0, System.MathF.Floor((centerCount - 1) / 2));
        }

    }
}
