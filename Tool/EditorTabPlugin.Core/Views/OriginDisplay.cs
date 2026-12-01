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

            ShapeManager.Self.Add(mXLine1, layer);
            ShapeManager.Self.Add(mXLine2, layer);

            mXOriginLine = new Line();
            mXOriginLine.Name = "Origin X Line";
            mXOriginLine.Color = Color.Red;
            ShapeManager.Self.Add(mXOriginLine, layer);

            mYOriginLine = new Line();
            mYOriginLine.Name = "Origin Y Line";
            mYOriginLine.Color = Color.Green;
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
            var parent = asGue.EffectiveParentGue;


            ApplyVisibility();

            float lineWidth = _displayScale.DisplayScale;
            mXOriginLine.LinePixelWidth = lineWidth;
            mYOriginLine.LinePixelWidth = lineWidth;
            mTopConnectorLine.LinePixelWidth = lineWidth;
            mLeftConnectorLine.LinePixelWidth = lineWidth;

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

            var parentFlips = false;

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
                            parentAbsoluteY += stackedDimensions[i] + parent.StackSpacing;
                        }
                    }
                    if (parent.ChildrenLayout == Managers.ChildrenLayout.TopToBottomStack)
                    {
                        for (int i = 0; i < asGue.StackedRowOrColumnIndex; i++)
                        {
                            parentAbsoluteX += stackedDimensions[i] + parent.StackSpacing;
                        }
                    }
                }
            }

            var parentAbsoluteRotation = 0.0f;

            if (parent != null)
            {
                parentAbsoluteRotation = parent.GetAbsoluteRotation();
            }

            float startX, startY;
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

            if (parentFlips)
            {
                var rotationMatrix = asGue.GetAbsoluteRotationMatrix();
                Vector3 offset = new Vector3(asGue.AbsoluteWidth, 0, 0);
                offset = Vector3.Transform(offset, rotationMatrix);
                selectedObjectX += offset.X;
                selectedObjectY += offset.Y;
            }
        }

        public void SetOriginXPosition(GraphicalUiElement asGue)
        {
            var parent = asGue.EffectiveParentGue;

            var parentFlips = false;

            if (parent != null)
            {
                parentFlips = parent.GetAbsoluteFlipHorizontal();
            }
             
            GetSelectedAbsoluteXAndY(asGue, parentFlips, out float selectedObjectX, out float selectedObjectY);


            Camera camera = Renderer.Self.Camera;

            // A line draws its thickness to one side, so each arm is shifted half its thickness
            // back across itself. The center sits on a pixel center and the arm ends a whole pixel
            // plus a quarter from it, so no edge of either arm passes through a pixel center and both
            // rasterize to the same mirrored staircase (#8690).
            Vector2 center = SnapToPixelCenter(camera, selectedObjectX, selectedObjectY);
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

        private static Vector2 SnapToPixelCenter(Camera camera, float worldX, float worldY)
        {
            camera.WorldToScreen(worldX, worldY, out float screenX, out float screenY);
            camera.ScreenToWorld(System.MathF.Floor(screenX) + 0.5f, System.MathF.Floor(screenY) + 0.5f, out float snappedX, out float snappedY);
            return new Vector2(snappedX, snappedY);
        }

    }
}
