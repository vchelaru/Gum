using System.Numerics;
using RenderingLibrary.Graphics;
using MathHelper = ToolsUtilitiesStandard.Helpers.MathHelper;
using Vector2 = System.Numerics.Vector2;
using Matrix = System.Numerics.Matrix4x4;
using System;

namespace RenderingLibrary
{
    public interface IPositionedSizedObject
    {
        float X { get; set; }
        float Y { get; set; }
        float Z { get; set; }
        float Rotation { get; set; }
        bool FlipHorizontal { get; set; }
        float Width { get; set; }
        float Height { get; set; }
        string? Name { get; set; }
        object? Tag { get; set; }
    }

    public static class IPositionedSizedObjectExtensionMethods
    {
        public static Matrix GetRotationMatrix(this IRenderableIpso ipso)
        {
            return Matrix.CreateRotationZ(-MathHelper.ToRadians(ipso.Rotation));
        }

        public static Matrix GetAbsoluteRotationMatrix(this IRenderableIpso ipso)
        {
            var flipHorizontal = ipso.GetAbsoluteFlipHorizontal();

            float rotationDegrees;
            if (flipHorizontal)
            {
                rotationDegrees = -ipso.GetAbsoluteRotation();
            }
            else
            {
                rotationDegrees = ipso.GetAbsoluteRotation();
            }

            return Matrix.CreateRotationZ(-MathHelper.ToRadians(rotationDegrees));
        }

        public static bool GetAbsoluteFlipHorizontal(this IRenderableIpso ipso)
        {
            var effectiveParentFlipHorizontal = ipso.Parent?.GetAbsoluteFlipHorizontal() ?? false;

            return ipso.FlipHorizontal != effectiveParentFlipHorizontal;
        }

        /// <summary>
        /// Returns the top-left world X coordinate of the argument RenderableIpso in screen space.
        /// </summary>
        /// <param name="ipso">The RenderableIpso to return the value for.</param>
        /// <returns>The world X coordinate.</returns>
        public static float GetAbsoluteX(this IRenderableIpso ipso)
        {
            if (ipso.Parent == null)
            {

                return ipso.X;
            }
            else
            {
                //var parentFlip = ipso.Parent.GetAbsoluteFlipHorizontal();

                //if (parentFlip)
                //{
                //    return
                //        -ipso.X - ipso.Width + 
                //        ipso.Parent.GetAbsoluteX() + ipso.Parent.Width;
                //}
                //else
                {
                    return ipso.X + ipso.Parent.GetAbsoluteX();
                }
            }
        }

        /// <summary>
        /// Returns the world Y coordinate of the argument RenderableIpso in screen space.
        /// </summary>
        /// <param name="ipso">The RenderableIpso to return the value for.</param>
        /// <returns>The world Y coordinate.</returns>
        public static float GetAbsoluteY(this IRenderableIpso ipso)
        {
            if (ipso.Parent == null)
            {
                return ipso.Y;
            }
            else
            {
                return ipso.Y + ipso.Parent.GetAbsoluteY();
            }
        }

        public static float GetAbsoluteLeft(this IRenderableIpso ipso)
        {
            return ipso.GetAbsoluteX();
        }

        public static float GetAbsoluteTop(this IRenderableIpso ipso)
        {
            return ipso.GetAbsoluteY();
        }

        public static float GetAbsoluteRight(this IRenderableIpso ipso)
        {
            return ipso.GetAbsoluteX() + ipso.Width;
        }

        public static float GetAbsoluteBottom(this IRenderableIpso ipso)
        {
            return ipso.GetAbsoluteY() + ipso.Height;
        }

        public static float GetAbsoluteCenterX(this IRenderableIpso ipso)
        {
            return ipso.GetAbsoluteX() + ipso.Width/2.0f;
        }

        public static float GetAbsoluteCenterY(this IRenderableIpso ipso)
        {
            return ipso.GetAbsoluteTop() + ipso.Height / 2.0f;
        }

