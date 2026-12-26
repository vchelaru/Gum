using System.Numerics;
using RenderingLibrary.Graphics;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;
using Matrix = System.Numerics.Matrix4x4;
using System;

namespace RenderingLibrary
{
    #region Enums

    public enum CameraCenterOnScreen
    {
        Center,
        TopLeft
    }

    #endregion

    public class Camera
    {
        #region Fields

        public Vector2 Position;

        #endregion

        #region Properties

        public float AbsoluteTop
        {
            get
            {
                if(this.CameraCenterOnScreen == CameraCenterOnScreen.Center)
                {
                    return Y - (ClientHeight / 2.0f) / Zoom;
                }
                else
                {
                    return Y;
                }
            }
            set
            {
                if(this.CameraCenterOnScreen == CameraCenterOnScreen.Center)
                {
                    Y = value + (ClientHeight / 2.0f) / Zoom;
                }
                else
                {
                    Y = value;
                }
            }
        }

        public float AbsoluteBottom => AbsoluteTop + ClientHeight / Zoom;

        public float AbsoluteLeft
        {
            get
            {
                if(this.CameraCenterOnScreen == CameraCenterOnScreen.Center)
                {
                    return X - (ClientWidth / 2.0f) / Zoom;
                }
                else
                {
                    return X;
                }
            }
            set
            {
                if(this.CameraCenterOnScreen == CameraCenterOnScreen.Center)
                {
                    X = value + (ClientWidth / 2.0f) / Zoom;
                }
                else
                {
                    X = value;
                }
            }
        }

        public float AbsoluteRight => AbsoluteLeft + ClientWidth / Zoom;


        public float X
        {
            get => Position.X;
            set => Position.X = value;
        }

        public float Y
        {
            get => Position.Y; 
            set => Position.Y = value; 
        }

        public int RenderingXOffset
        {
            get
            {
                return 0;// (int)(ClientWidth / 2 - (int)Position.X);
            }
        }

        public int RenderingYOffset
        {
            get
            {
                return 0;// (int)(ClientHeight / 2 - (int)Position.Y);
            }
        }

        public static float PixelPerfectOffsetX = .0f;
        public static float PixelPerfectOffsetY = .0f;

        /// <summary>
        /// Added to a draw's origin, in screen pixels, at fractional scale. An edge or texel boundary that lands
        /// exactly on a pixel center is resolved by float noise, so a glyph would rasterize differently once its
        /// block moves. The bias moves those ties off the exact boundary; it is far smaller than a pixel.
        /// </summary>
        internal const float TieBreakBiasInScreenPixels = 1f / 64f;

        public int ClientWidth { get; set; }

        public int ClientHeight { get; set; }

        public int ClientLeft { get; set; }
        public int ClientTop { get; set; }

        /// <summary>
        /// The zoom value for everything on this camera. Default value of 1.
        /// A value of 2 will make everything appear twice as large.
        /// </summary>
        public float Zoom
        {
            get;
            set;
        }


        public CameraCenterOnScreen CameraCenterOnScreen
        {
            get;
            set;
        }

        #endregion

        #region Methods


        public Camera()
        {
            Zoom = 1;
        }

        public Matrix GetTransformationMatrix(bool forRendering = false)
        {

            var x = X;
            var y = Y;
            var zoom = Zoom;
            var width = ClientWidth;
            var height = ClientHeight;

            //var effectiveX = x;
            //var effectiveY = y;
            //if(CameraCenterOnScreen != RenderingLibrary.CameraCenterOnScreen.Center)
            //{
            //    effectiveX = x + width / (2.0f * zoom);
            //    effectiveY = y + height / (2.0f * zoom);
            //}

            //effectiveX = ((int)(effectiveX * zoom)) / zoom;
            //effectiveY = ((int)(effectiveY * zoom)) / zoom;

            //return Camera.GetTransformationMatrix(effectiveX, effectiveY, zoom, width, height, forRendering);
            x = ((int)(x * zoom)) / zoom;
            y = ((int)(y * zoom)) / zoom;

            if (CameraCenterOnScreen == RenderingLibrary.CameraCenterOnScreen.Center)
            {
                if(ClientWidth % 2 == 1)
                {
                    x += .5f / zoom;
                }
                if(ClientHeight % 2 == 1)
                {
                    y += .5f / zoom;
                }
                // make local vars to make stepping in faster if debugging
                return GetTransformationMatrix(x, y, zoom, width, height, forRendering);
            }
            else
            {
                return Matrix.CreateTranslation(-x, -y, 0) *
                                         Matrix.CreateScale(new Vector3(zoom, zoom, 1));
            }
        }

