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

        /// <summary>
        /// When true and the last point repeats the first, corners join like Skia's default stroke: a corner
        /// turning away from the thickness is mitered (beveled past a miter limit of 4), and a sharp corner
        /// turning toward it is trimmed so the outline stays inside its edges.
        /// </summary>
        internal bool JoinsClosedCorners;

        // Skia's default SKPaint.StrokeMiter.
        const float MiterLimit = 4;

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

            float thickness = LinePixelWidth / renderer.CurrentZoom;
            int segmentCount = endIndex - startIndex;
            bool joinsCorners = JoinsClosedCorners && !BreakIntoSegments && mVectors.Count >= 4 &&
                mVectors[0] == mVectors[mVectors.Count - 1];
            float[]? startExtensions = null;
            float[]? endExtensions = null;
            if (joinsCorners)
            {
                startExtensions = new float[segmentCount];
                endExtensions = new float[segmentCount];
                RenderCornerJoins(spriteRenderer, renderer, textureToUse, sourceRectangle, right, up, rotation != 0,
                    thickness, startExtensions, endExtensions);
            }

            for (int i = startIndex; i < endIndex; i++)
            {
                GetDrawnSegment(i - 1, right, up, rotation != 0, out Vector2 vector1, out Vector2 vector2);

                if (joinsCorners)
                {
                    float length = Vector2.Distance(vector1, vector2);
                    if (length > 0)
                    {
                        Vector2 segmentDirection = (vector2 - vector1) / length;
                        float joinedLength = length + startExtensions![i - 1] + endExtensions![i - 1];
                        if (joinedLength <= 0)
                        {
                            continue;
                        }
                        vector1 -= segmentDirection * startExtensions[i - 1];
                        vector2 = vector1 + segmentDirection * joinedLength;
                    }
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

                    int runCount = LayoutRepeatedTexture(distance, textureToUse.Width, repetitionsPerLength, out var firstRun, out var secondRun);
                    for (int runIndex = 0; runIndex < runCount; runIndex++)
                    {
                        var run = runIndex == 0 ? firstRun : secondRun;
                        spriteRenderer.Draw(textureToUse,
                            Position + vector1 + direction * run.Offset,
                            new Rectangle(run.SourceX, 0, run.SourceWidth, textureToUse.Height),
                            ContainerAlpha.ApplyTo(Color),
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
                    ContainerAlpha.ApplyTo(Color),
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
        /// The segment from point <paramref name="index"/> to the next, in the direction it is drawn (reversed
        /// when the thickness is on the left) and rotated.
        /// </summary>
        void GetDrawnSegment(int index, Vector2 right, Vector2 up, bool isRotated, out Vector2 start, out Vector2 end)
        {
            start = mVectors[index];
            end = mVectors[index + 1];
            if (IsThicknessOnLeft)
            {
                // Drawn from its end back to its start, the segment's thickness falls on the other side.
                (start, end) = (end, start);
            }

            // rotation should be handled in the object creating "this"
            // Update December 24, 2024
            // why? that makes it much harder
            // to manage points.
            if (isRotated)
            {
                start = start.X * right + start.Y * up;
                end = end.X * right + end.Y * up;
            }
        }

        /// <summary>
        /// Fills in or trims each corner of a closed loop so the outline matches Skia's mitered inside stroke.
        /// Each segment covers the strip of <paramref name="thickness"/> on its right. A corner turning away
        /// from the strips needs the miter between them: up to a right angle, extending both segments covers
        /// it exactly; past that, a bevel quad plus a sliced tip, or the bevel alone past the miter limit. A
        /// corner turning toward the strips sharper than a right angle makes each strip poke past the other
        /// edge, so both are shortened and end in a triangle that stops at the other edge.
        /// </summary>
        void RenderCornerJoins(SpriteRenderer spriteRenderer, Renderer renderer, Texture2D texture,
            Rectangle? sourceRectangle, Vector2 right, Vector2 up, bool isRotated, float thickness,
            float[] startExtensions, float[] endExtensions)
        {
            const float epsilon = 0.0001f;
            int segmentCount = startExtensions.Length;
            for (int incoming = 0; incoming < segmentCount; incoming++)
            {
                // The segment whose start is this one's end, in drawn order.
                int outgoing = IsThicknessOnLeft
                    ? (incoming + segmentCount - 1) % segmentCount
                    : (incoming + 1) % segmentCount;

                GetDrawnSegment(incoming, right, up, isRotated, out Vector2 incomingStart, out Vector2 corner);
                GetDrawnSegment(outgoing, right, up, isRotated, out _, out Vector2 outgoingEnd);
                float incomingLength = Vector2.Distance(incomingStart, corner);
                float outgoingLength = Vector2.Distance(corner, outgoingEnd);
                if (incomingLength < epsilon || outgoingLength < epsilon)
                {
                    continue;
                }

                Vector2 incomingDirection = (corner - incomingStart) / incomingLength;
                Vector2 outgoingDirection = (outgoingEnd - corner) / outgoingLength;
                float cross = incomingDirection.X * outgoingDirection.Y - incomingDirection.Y * outgoingDirection.X;
                float dot = Vector2.Dot(incomingDirection, outgoingDirection);

                if (cross > epsilon)
                {
                    // Turning toward the strips. Sharper than a right angle, trim by thickness * cot(interior angle).
                    // The trimmed ends become triangles that stop at the other edge.
                    if (dot < 0)
                    {
                        float trim = thickness * -dot / cross;
                        endExtensions[incoming] -= trim;
                        startExtensions[outgoing] -= trim;

                        Vector2 incomingTrimEnd = corner - incomingDirection * trim;
                        DrawSlicedTriangle(spriteRenderer, renderer, texture, sourceRectangle, incomingTrimEnd,
                            incomingTrimEnd + RightOf(incomingDirection) * thickness, corner);
                        Vector2 outgoingTrimStart = corner + outgoingDirection * trim;
                        DrawSlicedTriangle(spriteRenderer, renderer, texture, sourceRectangle, outgoingTrimStart,
                            outgoingTrimStart + RightOf(outgoingDirection) * thickness, corner);
                    }
                }
                else if (cross < -epsilon)
                {
                    float sine = -cross;
                    // Distance from the corner, along each segment, to the miter point: thickness * tan(turn / 2).
                    float miterExtension = thickness * (1 - dot) / sine;
                    if (dot >= 0)
                    {
                        endExtensions[incoming] += miterExtension;
                        startExtensions[outgoing] += miterExtension;
                        continue;
                    }

                    Vector2 incomingEdge = corner + RightOf(incomingDirection) * thickness;
                    Vector2 outgoingEdge = corner + RightOf(outgoingDirection) * thickness;
                    Vector2 bevelMiddle = (incomingEdge + outgoingEdge) / 2;
                    DrawQuad(spriteRenderer, texture, sourceRectangle, incomingEdge, outgoingEdge,
                        corner - bevelMiddle, Vector2.Distance(corner, bevelMiddle));

                    // The miter is 1 / cos(turn / 2) strokes long.
                    float cosineOfHalfTurn = (float)System.Math.Sqrt((1 + dot) / 2);
                    if (cosineOfHalfTurn * MiterLimit < 1)
                    {
                        continue;
                    }

                    Vector2 miterPoint = incomingEdge + incomingDirection * miterExtension;
                    DrawSlicedTriangle(spriteRenderer, renderer, texture, sourceRectangle, incomingEdge, outgoingEdge, miterPoint);
                }
            }
        }

        static Vector2 RightOf(Vector2 direction) => new Vector2(-direction.Y, direction.X);

        /// <summary>
        /// Draws a triangle, which a sprite cannot, as one-pixel slices parallel to its base. Each slice is as
        /// wide as the triangle at the slice's middle, so the edges are off by under half a pixel.
        /// </summary>
        void DrawSlicedTriangle(SpriteRenderer spriteRenderer, Renderer renderer, Texture2D texture,
            Rectangle? sourceRectangle, Vector2 baseStart, Vector2 baseEnd, Vector2 apex)
        {
            float baseLength = Vector2.Distance(baseStart, baseEnd);
            if (baseLength <= 0)
            {
                return;
            }
            Vector2 towardApex = RightOf((baseEnd - baseStart) / baseLength);
            float height = Vector2.Dot(apex - baseStart, towardApex);
            if (height < 0)
            {
                towardApex = -towardApex;
                height = -height;
            }
            if (height <= 0)
            {
                return;
            }

            int sliceCount = (int)System.Math.Ceiling(height * renderer.CurrentZoom);
            float sliceDepth = height / sliceCount;
            for (int slice = 0; slice < sliceCount; slice++)
            {
                float middle = (slice + 0.5f) / sliceCount;
                Vector2 backToSliceStart = towardApex * (sliceDepth / 2);
                DrawQuad(spriteRenderer, texture, sourceRectangle,
                    Vector2.Lerp(baseStart, apex, middle) - backToSliceStart,
                    Vector2.Lerp(baseEnd, apex, middle) - backToSliceStart,
                    towardApex, sliceDepth);
            }
        }

        /// <summary>
        /// Draws the rectangle with one side from <paramref name="edgeStart"/> to <paramref name="edgeEnd"/>,
        /// <paramref name="depth"/> deep toward <paramref name="towardDepth"/>.
        /// </summary>
        void DrawQuad(SpriteRenderer spriteRenderer, Texture2D texture, Rectangle? sourceRectangle,
            Vector2 edgeStart, Vector2 edgeEnd, Vector2 towardDepth, float depth)
        {
            float length = Vector2.Distance(edgeStart, edgeEnd);
            if (length <= 0 || depth <= 0)
            {
                return;
            }
            if (Vector2.Dot(RightOf(edgeEnd - edgeStart), towardDepth) < 0)
            {
                (edgeStart, edgeEnd) = (edgeEnd, edgeStart);
            }

            Rectangle source = sourceRectangle ?? new Rectangle(0, 0, 1, 1);
            float angle = (float)System.Math.Atan2(edgeEnd.Y - edgeStart.Y, edgeEnd.X - edgeStart.X);
            spriteRenderer.Draw(texture,
                Position + edgeStart,
                source,
                ContainerAlpha.ApplyTo(Color),
                angle,
                Vector2.Zero,
                new Vector2(length / source.Width, depth / source.Height),
                SpriteEffects.None,
                Depth,
                this,
                renderer: null,
                offsetPixel: false);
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
