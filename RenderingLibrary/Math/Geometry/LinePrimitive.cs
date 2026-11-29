using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary.Graphics;
using Vector2 = System.Numerics.Vector2;
using Color = System.Drawing.Color;
using Rectangle = System.Drawing.Rectangle;
using System.Numerics;
using ToolsUtilitiesStandard.Helpers;

namespace RenderingLibrary.Math.Geometry
{
    public class LinePrimitive
    {
        #region Fields

        /// <summary>
        /// Determines whether the line is broken up into separate segments or
        /// if it should be treated as one continual line.  This defaults to false.
        /// </summary>
        public bool BreakIntoSegments
        {
            get;
            set;
        }

        Texture2D? mTexture;

        /// <summary>
        /// The list of points relative to the LinePrimitive (in object space)
        /// </summary>
        List<Vector2> mVectors;

        /// <summary>
        /// Gets/sets the color of the primitive line object.
        /// </summary>
        public Color Color;

        /// <summary>
        /// Gets/sets the position of the primitive line object.
        /// </summary>
        public Vector2 Position;

        /// <summary>
        /// Gets/sets the render depth of the primitive line object (0 = front, 1 = back)
        /// </summary>
        public float Depth;

        public float LinePixelWidth = 1;

        /// <summary>
        /// Each segment's <see cref="LinePixelWidth"/> lies to the right of the segment's direction
        /// (screen space, Y down). When true it lies to the left instead. Defaults to false.
        /// </summary>
        public bool IsThicknessOnLeft;

        #endregion

        /// <summary>
        /// Gets the number of vectors which make up the primtive line object.
        /// </summary>
        public int VectorCount
        {
            get
            {
                return mVectors.Count;
            }
        }

        /// <summary>
        /// Creates a new primitive line object.
        /// </summary>
        /// <param name="singlePixelTexture">The texture to use when rendering the line.</param>
        public LinePrimitive(Texture2D? singlePixelTexture)
        {
            // create pixels
            mTexture = singlePixelTexture;

            Color = Color.White;
            Position = new Vector2(0, 0);
            Depth = 0;

            mVectors = new List<Vector2>();
        }

        /// <summary>
        /// Returns a copy with its own point list, so changing the copy's points, color or
        /// width leaves this primitive unchanged. The texture is shared.
        /// </summary>
        public LinePrimitive Clone()
        {
            LinePrimitive clone = (LinePrimitive)MemberwiseClone();
            clone.mVectors = new List<Vector2>(mVectors);
            return clone;
        }

        /// <summary>
        /// Adds a vector to the LinePrimitive object. The position is relative to the position of the LinePrimitive (object space)
        /// </summary>
        /// <param name="vector">The vector to add.</param>
        public void Add(Vector2 vector)
        {
            mVectors.Add(vector);
        }

        /// <summary>
        /// Adds a vector to the LinePrimitive object.
        /// </summary>
        /// <param name="x">The X position of the new point.</param>
        /// <param name="y">The Y position of the new point.</param>
        public void Add(float x, float y)
        {
            Add(new Vector2(x, y));
        }

        /// <summary>
        /// Insers a vector into the primitive line object.
        /// </summary>
        /// <param name="index">The index to insert it at.</param>
        /// <param name="vector">The vector to insert.</param>
        public void Insert(int index, Vector2 vector)
        {
            mVectors.Insert(index, vector);
        }

        public Vector2 PointAt(int index)
        {
            if (index >= mVectors.Count)
            {
                throw new IndexOutOfRangeException($"index:{index}, count{mVectors.Count}");
            }
            return mVectors[index];
        }

        /// <summary>
        /// Removes a vector from the primitive line object.
        /// </summary>
        /// <param name="vector">The vector to remove.</param>
        public void Remove(Vector2 vector)
        {
            mVectors.Remove(vector);
        }

        /// <summary>
        /// Removes a vector from the primitive line object.
        /// </summary>
        /// <param name="index">The index of the vector to remove.</param>
        public void RemoveAt(int index)
        {
            mVectors.RemoveAt(index);
        }