        public static Matrix GetTransformationMatrix(float x, float y, float zoom, int clientWidth, int clientHeight, bool forRendering = false)
        {
            // Vic says - I don't know exactly why this code is needed. I don't understand it 
            // well enough to address it now, but I need to make this compile so I'm going to
            // refactor out the Renderer usage.
            if (RendererSettings.UsingEffect)
            {
                return
                    Matrix.CreateTranslation(new Vector3(-x, -y, 0)) *
                    Matrix.CreateScale(new Vector3(zoom, zoom, 1))
                   ;
            }
            else
            {

                return 
                    Matrix.CreateTranslation(new Vector3(-x, -y, 0)) *
                    Matrix.CreateScale(new Vector3(zoom, zoom, 1)) *
                    Matrix.CreateTranslation(new Vector3(clientWidth * 0.5f, clientHeight * 0.5f, 0));
            }
        }


        /// <summary>
        /// Overwrites this camera's <see cref="X"/>, <see cref="Y"/>, and <see cref="Zoom"/> by
        /// decomposing the supplied world-to-screen transform. This is the inverse of
        /// <see cref="GetTransformationMatrix(bool)"/> and is used by
        /// <c>GumService.Draw(Matrix)</c> so that callers can drive Gum's camera from a
        /// platform-native transform (raylib's <c>Camera2D</c> via <c>GetCameraMatrix2D</c>,
        /// MonoGame's view matrix, etc.). The current <see cref="CameraCenterOnScreen"/> mode
        /// selects which decomposition formula is applied, so set it before calling this if you
        /// are not using the default <see cref="CameraCenterOnScreen.Center"/>.
        ///
        /// Only translation and uniform scale are extracted. Rotation, shear, and non-uniform
        /// scale in the matrix render correctly (BeginMode2D/SpriteBatch consume the matrix
        /// verbatim), but Gum's layout, hit-testing, and <c>ScreenPixel</c> stroke resolution
        /// do not see rotation. If you need rotated input compensation, set the cursor transform
        /// separately.
        /// </summary>
        public void SetFromMatrix(Matrix matrix)
        {
            float zoom = matrix.M11;
            if (zoom == 0)
            {
                zoom = 1;
            }

            // Mirror the conditional in GetTransformationMatrix: the center translation
            // T(ClientWidth/2, ClientHeight/2) is only baked into the matrix in Center mode
            // when RendererSettings.UsingEffect is false. Otherwise the matrix is just
            // T(-x,-y) * S(zoom). Invert whichever form was produced.
            bool matrixIncludesCenterTranslation =
                CameraCenterOnScreen == CameraCenterOnScreen.Center &&
                !RendererSettings.UsingEffect;

            if (matrixIncludesCenterTranslation)
            {
                X = (ClientWidth * 0.5f - matrix.M41) / zoom;
                Y = (ClientHeight * 0.5f - matrix.M42) / zoom;
            }
            else
            {
                X = -matrix.M41 / zoom;
                Y = -matrix.M42 / zoom;
            }

            Zoom = zoom;
        }