        /// <summary>
        /// Returns the axis-aligned absolute bounds of <paramref name="ipso"/> in pixel space.
        /// Used by <c>Graphics.BatchKeyGroupedOrderer</c> for overlap testing when
        /// deciding whether two draws may be reordered past each other. Rotation is ignored
        /// (treated as an AABB of the unrotated rect); negative widths/heights are normalized.
        /// </summary>
        public static System.Drawing.Rectangle GetAbsoluteBounds(this IRenderableIpso ipso)
        {
            float x = ipso.GetAbsoluteX();
            float y = ipso.GetAbsoluteY();
            float right = x + ipso.Width;
            float bottom = y + ipso.Height;

            if (ipso.Width < 0)
            {
                float swap = x;
                x = right;
                right = swap;
            }
            if (ipso.Height < 0)
            {
                float swap = y;
                y = bottom;
                bottom = swap;
            }

            int ix = (int)System.MathF.Floor(x);
            int iy = (int)System.MathF.Floor(y);
            int iright = (int)System.MathF.Ceiling(right);
            int ibottom = (int)System.MathF.Ceiling(bottom);

            return new System.Drawing.Rectangle(ix, iy, iright - ix, ibottom - iy);
        }

        /// <summary>
        /// The layout box relative to the object's own top-left, with negative sizes normalized: the
        /// drawn bounds of a renderable that draws exactly inside its box
        /// (<see cref="Graphics.IDrawnBoundsRenderable"/>).
        /// </summary>
        public static void GetLocalLayoutBounds(this IPositionedSizedObject ipso,
            out float left, out float top, out float right, out float bottom)
        {
            float width = ipso.Width;
            float height = ipso.Height;
            left = System.Math.Min(0, width);
            right = System.Math.Max(0, width);
            top = System.Math.Min(0, height);
            bottom = System.Math.Max(0, height);
        }

        public static bool HasCursorOver(this IRenderableIpso ipso, float x, float y)
        {
            float absoluteX = ipso.GetAbsoluteX();
            float absoluteY = ipso.GetAbsoluteY();

            // put the cursor in object space:
            x -= absoluteX;
            y -= absoluteY;

            // normally it's negative, but we are going to * -1 to rotate the other way
            var matrix = Matrix.CreateRotationZ(-MathHelper.ToRadians(ipso.GetAbsoluteRotation()) * -1);

            var relativePosition = new Vector2(x, y);
            relativePosition = Vector2.Transform(relativePosition, matrix);

            bool isXInRange = false;
            if(ipso.Width < 0)
            {
                isXInRange = relativePosition.X <= 0 && relativePosition.X > ipso.Width;
            }
            else
            {
                isXInRange = relativePosition.X >= 0 && relativePosition.X < ipso.Width;
            }

            bool isYInRange = false;
            if(ipso.Height < 0)
            {
                isYInRange = relativePosition.Y <= 0 && relativePosition.Y > ipso.Height;
            }
            else
            {
                isYInRange = relativePosition.Y >= 0 && relativePosition.Y < ipso.Height;
            }

            return isXInRange && isYInRange;
        }


        /// <summary>
        /// Returns the topmost parent in the hierarchy, returning this if there is no parent.
        /// </summary>
        /// <param name="ipso">The argument ipso</param>
        /// <returns>The top parent</returns>
        public static IRenderableIpso GetTopParent(this IRenderableIpso ipso)
        {
            if (ipso.Parent == null)
            {
                return ipso;
            }
            else
            {
                return ipso.Parent.GetTopParent();
            }

        }

        /// <summary>
        /// True when a render-target container's rectangle is not on the axes its bake and composite
        /// clamp against: it is turned itself, or it composites inside the turned bake of a
        /// render-target ancestor, whose camera is in that ancestor's upright space while this
        /// container's position is in world space. A container turned only by a plain parent
        /// (absolute rotation 0) is axis-aligned on screen, so it still clamps.
        /// </summary>
        public static bool IsRenderTargetTurned(this IRenderableIpso ipso)
        {
            return ipso.GetAbsoluteRotation() != 0 || HasTurnedRenderTargetAncestor(ipso);
        }