        /// <summary>
        /// Replaces a vector at the given index with the argument Vector2.
        /// </summary>
        /// <param name="index">What index to replace.</param>
        /// <param name="whatToReplaceWith">The new vector that will be placed at the given index</param>
        public void Replace(int index, Vector2 whatToReplaceWith)
        {
            mVectors[index] = whatToReplaceWith;
        }

        /// <summary>
        /// Clears all vectors from the primitive line object.
        /// </summary>
        public void ClearVectors()
        {
            mVectors.Clear();
        }

        /// <summary>
        /// Renders the primtive line object.
        /// </summary>
        /// <param name="spriteRenderer">The sprite renderer to use to render the primitive line object.</param>
        /// <param name="managers">The system managers to use. Can be null.</param>
        public void Render(SpriteRenderer spriteRenderer, SystemManagers? managers)
        {
            if(mTexture != null)
            {
                Render(spriteRenderer, managers, mTexture, .2f);
            }
        }

        /// <summary>
        /// Whether the last point repeats the first and the loop runs counterclockwise on screen (Y down),
        /// which puts each segment's right side, where its thickness lies, outside the loop.
        /// </summary>
        internal bool IsClosedCounterClockwise()
        {
            int count = mVectors.Count;
            if (count < 4 || mVectors[0] != mVectors[count - 1])
            {
                return false;
            }

            float doubleSignedArea = 0;
            for (int i = 0; i < count - 1; i++)
            {
                doubleSignedArea += mVectors[i].X * mVectors[i + 1].Y - mVectors[i + 1].X * mVectors[i].Y;
            }
            return doubleSignedArea < 0;
        }

        internal bool IsPointInside(float worldX, float worldY, System.Numerics.Matrix4x4 rotationMatrix)
        {
            bool b = false;

            var right = rotationMatrix.Right().ToVector2();
            var up = rotationMatrix.Up().ToVector2();

            for (int i = 0, j = mVectors.Count - 1; i < mVectors.Count; j = i++)
            {
                var atIRelative = mVectors[i];
                var atJRelative = mVectors[j];

                var atI = atIRelative.X * right + atIRelative.Y * up + Position;
                var atJ =atJRelative.X * right + atJRelative.Y * up + Position;

                if ((((atI.Y <= worldY) && (worldY < atJ.Y)) || ((atJ.Y <= worldY) && (worldY < atI.Y))) &&
                    (worldX < (atJ.X - atI.X) * (worldY - atI.Y) / (atJ.Y - atI.Y) + atI.X)) b = !b;
            }

            return b;
        }

        internal bool IntersectsRectangle(float left, float top, float right, float bottom, System.Numerics.Matrix4x4 rotationMatrix)
        {
            var rotatedRight = rotationMatrix.Right().ToVector2();
            var rotatedUp = rotationMatrix.Up().ToVector2();

            for (int i = 0, j = mVectors.Count - 1; i < mVectors.Count; j = i++)
            {
                var atI = mVectors[i].X * rotatedRight + mVectors[i].Y * rotatedUp + Position;
                var atJ = mVectors[j].X * rotatedRight + mVectors[j].Y * rotatedUp + Position;

                if (SegmentIntersectsRectangle(atI, atJ, left, top, right, bottom))
                {
                    return true;
                }
            }

            // No edge touches the rectangle, so it is either entirely inside or entirely outside.
            return IsPointInside(left, top, rotationMatrix);
        }

        // Liang-Barsky clip of the segment against the rectangle.
        private static bool SegmentIntersectsRectangle(Vector2 start, Vector2 end, float left, float top, float right, float bottom)
        {
            float tEnter = 0;
            float tExit = 1;
            float deltaX = end.X - start.X;
            float deltaY = end.Y - start.Y;

            return ClipAgainstEdge(-deltaX, start.X - left, ref tEnter, ref tExit) &&
                ClipAgainstEdge(deltaX, right - start.X, ref tEnter, ref tExit) &&
                ClipAgainstEdge(-deltaY, start.Y - top, ref tEnter, ref tExit) &&
                ClipAgainstEdge(deltaY, bottom - start.Y, ref tEnter, ref tExit);
        }