        public void ScreenToWorld(float screenX, float screenY, out float worldX, out float worldY)
        {
            Matrix.Invert(GetTransformationMatrix(), out var matrix);

            Vector3 position = new Vector3(screenX, screenY, 0);
            Vector3 transformed = Vector3.Transform(position, matrix);

#if FRB
// FRB handles its own client offsets, so don't update those here:
            worldX = transformed.X;
            worldY = transformed.Y;
#else
            worldX = transformed.X - this.ClientLeft/this.Zoom;
            worldY = transformed.Y - this.ClientTop/this.Zoom;
#endif
        }

        public void WorldToScreen(float worldX, float worldY, out float screenX, out float screenY)
        {
            GetWorldToScreenTransform().Transform(worldX, worldY, out screenX, out screenY);
        }

        /// <summary>
        /// The mapping <see cref="WorldToScreen"/> applies, resolved once so many points can be
        /// mapped without rebuilding the matrix for each. It is a snapshot: resolve it again after
        /// the camera changes.
        /// </summary>
        public WorldToScreenTransform GetWorldToScreenTransform()
        {
            return new WorldToScreenTransform(GetTransformationMatrix(), ClientLeft / Zoom, ClientTop / Zoom);
        }
#endregion
    }

    /// <summary>
    /// A world-to-screen mapping resolved once from a <see cref="Camera"/>, or a camera and a
    /// <see cref="Layer"/>, by <see cref="Camera.GetWorldToScreenTransform"/> or
    /// <see cref="Layer.GetWorldToScreenTransform"/>, for mapping many points through the same
    /// camera state.
    /// </summary>
    public readonly struct WorldToScreenTransform
    {
        private readonly Matrix _matrix;
        private readonly float _offsetX;
        private readonly float _offsetY;

        /// <summary>
        /// Maps a world point by adding (<paramref name="offsetX"/>, <paramref name="offsetY"/>)
        /// and then transforming it by <paramref name="matrix"/>.
        /// </summary>
        public WorldToScreenTransform(Matrix matrix, float offsetX, float offsetY)
        {
            _matrix = matrix;
            _offsetX = offsetX;
            _offsetY = offsetY;
        }

        /// <summary>
        /// Maps a world-space point to screen space.
        /// </summary>
        public void Transform(float worldX, float worldY, out float screenX, out float screenY)
        {
            Vector3 position = new Vector3(worldX + _offsetX, worldY + _offsetY, 0);
            Vector3 transformed = Vector3.Transform(position, _matrix);

            screenX = transformed.X;
            screenY = transformed.Y;
        }
    }

    /// <summary>
    /// How a renderable whose ClipsChildren is true keeps its children inside its bounds (#8797).
    /// </summary>
    public enum ClipMode
    {
        /// <summary>
        /// A GPU scissor cuts children at the edges, so a child can be drawn partially. Entering and
        /// leaving the clip restarts the batch.
        /// </summary>
        Scissor,

        /// <summary>
        /// No scissor: a child that crosses the edges is not drawn, along with its children, so every
        /// child is drawn whole or not at all and the batch is not restarted. A child larger than the
        /// clip in either direction can never fit, so it is not drawn itself but its children are
        /// still tested one by one (a scrolling inner panel). Layout is not affected.
        /// </summary>
        Bounds,
    }

    /// <summary>
    /// A renderable that picks its <see cref="ClipMode"/>. A renderable that does not implement it
    /// clips with <see cref="ClipMode.Scissor"/>.
    /// </summary>
    public interface IClipModeSource
    {
        ClipMode ClipMode { get; }
    }

    /// <summary>
    /// What the render walk does with a renderable inside a <see cref="ClipMode.Bounds"/> clip.
    /// </summary>
    public enum BoundsClipResult
    {
        /// <summary>Fully inside the clip: drawn, children walked.</summary>
        Draw,
        /// <summary>Crosses the edge but could fit: skipped with its whole subtree.</summary>
        Skip,
        /// <summary>Larger than the clip: not drawn itself, children walked.</summary>
        WalkChildrenOnly,
    }