        /// <summary>
        /// The absolute bounds of <paramref name="ipso"/> in the space a render-target bake draws in
        /// (#6618). A turned container bakes its children upright: the bake turns everything back by
        /// the container's absolute rotation about its absolute top-left, while a descendant's
        /// absolute position is where it sits turned in the world. A clip or cull rectangle for the
        /// bake must therefore start at the descendant's top-left turned back the same way. The
        /// rectangle stays axis-aligned: right and bottom add the unturned width and height, like
        /// <see cref="GetAbsoluteRight"/>, which is exact for a descendant turned only by the
        /// container. With no <paramref name="bakedContainer"/>, or one that is not turned, these
        /// are the plain absolute bounds.
        /// </summary>
        public static void GetAbsoluteBoundsInBake(this IRenderableIpso ipso, IRenderableIpso? bakedContainer,
            out float left, out float top, out float right, out float bottom) =>
            ipso.GetAbsoluteBoundsInBake(bakedContainer, ipso.GetAbsoluteLeft(), ipso.GetAbsoluteTop(),
                out left, out top, out right, out bottom);

        /// <summary>
        /// <see cref="GetAbsoluteBoundsInBake(IRenderableIpso, IRenderableIpso?, out float, out float, out float, out float)"/>
        /// from the <paramref name="absoluteLeft"/> and <paramref name="absoluteTop"/> the caller already
        /// has (the values of <see cref="GetAbsoluteLeft"/> and <see cref="GetAbsoluteTop"/>), so a walk
        /// that carries positions down the tree does not re-walk the parent chain for every renderable.
        /// </summary>
        internal static void GetAbsoluteBoundsInBake(this IRenderableIpso ipso, IRenderableIpso? bakedContainer,
            float absoluteLeft, float absoluteTop,
            out float left, out float top, out float right, out float bottom)
        {
            left = absoluteLeft;
            top = absoluteTop;

            float rotation = bakedContainer?.GetAbsoluteRotation() ?? 0;
            if (bakedContainer != null && rotation != 0)
            {
                float pivotX = bakedContainer.GetAbsoluteLeft();
                float pivotY = bakedContainer.GetAbsoluteTop();
                float radians = MathHelper.ToRadians(rotation);
                float cos = (float)System.Math.Cos(radians);
                float sin = (float)System.Math.Sin(radians);
                float dx = left - pivotX;
                float dy = top - pivotY;
                // Gum rotation is counterclockwise on a Y-down screen, so undoing it is +angle.
                left = pivotX + (dx * cos) - (dy * sin);
                top = pivotY + (dx * sin) + (dy * cos);
            }

            right = left + ipso.Width;
            bottom = top + ipso.Height;
        }

        static bool HasTurnedRenderTargetAncestor(IRenderableIpso ipso)
        {
            var parent = ipso.Parent;
            return parent != null &&
                ((parent.IsRenderTarget && parent.GetAbsoluteRotation() != 0) || HasTurnedRenderTargetAncestor(parent));
        }

        /// <summary>
        /// Returns the absolute rotation in degrees.
        /// </summary>
        /// <param name="ipso">The object for which to return rotation.</param>
        /// <param name="ignoreParentRotationIfRenderTarget">If true, then the parent's rotation is ignored if the parent
        /// is a render target. This is needed because a child's rotation should not be modified by its parent if the parent
        /// is a render target since the rotation is automatically cascaded.</param>
        /// <returns>The rotation in degrees.</returns>
        public static float GetAbsoluteRotation(this IRenderableIpso ipso, bool ignoreParentRotationIfRenderTarget = false)
        {
            var thisRotation = ipso.Rotation;

            if(ignoreParentRotationIfRenderTarget && ipso.IsRenderTarget)
            {
                thisRotation = 0;
            }

            if (ipso.Parent == null)
            {

                return thisRotation;
            }
            else
            {
                return thisRotation + ipso.Parent.GetAbsoluteRotation(ignoreParentRotationIfRenderTarget);
            }
        }

        //public static void (this IPositionedSizedObject instance, IPositionedSizedObject newParent)
        //{
        //    instance.Parent = newParent;

        //}

        [Obsolete("Use X or Y since this method is a little ambiguous when working with GraphicalUiElements")]
        public static Vector2 GetPosition(this IPositionedSizedObject ipso) => new Vector2(ipso.X, ipso.Y);

        [Obsolete("Use X or Y since this method is a little ambiguous when working with GraphicalUiElements")]
        public static void SetPosition(this IPositionedSizedObject ipso, Vector2 newPosition)
        {
            ipso.X = newPosition.X;
            ipso.Y = newPosition.Y;
        }
    }
}