        private static bool ClipAgainstEdge(float p, float q, ref float tEnter, ref float tExit)
        {
            if (p == 0)
            {
                return q >= 0;
            }

            float t = q / p;
            if (p < 0)
            {
                if (t > tExit)
                {
                    return false;
                }
                if (t > tEnter)
                {
                    tEnter = t;
                }
            }
            else
            {
                if (t < tEnter)
                {
                    return false;
                }
                if (t < tExit)
                {
                    tExit = t;
                }
            }
            return true;
        }

        internal void SetPointAt(Vector2 point, int index)
        {
            mVectors[index] = point;
        }

        /// <summary>
        /// Y scale that stretches a source region <paramref name="sourceHeight"/> texels tall to a line
        /// <paramref name="linePixelWidth"/> screen pixels thick, independent of camera zoom.
        /// </summary>
        internal static float GetThicknessScale(float linePixelWidth, float cameraZoom, int sourceHeight) =>
            linePixelWidth / cameraZoom / sourceHeight;

        /// <summary>One sprite of a repeated-texture line: where it starts along the line, how long it is, and which texels it samples.</summary>
        internal readonly struct TextureRun
        {
            public TextureRun(float offset, float length, int sourceX, int sourceWidth)
            {
                Offset = offset;
                Length = length;
                SourceX = sourceX;
                SourceWidth = sourceWidth;
            }

            public float Offset { get; }
            public float Length { get; }
            public int SourceX { get; }
            public int SourceWidth { get; }
        }

        /// <summary>
        /// Splits a line of <paramref name="distance"/> world units into sprites that repeat a texture so every
        /// texel is exactly 1 / (repetitionsPerLength * textureWidth) world units wide. A texel width that
        /// varies with the line length rasterizes some dashes and gaps a pixel wider than the rest. The
        /// remainder shorter than one texel is drawn as a final, shortened texel.
        /// </summary>
        internal static int LayoutRepeatedTexture(float distance, int textureWidth, float repetitionsPerLength,
            out TextureRun first, out TextureRun second)
        {
            float texelWidth = 1f / (repetitionsPerLength * textureWidth);
            int wholeTexels = (int)(distance / texelWidth + 0.0001f);

            if (wholeTexels < 1)
            {
                // Shorter than one texel: only the first texel (the dash) fits.
                first = new TextureRun(0, distance, 0, 1);
                second = default;
                return 1;
            }

            float wholeLength = wholeTexels * texelWidth;
            float remainder = distance - wholeLength;

            if (remainder < texelWidth * 0.001f)
            {
                first = new TextureRun(0, wholeLength, 0, wholeTexels);
                second = default;
                return 1;
            }

            first = new TextureRun(0, wholeLength, 0, wholeTexels);
            second = new TextureRun(wholeLength, remainder, wholeTexels % textureWidth, 1);
            return 2;
        }