    /// <summary>
    /// Extensions that compute screen-space scissor rectangles from world-space
    /// renderable bounds. Lives in this file (rather than its own) to avoid having
    /// to add a new linked-Compile entry to every consumer csproj (FRB, RaylibGum,
    /// SokolGum, SkiaGum, etc.). Takes IRenderableIpso/Layer so kept off the Camera
    /// class itself — Camera should remain a pure transform primitive.
    /// </summary>
    public static class CameraScissorExtensions
    {
        /// <summary>
        /// When true (the default), the render walk skips any renderable that falls entirely outside
        /// the active clip rectangle, along with its whole subtree — avoiding draw and render-state
        /// work for scrolled-off content in ListBoxes, ScrollViewers, ComboBox dropdowns, and any
        /// clipping container. Set false to render all clipped content (e.g. if a renderable's
        /// visuals intentionally bleed far past its own bounds). See #2998.
        /// </summary>
        public static bool CullOffscreenWhenClipped = true;

        /// <summary>
        /// The <see cref="ClipMode"/> of <paramref name="renderable"/>; <see cref="ClipMode.Scissor"/>
        /// unless it implements <see cref="IClipModeSource"/>.
        /// </summary>
        public static ClipMode GetClipMode(IRenderableIpso renderable) =>
            renderable is IClipModeSource source ? source.ClipMode : ClipMode.Scissor;

        /// <summary>
        /// Whether <paramref name="renderable"/> clips its children with <see cref="ClipMode.Bounds"/>.
        /// </summary>
        public static bool ClipsByBounds(IRenderableIpso renderable) =>
            renderable.ClipsChildren && GetClipMode(renderable) == ClipMode.Bounds;

        /// <summary>
        /// The rule for a renderable inside a <see cref="ClipMode.Bounds"/> clip (#8797). Edges that
        /// touch the clip's edges count as inside. A renderable wider or taller than the clip can never
        /// be fully inside, so instead of hiding its whole subtree it is not drawn and its children are
        /// tested on their own.
        /// </summary>
        public static BoundsClipResult GetBoundsClipResult(System.Drawing.Rectangle bounds, System.Drawing.Rectangle clip)
        {
            if (bounds.Left >= clip.Left && bounds.Right <= clip.Right
                && bounds.Top >= clip.Top && bounds.Bottom <= clip.Bottom)
            {
                return BoundsClipResult.Draw;
            }
            if (bounds.Width > clip.Width || bounds.Height > clip.Height)
            {
                return BoundsClipResult.WalkChildrenOnly;
            }
            return BoundsClipResult.Skip;
        }

        /// <summary>
        /// Returns true when <paramref name="bounds"/> lies entirely outside <paramref name="clip"/>,
        /// expanded outward by <paramref name="margin"/> pixels on every side. Used by the off-screen
        /// render cull (#2998) to skip renderables that fall completely outside the active clip
        /// rectangle. A margin above 0 (the renderer's OffscreenCullMarginInPixels, default 0) keeps
        /// content that bleeds past its own bounds (drop shadows, borders) from being culled early.
        /// </summary>
        public static bool IsFullyOutside(System.Drawing.Rectangle bounds, System.Drawing.Rectangle clip, int margin)
        {
            return bounds.Right < clip.Left - margin
                || bounds.Left > clip.Right + margin
                || bounds.Bottom < clip.Top - margin
                || bounds.Top > clip.Bottom + margin;
        }

        public static System.Drawing.Rectangle GetScissorRectangleFor(this Camera camera, Layer? layer, IRenderableIpso? ipso) =>
            camera.GetScissorRectangleFor(layer, ipso, bakedContainer: null);