        public void Render(SpriteRenderer spriteRenderer, SystemManagers? managers,
            Texture2D textureToUse, float repetitionsPerLength, System.Drawing.Rectangle? sourceRectangle = null, float rotation = 0)
        {
            if (mVectors.Count < 2)
                return;

            Renderer renderer;
            if (managers == null)
            {
                renderer = Renderer.Self;
            }
            else
            {
                renderer = managers.Renderer;
            }

            //Vector2 offset = new Vector2(renderer.Camera.RenderingXOffset, renderer.Camera.RenderingYOffset);

            int extraStep = 0;
            if (BreakIntoSegments)
            {
                extraStep = 1;
            }

            int startIndex = 1;
            int endIndex = mVectors.Count;

            //////////////////TEMP TEMP, don't push this !!!
            //if (mVectors.Count == 5)
            //{
            //    endIndex = 2;
            //}

            var sourceRectangleToUse = sourceRectangle;

            var matrix = Matrix4x4.CreateRotationZ(-MathHelper.ToRadians(rotation));

            var right = new Vector2(matrix.M11, matrix.M12);
            var up = new Vector2(matrix.M21, matrix.M22);

            for (int i = startIndex; i < endIndex; i++)
            {
                Vector2 vector1 = mVectors[i - 1];
                Vector2 vector2 = mVectors[i];
                if (IsThicknessOnLeft)
                {
                    // Drawn from its end back to its start, the segment's thickness falls on the other side.
                    (vector1, vector2) = (vector2, vector1);
                }


                // rotation should be handled in the object creating "this"
                // Update December 24, 2024
                // why? that makes it much harder
                // to manage points.
                if (rotation != 0)
                {
                    var new1 = vector1.X * right + vector1.Y * up;
                    var new2 = vector2.X * right + vector2.Y * up;

                    vector1.X = new1.X;
                    vector1.Y = new1.Y;

                    vector2.X = new2.X;
                    vector2.Y = new2.Y;
                }

                // calculate the distance between the two vectors
                float distance = Vector2.Distance(vector1, vector2);

                Vector2 scale = new Vector2(distance, LinePixelWidth / renderer.CurrentZoom);


                if(sourceRectangle != null)
                {
                    sourceRectangleToUse = sourceRectangle;
                    scale = new Vector2(distance / sourceRectangle.Value.Width,
                        GetThicknessScale(LinePixelWidth, renderer.CurrentZoom, sourceRectangle.Value.Height));
                }
                else if (repetitionsPerLength == 0)
                {
                    sourceRectangleToUse = new Rectangle(
                        0,
                        0,
                        1,
                        1);
                }
                else
                {
                    float runAngle = (float)System.Math.Atan2((double)(vector2.Y - vector1.Y),
                        (double)(vector2.X - vector1.X));
                    var direction = new Vector2((float)System.Math.Cos(runAngle), (float)System.Math.Sin(runAngle));
                    var thickness = LinePixelWidth / renderer.CurrentZoom;

                    int runCount = LayoutRepeatedTexture(distance, textureToUse.Width, repetitionsPerLength, out var firstRun, out var secondRun);
                    for (int runIndex = 0; runIndex < runCount; runIndex++)
                    {
                        var run = runIndex == 0 ? firstRun : secondRun;
                        spriteRenderer.Draw(textureToUse,
                            Position + vector1 + direction * run.Offset,
                            new Rectangle(run.SourceX, 0, run.SourceWidth, textureToUse.Height),
                            Color,
                            runAngle,
                            Vector2.Zero,
                            new Vector2(run.Length / run.SourceWidth, thickness),
                            SpriteEffects.None,
                            Depth,
                            this,
                            renderer:null,
                            offsetPixel:false);
                    }

                    i += extraStep;
                    continue;
                }

                // stretch the pixel between the two vectors


                float angle = (float)System.Math.Atan2((double)(vector2.Y - vector1.Y),
                    (double)(vector2.X - vector1.X));

                spriteRenderer.Draw(textureToUse,
                    //offset + Position + vector1,
                    Position + vector1,
                    sourceRectangleToUse,
                    Color,
                    angle,
                    Vector2.Zero,
                    scale,
                    SpriteEffects.None,
                    Depth,
                    this,
                    renderer:null,
                    offsetPixel:false);

                // can't do this because of int position values...
                //spriteRenderer.Draw(textureToUse,
                //    new Rectangle(Position.X + vector1.X, Position.Y + vector1.Y, distance, 1),
                //    new Rectangle(0, 0, repetitions * textureToUse.Width, textureToUse.Height),
                //    Color,
                //    angle,
                //    Vector3.Zero,
                //    SpriteEffects.None,
                //    Depth,
                //    this);

                i += extraStep;
            }
        }

        /// <summary>
        /// Creates a circle starting from 0, 0.
        /// </summary>
        /// <param name="radius">The radius (half the width) of the circle.</param>
        /// <param name="sides">The number of sides on the circle (the more the detailed).</param>
        public void CreateCircle(float radius, int sides)
        {
            mVectors.Clear();

            float max = 2 * (float)System.Math.PI;
            float step = max / (float)sides;

            for (float theta = 0; theta < max; theta += step)
            {
                mVectors.Add(new Vector2(radius * (float)System.Math.Cos((double)theta),
                    radius * (float)System.Math.Sin((double)theta)));
            }

            // then add the first vector again so it's a complete loop
            mVectors.Add(new Vector2(radius * (float)System.Math.Cos(0),
                    radius * (float)System.Math.Sin(0)));
        }

        public void Shift(float x, float y)
        {
            Vector2 shiftAmount = new Vector2(x, y);
            for(int i = 0; i < mVectors.Count; i++)
            {
                mVectors[i] = mVectors[i] + shiftAmount;
            }
        }

    }
}