        /// <summary>
        /// Scissor rectangle for <paramref name="ipso"/> while drawing the bake of
        /// <paramref name="bakedContainer"/>, a render-target container whose children are baked
        /// upright (see <see cref="IPositionedSizedObjectExtensionMethods.GetAbsoluteBoundsInBake"/>, #6618).
        /// Pass null outside a bake.
        /// </summary>
        public static System.Drawing.Rectangle GetScissorRectangleFor(this Camera camera, Layer? layer, IRenderableIpso? ipso, IRenderableIpso? bakedContainer) =>
            camera.GetScissorRectangleFor(camera.GetWorldToScreenTransform(layer), ipso, bakedContainer);

        /// <summary>
        /// <see cref="GetScissorRectangleFor(Camera, Layer?, IRenderableIpso?, IRenderableIpso?)"/>
        /// through a <paramref name="worldToScreen"/> already resolved by
        /// <see cref="GetWorldToScreenTransform(Camera, Layer?)"/>, for mapping many renderables
        /// through the same camera state.
        /// </summary>
        public static System.Drawing.Rectangle GetScissorRectangleFor(this Camera camera, in WorldToScreenTransform worldToScreen, IRenderableIpso? ipso, IRenderableIpso? bakedContainer)
        {
            if (ipso == null)
            {
                return new System.Drawing.Rectangle(camera.ClientLeft, camera.ClientTop, camera.ClientWidth, camera.ClientHeight);
            }

            return camera.GetScissorRectangleFor(worldToScreen, ipso, bakedContainer, ipso.GetAbsoluteLeft(), ipso.GetAbsoluteTop());
        }

        /// <summary>
        /// Like <see cref="GetScissorRectangleFor"/>, but for renderables whose actual drawn extent
        /// can exceed their own declared bounds, expands the world-space Top/Bottom before
        /// transforming so the off-screen cull doesn't skip content that is still genuinely on
        /// screen. The only known case today is wrapped/multi-line text whose Height is an
        /// independent layout constraint rather than derived from its content — e.g. a multi-line
        /// Forms TextBox, which scrolls by moving Y while Height stays fixed to the visible box. Its
        /// <see cref="IText.WrappedTextHeight"/> (the actual rendered extent) can then be far larger
        /// than Height, so the object's own declared bounds drift entirely outside the clip as it
        /// scrolls, even though the currently-visible lines should still draw (#4144).
        ///
        /// The expansion is symmetric (both Top and Bottom, by the same excess) because this method
        /// doesn't know the text's vertical alignment (top/center/bottom) — a symmetric expansion is
        /// the smallest adjustment guaranteed to cover the true rendered span under any of the three.
        ///
        /// Used only for the off-screen cull decision (#2998) — <see cref="GetScissorRectangleFor"/>
        /// is still used, unmodified, to apply the actual GPU clip for ClipsChildren renderables, so
        /// this never changes what's visually cropped, only what gets culled.
        /// </summary>
        public static System.Drawing.Rectangle GetCullTestBoundsFor(this Camera camera, Layer? layer, IRenderableIpso ipso) =>
            camera.GetCullTestBoundsFor(layer, ipso, bakedContainer: null);

        /// <summary>
        /// <see cref="GetCullTestBoundsFor(Camera, Layer?, IRenderableIpso)"/> while drawing the bake of
        /// <paramref name="bakedContainer"/>, or null outside a bake (#6618).
        /// </summary>
        /// <param name="camera">The camera.</param>
        /// <param name="layer">The layer, or null.</param>
        /// <param name="ipso">The renderable to test.</param>
        /// <param name="bakedContainer">The render-target container being baked, or null.</param>
        public static System.Drawing.Rectangle GetCullTestBoundsFor(this Camera camera, Layer? layer, IRenderableIpso ipso, IRenderableIpso? bakedContainer) =>
            camera.GetCullTestBoundsFor(camera.GetWorldToScreenTransform(layer), ipso, bakedContainer);

        /// <summary>
        /// <see cref="GetCullTestBoundsFor(Camera, Layer?, IRenderableIpso, IRenderableIpso?)"/>
        /// through a <paramref name="worldToScreen"/> already resolved by
        /// <see cref="GetWorldToScreenTransform(Camera, Layer?)"/>, for mapping many renderables
        /// through the same camera state.
        /// </summary>
        public static System.Drawing.Rectangle GetCullTestBoundsFor(this Camera camera, in WorldToScreenTransform worldToScreen, IRenderableIpso ipso, IRenderableIpso? bakedContainer)
        {
            if (ipso == null)
            {
                return camera.GetScissorRectangleFor(worldToScreen, ipso, bakedContainer: null);
            }

            return camera.GetCullTestBoundsFor(worldToScreen, ipso, bakedContainer, ipso.GetAbsoluteLeft(), ipso.GetAbsoluteTop());
        }

        /// <summary>
        /// <see cref="GetCullTestBoundsFor(Camera, in WorldToScreenTransform, IRenderableIpso, IRenderableIpso?)"/>
        /// from the absolute left and top the caller already has, so a walk that carries positions
        /// down the tree does not re-walk the parent chain for every renderable.
        /// </summary>
        internal static System.Drawing.Rectangle GetCullTestBoundsFor(this Camera camera, in WorldToScreenTransform worldToScreen,
            IRenderableIpso ipso, IRenderableIpso? bakedContainer, float absoluteLeft, float absoluteTop)
        {
            ipso.GetAbsoluteBoundsInBake(bakedContainer, absoluteLeft, absoluteTop,
                out float left, out float worldTop, out float right, out float worldBottom);
            ExpandWorldTopBottomForWrappedTextExcess(ipso, ref worldTop, ref worldBottom);

            return camera.GetScissorRectangleForWorldBounds(worldToScreen, left, worldTop, right, worldBottom);
        }

        /// <summary>
        /// <see cref="GetScissorRectangleFor(Camera, in WorldToScreenTransform, IRenderableIpso?, IRenderableIpso?)"/>
        /// from the absolute left and top the caller already has.
        /// </summary>
        internal static System.Drawing.Rectangle GetScissorRectangleFor(this Camera camera, in WorldToScreenTransform worldToScreen,
            IRenderableIpso ipso, IRenderableIpso? bakedContainer, float absoluteLeft, float absoluteTop)
        {
            ipso.GetAbsoluteBoundsInBake(bakedContainer, absoluteLeft, absoluteTop,
                out float left, out float top, out float right, out float bottom);
            return camera.GetScissorRectangleForWorldBounds(worldToScreen, left, top, right, bottom);
        }

        /// <summary>
        /// The world-to-screen mapping the scissor and cull rectangles use: <paramref name="layer"/>'s
        /// (honoring its <c>LayerCameraSettings</c>) when supplied, else the camera's own.
        /// </summary>
        public static WorldToScreenTransform GetWorldToScreenTransform(this Camera camera, Layer? layer) =>
            layer != null ? layer.GetWorldToScreenTransform(camera) : camera.GetWorldToScreenTransform();

        /// <summary>
        /// Finds the <see cref="IWrappedText"/> for <paramref name="ipso"/> — either <paramref
        /// name="ipso"/> itself, or (the common case in a real Gum tree) the inner renderable it
        /// wraps via <see cref="IHasRenderableComponent"/>, since a layout wrapper like
        /// <c>GraphicalUiElement</c>/<c>TextRuntime</c> does not itself implement
        /// <see cref="IWrappedText"/> — only the renderable it contains does (#4144).
        /// </summary>
        private static IWrappedText? GetWrappedText(IRenderableIpso ipso) =>
            ipso as IWrappedText ?? (ipso as IHasRenderableComponent)?.RenderableComponent as IWrappedText;

        /// <summary>
        /// If <paramref name="ipso"/> is (or wraps) an <see cref="IWrappedText"/> whose actual
        /// rendered extent (<see cref="IText.WrappedTextHeight"/>) exceeds its declared
        /// <see cref="IPositionedSizedObject.Height"/>, widens <paramref name="worldTop"/>/
        /// <paramref name="worldBottom"/> by that excess on both edges. Shared by
        /// <see cref="GetCullTestBoundsFor"/> and any backend-specific cull check that computes its
        /// own world bounds (e.g. raylib's render-target-bake path) instead of going through it.
        /// </summary>
        public static void ExpandWorldTopBottomForWrappedTextExcess(IRenderableIpso ipso, ref float worldTop, ref float worldBottom)
        {
            IWrappedText? wrappedText = GetWrappedText(ipso);
            if (wrappedText != null)
            {
                float excess = wrappedText.WrappedTextHeight - ipso.Height;
                if (excess > 0)
                {
                    worldTop -= excess;
                    worldBottom += excess;
                }
            }
        }

        /// <summary>
        /// Core of <see cref="GetScissorRectangleFor"/>: transforms explicit world-space bounds into
        /// a clamped screen-space rectangle. Factored out so <see cref="GetCullTestBoundsFor"/> can
        /// reuse the exact same transform/clamp pipeline over an adjusted world Top/Bottom, without
        /// duplicating it.
        /// </summary>
        private static System.Drawing.Rectangle GetScissorRectangleForWorldBounds(
            this Camera camera, in WorldToScreenTransform worldToScreen, float worldLeft, float worldTop, float worldRight, float worldBottom)
        {
            worldToScreen.Transform(worldLeft, worldTop, out float screenX, out float screenY);

#if FRB
            // Layer.WorldToScreen / Camera.WorldToScreen intentionally skip the ClientLeft/Top
            // offset under FRB so FRB's own renderer doesn't double-apply it for sprite geometry.
            // But GraphicsDevice.ScissorRectangle is backbuffer-relative, not viewport-local, so
            // we have to add the offset back here or the scissor lands at backbuffer (0,0) when
            // the FRB camera DestinationRectangle is letterboxed away from the origin.
            screenX += camera.ClientLeft;
            screenY += camera.ClientTop;
#endif

            int left = global::RenderingLibrary.Math.MathFunctions.RoundToInt(screenX);
            int top = global::RenderingLibrary.Math.MathFunctions.RoundToInt(screenY);

            worldToScreen.Transform(worldRight, worldBottom, out screenX, out screenY);

#if FRB
            screenX += camera.ClientLeft;
            screenY += camera.ClientTop;
#endif

            int right = global::RenderingLibrary.Math.MathFunctions.RoundToInt(screenX);
            int bottom = global::RenderingLibrary.Math.MathFunctions.RoundToInt(screenY);

            int minX = camera.ClientLeft;
            int maxX = camera.ClientLeft + camera.ClientWidth;
            int minY = camera.ClientTop;
            int maxY = camera.ClientTop + camera.ClientHeight;

            left = System.Math.Clamp(left, minX, maxX);
            right = System.Math.Clamp(right, minX, maxX);
            top = System.Math.Clamp(top, minY, maxY);
            bottom = System.Math.Clamp(bottom, minY, maxY);

            int width = System.Math.Max(0, right - left);
            int height = System.Math.Max(0, bottom - top);

            return new System.Drawing.Rectangle(left, top, width, height);
        }
    }

    /// <summary>
    /// The camera-visible rectangle of a render-target container: its world-space bounds clamped to
    /// the camera's visible extent, plus the pixel size of that clamped region at the current zoom.
    /// A render-target container bakes and composites only this visible portion. When it is degenerate
    /// (zero natural size) or positioned entirely off-camera, the clamp collapses to a non-positive
    /// pixel size and <see cref="HasVisibleArea"/> is false — there is nothing to bake or composite,
    /// so the container's subtree renders nothing. Produced by
    /// <see cref="CameraRenderTargetExtensions.GetRenderTargetBounds"/>.
    /// </summary>
    public readonly struct RenderTargetBounds
    {
        public RenderTargetBounds(float left, float top, float right, float bottom, int width, int height)
        {
            Left = left;
            Top = top;
            Right = right;
            Bottom = bottom;
            Width = width;
            Height = height;
        }

        /// <summary>World-space left edge, clamped to the camera's visible left.</summary>
        public float Left { get; }
        /// <summary>World-space top edge, clamped to the camera's visible top.</summary>
        public float Top { get; }
        /// <summary>World-space right edge, clamped to the camera's visible right.</summary>
        public float Right { get; }
        /// <summary>World-space bottom edge, clamped to the camera's visible bottom.</summary>
        public float Bottom { get; }
        /// <summary>Pixel width of the clamped region at the current camera zoom.</summary>
        public int Width { get; }
        /// <summary>Pixel height of the clamped region at the current camera zoom.</summary>
        public int Height { get; }

        /// <summary>
        /// True when the clamped region has a positive pixel size — i.e. there is something to bake
        /// and composite. False for a degenerate (zero-size) or entirely off-camera container, whose
        /// render-target subtree renders nothing. This is the single skip-decision both backends
        /// share, replacing the copy-pasted <c>width &lt;= 0 || height &lt;= 0</c> guards.
        /// </summary>
        public bool HasVisibleArea => Width > 0 && Height > 0;
    }

    /// <summary>
    /// Computes the camera-visible bounds of a render-target container (#3478). Kept here in Camera.cs
    /// — alongside <see cref="CameraScissorExtensions"/> and for the same reason — so every backend
    /// (MonoGame, raylib, Sokol, Skia) shares one clamp + pixel-size implementation via the GumCommon
    /// source reference, instead of copy-pasting the Max/Min clamp math into each renderer. That
    /// duplication is what let the MonoGame and raylib render-target paths diverge in #3478; a single
    /// shared helper makes the consistency structural. Kept off the Camera class itself so Camera
    /// stays a pure transform primitive.
    /// </summary>
    public static class CameraRenderTargetExtensions
    {
        /// <summary>
        /// Clamps <paramref name="renderable"/>'s world-space bounds to <paramref name="camera"/>'s
        /// visible extent and returns that rectangle plus its pixel size at the current zoom. A
        /// render-target container bakes and composites only this visible portion; an off-camera or
        /// degenerate container yields a non-positive size (<see cref="RenderTargetBounds.HasVisibleArea"/>
        /// is false).
        /// </summary>
        public static RenderTargetBounds GetRenderTargetBounds(this Camera camera, IRenderableIpso renderable) =>
            camera.GetRenderTargetBounds(renderable, clampToCamera: true);

        /// <summary>
        /// The bounds a render-target container bakes at. With <paramref name="clampToCamera"/> false it is the
        /// whole rectangle at the current zoom, used when something else reads the baked image and needs all of
        /// it (#8987).
        /// </summary>
        public static RenderTargetBounds GetRenderTargetBounds(this Camera camera, IRenderableIpso renderable, bool clampToCamera)
        {
            float left = renderable.GetAbsoluteLeft();
            float right = renderable.GetAbsoluteRight();
            float top = renderable.GetAbsoluteTop();
            float bottom = renderable.GetAbsoluteBottom();
            // Clamping to the camera only works on screen axes; a turned container's rectangle is
            // not on them, so it bakes whole (#6602).
            if (clampToCamera && !renderable.IsRenderTargetTurned())
            {
                left = System.Math.Max(camera.AbsoluteLeft, left);
                right = System.Math.Min(camera.AbsoluteRight, right);
                top = System.Math.Max(camera.AbsoluteTop, top);
                bottom = System.Math.Min(camera.AbsoluteBottom, bottom);
            }

            int width = global::RenderingLibrary.Math.MathFunctions.RoundToInt((right - left) * camera.Zoom);
            int height = global::RenderingLibrary.Math.MathFunctions.RoundToInt((bottom - top) * camera.Zoom);

            return new RenderTargetBounds(left, top, right, bottom, width, height);
        }
    }
}
