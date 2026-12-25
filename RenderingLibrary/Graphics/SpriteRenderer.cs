using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary.Graphics.Fonts;
using RenderingLibrary.Math;
using System;
using System.Collections.Generic;
using MathHelper = ToolsUtilitiesStandard.Helpers.MathHelper;
using Vector2 = System.Numerics.Vector2;
using Color = System.Drawing.Color;
using Rectangle = System.Drawing.Rectangle;
using Matrix = System.Numerics.Matrix4x4;

namespace RenderingLibrary.Graphics;

public enum DimensionSnapping
{
    /// <summary>
    /// Snaps each side (top, bottom, left, and right) independently.
    /// For example, the bottom
    /// will get rounded to the nearest screen pixel regardless of
    /// the height of an object
    /// </summary>
    SideSnapping,
    /// <summary>
    /// Snaps 
    /// </summary>
    DimensionSnapping
}

/// <summary>
/// One texture draw as <see cref="SpriteRenderer"/> would hand it to the SpriteBatch. A draw given a
/// destination rectangle has <see cref="DestinationRectangle"/> set and no position or scale.
/// </summary>
internal readonly record struct SpriteDrawCommand(Texture2D Texture, Vector2 Position, Rectangle? DestinationRectangle,
    Rectangle? SourceRectangle, Color Color, float Rotation, Vector2 Origin, Vector2 Scale, SpriteEffects Effects, float Depth);

public class SpriteRenderer
{
    #region Fields

    // These are created in Initialize; the SpriteRenderer is not usable before that.
    private SpriteBatchStack mSpriteBatch = null!;

    RasterizerState scissorTestEnabled = null!;
    RasterizerState scissorTestDisabled = null!;

    SamplerState linearWrapWithMipBias = null!;
    SamplerState pointWrapWithMipBias = null!;
    SamplerState linearClampWithMipBias = null!;
    SamplerState pointClampWithMipBias = null!;

    BasicEffect basicEffect = null!;

    /// <summary>
    /// Optional consumer-supplied transform that <b>composes on top of</b> the camera-derived
    /// view (it does not replace it). Set by <c>Renderer.Begin(spriteBatchMatrix)</c> /
    /// <c>GumBatch.Begin(matrix)</c> for the duration of one Begin/End pair. When non-null,
    /// the effective view becomes <c>ForcedMatrix * GetZoomAndMatrix(layer, camera)</c> on
    /// both the sprite path (basicEffect.View) and the shape path (the view fed into
    /// <c>ShapeBatch.Begin</c> via <see cref="CurrentTransformMatrix"/>).
    ///
    /// <para>If you also set <c>Renderer.Camera.Zoom</c>, the zoom is applied <b>twice</b>
    /// (once via the camera, once via your matrix). Pick one source — typically: leave
    /// <c>ForcedMatrix</c> null and drive scaling via <c>Camera.Zoom</c>, OR pass a
    /// transform here and leave <c>Camera.Zoom = 1</c>.</para>
    /// </summary>
    public Microsoft.Xna.Framework.Matrix? ForcedMatrix { get; set; }

    /// <summary>
    /// The transform matrix currently applied to the active SpriteBatch, or null if no batch
    /// is active. Custom batches (e.g. Apos.Shapes ShapeBatch) read this so their view matrix
    /// stays in sync with SpriteBatch — without it, anything drawn outside SpriteBatch would
    /// ignore camera zoom and any matrix passed to GumBatch.Begin.
    /// </summary>
    public Microsoft.Xna.Framework.Matrix? CurrentTransformMatrix => mSpriteBatch?.CurrentParameters?.TransformMatrix;

    /// <summary>
    /// The scissor rectangle currently active on the SpriteBatch, or null when scissor
    /// testing is disabled (e.g. outside any ClipsChildren container). Custom batches read
    /// this to honor the same clip region — without it, anything drawn outside SpriteBatch
    /// (e.g. Apos.Shapes shapes) renders unclipped even when a parent has ClipsChildren=true.
    /// </summary>
    public System.Drawing.Rectangle? CurrentScissorRectangle
    {
        get
        {
            var current = mSpriteBatch?.CurrentParameters;
            if (current?.RasterizerState?.ScissorTestEnable == true)
            {
                return current.Value.ScissorRectangle;
            }
            return null;
        }
    }

    /// <summary>
    /// The underlying MonoGame <see cref="SpriteBatch"/> used for all sprite and text
    /// rendering. Exposed so consumers (e.g. <see cref="GumBatch"/> users mixing their
    /// own draw calls with Gum's immediate-mode rendering) can issue draws into the
    /// same batch between Begin/End without managing a second SpriteBatch.
    /// </summary>
    public SpriteBatch SpriteBatch => mSpriteBatch.SpriteBatch;

    /// <summary>
    /// The shared scissor-enabled RasterizerState used by Sprite clipping. Exposed so
    /// custom batches (Apos.Shapes ShapeBatch via RenderableShapeBase.StartBatch) can
    /// pass the same rasterizer state to their Begin call and produce identical scissor
    /// behavior. Returns null until <see cref="Initialize(GraphicsDevice)"/> has run.
    /// </summary>
    public RasterizerState ScissorTestRasterizerState => scissorTestEnabled;

    public IEnumerable<BeginParameters> LastFrameDrawStates
    {
        get
        {
            return mSpriteBatch.LastFrameDrawStates;
        }
    }

    /// <summary>
    /// The current depth of the underlying <see cref="SpriteBatchStack"/>'s render-state stack.
    /// Exposed for tests that guard against the state stack growing unbounded across frames
    /// (issue #1934): on NET8+ the per-layer <c>EndSpriteBatch</c> pop is compiled out, so the
    /// per-frame reset in <see cref="SpriteBatchStack.ClearPerformanceRecordingVariables"/> is
    /// what keeps this bounded. Returns 0 before <see cref="Initialize(GraphicsDevice)"/> has run.
    /// </summary>
    public int RenderStateStackDepth => mSpriteBatch?.StackCount ?? 0;

    #endregion

    #region Properties

    internal float CurrentZoom
    {
        get;
        set;
    }

    /// <summary>
    /// Where text drawn with this renderer gets larger or smaller letters for the current zoom, or null (the
    /// default) to draw every letter from the text's own font.
    /// </summary>
    internal IGlyphFontSource? GlyphFontSource { get; set; }

    /// <summary>
    /// Whether a FONT GLYPH's destination origin gets snapped to the nearest device pixel even when
    /// the effective scale (zoom * sprite scale) isn't a whole number -- e.g. font oversampling or a
    /// resize-driven camera zoom, both of which produce arbitrary fractional scales. Scoped to
    /// <see cref="DimensionSnapping.DimensionSnapping"/> draws (font glyphs) only: a glyph's origin
    /// is safe to snap independently of its (unsnapped) dimensions, since glyph cells don't need
    /// edge-to-edge continuity with unrelated neighbors the way stacked/adjacent sprites do.
    /// <see cref="DimensionSnapping.SideSnapping"/> draws (NineSlice pieces, generic stacked sprites)
    /// are unaffected by this toggle and keep the original coupled behavior -- their shared edges
    /// only line up when position and dimensions snap together, which requires
    /// <c>isIntegerScale</c> either way. Defaults to true (the fix); set to false to reproduce the
    /// old unsnapped-at-any-non-integer-scale glyph behavior for comparison.
    /// </summary>
    public static bool SnapPositionEvenWhenScaled = true;

    /// <summary>
    /// Added to a draw's origin at fractional scale (see <see cref="ShouldApplyTieBreakBias"/>). An
    /// edge or texel boundary that lands exactly on a pixel center is resolved by float noise that
    /// depends on the absolute position and varies along a stretched quad, so a glyph rasterizes
    /// differently once its block moves and a NineSlice's middle pieces step by a pixel along their
    /// edges. The bias moves those ties off the exact boundary; it is far smaller than a pixel.
    /// </summary>
    private const float TieBreakBiasInScreenPixels = 1f / 64f;

    /// <summary>
    /// Whether a draw gets <see cref="TieBreakBiasInScreenPixels"/>: every unrotated draw at a
    /// fractional effective scale, snapped (font glyphs) or not (NineSlice pieces, sprites). At
    /// integer scale both the origin and the size snap to whole pixels, so there are no ties to break
    /// and the output is unchanged.
    /// </summary>
    internal static bool ShouldApplyTieBreakBias(bool isRotationNearZero, bool offsetPixel, bool isIntegerScale) =>
        isRotationNearZero && offsetPixel && !isIntegerScale;

    /// <summary>
    /// Decision core behind the main <c>Draw</c> overload's pixel-snapping: whether to snap a
    /// sprite's destination origin to the nearest device pixel. At integer scale, snapping is always
    /// safe (matches pre-fix behavior for every draw kind). At non-integer scale, snapping is safe
    /// only for <see cref="DimensionSnapping.DimensionSnapping"/> draws (font glyphs, gated by
    /// <see cref="SnapPositionEvenWhenScaled"/>) -- <see cref="DimensionSnapping.SideSnapping"/>
    /// draws (NineSlice, stacked sprites) must stay coupled to dimension snapping or adjacent pieces'
    /// edges drift apart. Split out so the decision is unit-testable without a live GraphicsDevice.
    /// </summary>
    internal static bool ShouldSnapPosition(bool isRotationNearZero, bool offsetPixel, bool isIntegerScale, DimensionSnapping dimensionSnapping) =>
        isRotationNearZero && offsetPixel &&
        (isIntegerScale || (SnapPositionEvenWhenScaled && dimensionSnapping == DimensionSnapping.DimensionSnapping));

    /// <summary>
    /// The scissor rectangle handed to SpriteBatch. Unclipped draws disable the scissor test, so the
    /// rect is normally ignored, but MonoGame 3.8.6 DesktopGL's Clear can re-enable the GL scissor
    /// test from a stale state and leave it on with this rect, which clips the frame to the rect
    /// (blank if it is 0x0, #5947). <paramref name="unclippedBounds"/> is the device's viewport
    /// bounds: the region MonoGame treats as the default scissor, which follows a bound render
    /// target and is read without allocating. A smaller rect such as the camera's client rect would
    /// still clip what lies outside it (#5950).
    /// </summary>
    internal static Rectangle GetEffectiveScissorRectangle(Rectangle? clipRectangle, Rectangle unclippedBounds)
    {
        if (clipRectangle is not Rectangle clip)
        {
            return unclippedBounds;
        }

        // Make sure values of with and height are never less than 0:
        if (clip.Width < 0)
        {
            clip.Width = 0;
        }
        if (clip.Height < 0)
        {
            clip.Height = 0;
        }
        return clip;
    }

    #endregion

    public void Initialize(GraphicsDevice graphicsDevice)
    {
        mSpriteBatch = new SpriteBatchStack(graphicsDevice);

        CreateRasterizerStates();
        CreateSamplerStates();

        CreateBasicEffect(graphicsDevice);
    }

    public void EndSpriteBatch()
    {
        mSpriteBatch.PopRenderStates();

    }

    /// <summary>
    /// Balances <see cref="BeginSpriteBatch"/>'s <see cref="BeginType.Push"/> on NET8+ by discarding
    /// the pushed render-state stack entry without the side-effects of <see cref="EndSpriteBatch"/>.
    /// Called from <c>Renderer.RenderLayer</c>, where the full pop is compiled out on NET8+ (#3515).
    /// </summary>
    public void RemoveLastStateStackEntry()
    {
        mSpriteBatch.RemoveLastStateStackEntry();
    }

    /// <summary>
    /// True while ColorTextureAlpha draws through BasicEffect's fog. Fog writes
    /// <c>FogColor * alpha</c>, so this pass outputs color already multiplied by the vertex and texture
    /// alpha: the tint must reach it straight, and the blend must not multiply by alpha again (#7837).
    /// </summary>
    internal bool IsColorTextureAlphaFogActive =>
        !Renderer.UseCustomEffectRendering && Renderer.UseBasicEffectRendering && basicEffect?.FogEnabled == true;

    // Weak keys, like XNAExtensions' cache, so a user BlendState that is dropped is not kept alive.
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<Gum.BlendState, Gum.BlendState> _premultipliedColorBlendStates = new();

    // A blend whose color source factor is SourceAlpha, with One in its place, for output whose color is
    // already multiplied by alpha. Cached per source so a Begin allocates nothing (#7619), and rebuilt
    // when the source was edited since.
    internal Gum.BlendState? GetBlendStateForPremultipliedColor(Gum.BlendState? blendState)
    {
        if (blendState == null || blendState.ColorSourceBlend != Gum.Blend.SourceAlpha)
        {
            return blendState;
        }

        if (!_premultipliedColorBlendStates.TryGetValue(blendState, out var adjusted)
            || !IsSameApartFromColorSource(adjusted, blendState))
        {
            adjusted = blendState.Clone();
            adjusted.ColorSourceBlend = Gum.Blend.One;
            _premultipliedColorBlendStates.Remove(blendState);
            _premultipliedColorBlendStates.Add(blendState, adjusted);
        }

        return adjusted;
    }

    private static bool IsSameApartFromColorSource(Gum.BlendState a, Gum.BlendState b) =>
        a.ColorBlendFunction == b.ColorBlendFunction
        && a.ColorDestinationBlend == b.ColorDestinationBlend
        && a.AlphaSourceBlend == b.AlphaSourceBlend
        && a.AlphaBlendFunction == b.AlphaBlendFunction
        && a.AlphaDestinationBlend == b.AlphaDestinationBlend
        && a.ColorWriteChannels == b.ColorWriteChannels
        && a.ColorWriteChannels1 == b.ColorWriteChannels1
        && a.ColorWriteChannels2 == b.ColorWriteChannels2
        && a.ColorWriteChannels3 == b.ColorWriteChannels3
        && a.BlendFactor == b.BlendFactor
        && a.MultiSampleMask == b.MultiSampleMask
        && a.IndependentBlendEnable == b.IndependentBlendEnable;

    public void BeginSpriteBatch(RenderStateVariables renderStates, Layer layer, BeginType beginType, Camera camera, object? objectStartingSpriteBatch, Effect? effectOverride = null)
    {
        // Use the full camera transform for both UsingEffect and non-UsingEffect paths.
        // Historically the UsingEffect branch returned a layer-zoom-only matrix because the
        // SpriteBatch.transformMatrix is ignored when a custom Effect is bound (basicEffect's
        // World*View*Projection drives sprite vertices instead). But this same matrix is read
        // back via SpriteRenderer.CurrentTransformMatrix and passed to ShapeBatch.Begin(view:)
        // — so making it weaker than basicEffect.View desyncs sprites and shapes.
        // See Tests/MonoGameGum.IntegrationTests/MonoGameGum/Rendering/MatrixRoutingTests.cs.
        var spriteBatchTransformMatrix = GetZoomAndMatrix(layer, camera);

        var samplerState = GetSamplerState(renderStates);

        bool isFullscreen = renderStates.ClipRectangle == null;

        var rasterizerState = isFullscreen ? scissorTestDisabled : scissorTestEnabled;

        var viewport = mSpriteBatch.GraphicsDevice.Viewport;
        var scissorRectangle = GetEffectiveScissorRectangle(
            renderStates.ClipRectangle,
            new Rectangle(viewport.X, viewport.Y, viewport.Width, viewport.Height));

        // February 8, 2025
        // Gum used to DepthRead
        // on draw, causing Gum to 
        // not render if the depth buffer
        // wasn't cleared. This is probably
        // not what the user wants in most cases,
        // but if they do we should enable this as
        // a setting on Renderer. For now, switching
        // it.
        //var depthStencilState = DepthStencilState.DepthRead;
        var depthStencilState = DepthStencilState.None;

        int width = camera.ClientWidth;
        int height = camera.ClientHeight;

        // Flush any still-open Deferred batch BEFORE mutating the shared BasicEffect below. In Deferred
        // mode SpriteBatch applies the effect's state at End, so the ColorTextureAlpha fog toggle (and
        // View/Projection) set below would otherwise be applied retroactively to the previous batch's
        // already-queued sprites — the whole-frame fog leak (#3486). The following ReplaceRenderStates
        // re-begins the batch; for state that isn't changing this is output-identical.
        mSpriteBatch.FlushIfBegan();

        Effect? effectiveEffect = null;

        // A render-target container can supply its own post-process shader. When present it
        // replaces Gum's BasicEffect/CustomEffect for this Begin: the override handles its own
        // pixel work and receives the vertex transform via the SpriteBatch transformMatrix
        // (the same matrix shapes consume), so the blit stays aligned with the rest of the layer.
        if (effectOverride != null)
        {
            effectiveEffect = effectOverride;
        }
        else if (Renderer.UseCustomEffectRendering)
        {
            var effectManager = Renderer.CustomEffectManager;

            var projection = Microsoft.Xna.Framework.Matrix.CreateOrthographic(width, -height, -1, 1);

            // Compose ForcedMatrix on top of the camera view, matching the BasicEffect
            // path below. Without this, GumBatch.Begin(matrix) would be silently dropped
            // for any consumer using UseCustomEffectRendering=true.
            var cameraView = GetZoomAndMatrix(layer, camera);
            var view = ForcedMatrix.HasValue
                ? ForcedMatrix.Value * cameraView
                : cameraView;

            if (camera.CameraCenterOnScreen == CameraCenterOnScreen.TopLeft ||
                layer.LayerCameraSettings?.IsInScreenSpace == true)
            {
                view *= Microsoft.Xna.Framework.Matrix.CreateTranslation(-camera.ClientWidth / 2.0f, -camera.ClientHeight / 2.0f, 0);
            }

            effectManager.ParameterViewProj.SetValue(view * projection);

            effectiveEffect = effectManager.Effect;

            ColorOperation colorOperationToUse;

            switch (renderStates.ColorOperation)
            {
                case ColorOperation.ColorTextureAlpha:
                    colorOperationToUse = ColorOperation.ColorTextureAlpha;
                    break;
                case ColorOperation.Modulate:
                    colorOperationToUse = ColorOperation.Modulate;
                    break;
                default:
                    colorOperationToUse = ColorOperation.Modulate;
                    break;
            }

            var effectTechnique = effectManager.GetVertexColorTechniqueFromColorOperation(colorOperationToUse, useDefaultOrPointFilter: !renderStates.Filtering);

            if (effectiveEffect.CurrentTechnique != effectTechnique)
                effectiveEffect.CurrentTechnique = effectTechnique;
        }
        else if (Renderer.UseBasicEffectRendering)
        {
            //float zoom = 1;
            //if(Renderer.ApplyCameraZoomOnWorldTranslation)
            //{
            //    zoom = camera.Zoom;

            //    if(layer.LayerCameraSettings?.Zoom != null)
            //    {
            //        zoom /= layer.LayerCameraSettings.Zoom.Value;
            //    }
            //}

            // ForcedMatrix (set via GumBatch.Begin) composes ON TOP of the camera-derived
            // view rather than replacing it — so camera position/zoom continue to apply
            // for GumBatch consumers. Sprite and shape paths must apply the same composed
            // transform; the SpriteBatch.transformMatrix lines below feed shapes the same
            // composed value via SpriteRenderer.CurrentTransformMatrix.
            basicEffect.World = Microsoft.Xna.Framework.Matrix.Identity;

            //effect.Projection = Matrix.CreateOrthographic(100, 100, 0.0001f, 1000);
            basicEffect.Projection = Microsoft.Xna.Framework.Matrix.CreateOrthographic(
                width,
                -height,
                -1, 1);

            var cameraView = GetZoomAndMatrix(layer, camera);
            basicEffect.View = ForcedMatrix.HasValue
                ? ForcedMatrix.Value * cameraView
                : cameraView;

            var shouldOffset = camera.CameraCenterOnScreen == CameraCenterOnScreen.TopLeft ||
                layer.LayerCameraSettings?.IsInScreenSpace == true;
            if(shouldOffset)
            {
                basicEffect.View *= Microsoft.Xna.Framework.Matrix.CreateTranslation(-camera.ClientWidth / 2.0f, -camera.ClientHeight / 2.0f, 0);
            }

            effectiveEffect = basicEffect;

            switch (renderStates.ColorOperation)
            {
                case ColorOperation.ColorTextureAlpha:
                    basicEffect.TextureEnabled = true;
                    basicEffect.VertexColorEnabled = true;

                    // Since MonoGame doesn't use custom shaders, we have to hack this
                    // using Fog. It works...but it's slow and introduces a lot of render breaks. 
                    // At some point in the future we should try to fix this.
                    basicEffect.FogEnabled = true;
                    basicEffect.FogStart = 0;
                    basicEffect.FogEnd = 0;
                    break;
                case ColorOperation.Modulate:

                    basicEffect.VertexColorEnabled = true;

                    basicEffect.FogEnabled = false;
                    basicEffect.TextureEnabled = true;
                    break;
            }
        }

        var blendState = IsColorTextureAlphaFogActive
            ? GetBlendStateForPremultipliedColor(renderStates.BlendState)
            : renderStates.BlendState;

        // Miguel 2023/08/10
        // Why use Immediate instead of Deferred if it's slower?
        // I'll change it and let's see if it breaks anything.
        // Victor April 27, 2024
        // This seems to work fine in all cases
        if (beginType == BeginType.Begin)
        {
            mSpriteBatch.ReplaceRenderStates(SpriteSortMode.Deferred,
                blendState,
                samplerState,
                depthStencilState,
                rasterizerState,
                effectiveEffect,
                ForcedMatrix.HasValue ? ForcedMatrix.Value * spriteBatchTransformMatrix : spriteBatchTransformMatrix,
                scissorRectangle,
                objectStartingSpriteBatch
                );

        }
        else
        {
            mSpriteBatch.PushRenderStates(SpriteSortMode.Deferred,
                blendState,
                samplerState,
                depthStencilState,
                rasterizerState,
                effectiveEffect,
                ForcedMatrix.HasValue ? ForcedMatrix.Value * spriteBatchTransformMatrix : spriteBatchTransformMatrix,
                scissorRectangle,
                objectStartingSpriteBatch);
        }
    }


    private Microsoft.Xna.Framework.Matrix GetZoomAndMatrix(Layer layer, Camera camera)
    {
        Microsoft.Xna.Framework.Matrix matrix;

        if (layer.LayerCameraSettings != null)
        {
            var layerCameraSettings = layer.LayerCameraSettings;
            float zoom = 1;

            if(layerCameraSettings.IsInScreenSpace)
            {
                zoom = layerCameraSettings.Zoom ?? 1;
            }
            else
            {
                zoom = layerCameraSettings.Zoom ?? camera.Zoom;
            }
            CurrentZoom = zoom;

            float x;
            float y;

            if (layerCameraSettings.IsInScreenSpace)
            {
                x = layerCameraSettings.Position?.X ?? 0;
                y = layerCameraSettings.Position?.Y ?? 0;
            }
            else
            {
                x = camera.X;
                y = camera.Y;

                if (layerCameraSettings.Position != null)
                {
                    x += layerCameraSettings.Position.Value.X;
                    y += layerCameraSettings.Position.Value.Y;
                }
            }

            // March 5, 2024
            // Why do we use a
            // zoom of 1 if Renderer.UsingEffect
            // is true? This makes rendering zoomed-in
            // layers not work in MonoGame.
            //zoom = Renderer.UsingEffect ? 1 : zoom;

            if (!layerCameraSettings.IsInScreenSpace && camera.CameraCenterOnScreen == CameraCenterOnScreen.TopLeft)
            {
                // The 5-arg static overload below always adds a ClientWidth/2, ClientHeight/2 center
                // offset, regardless of camera.CameraCenterOnScreen - which disagrees with the
                // null-LayerCameraSettings branch below (uses the mode-aware instance overload, no
                // offset in TopLeft mode) and with GraphicalUiElement's own AbsoluteLeft/Top bookkeeping
                // (which assumes top-left/canvas-relative coordinates). That mismatch makes a
                // world-space layer with its own LayerCameraSettings report Absolute bounds that look
                // off-canvas even when the element would render in the correct place. Only correcting
                // this for world-space (IsInScreenSpace == false) layers in TopLeft mode - IsInScreenSpace
                // layers keep the existing offset behavior since existing content may already be
                // positioned assuming it.
                matrix = (Matrix.CreateTranslation(-x, -y, 0) * Matrix.CreateScale(zoom, zoom, 1)).ToXNA();
            }
            else
            {
                matrix = Camera.GetTransformationMatrix(
                    x,
                    y,
                    zoom,
                    camera.ClientWidth,
                    camera.ClientHeight,
                    forRendering:true).ToXNA();
            }
        }
        else
        {
            matrix = camera.GetTransformationMatrix(forRendering:true).ToXNA();
            CurrentZoom = camera.Zoom;
        }
        return matrix;
    }


    private Microsoft.Xna.Framework.Graphics.SamplerState GetSamplerState(RenderStateVariables renderStates)
    {
        if (renderStates.Wrap)
        {
            return renderStates.Filtering ? linearWrapWithMipBias : pointWrapWithMipBias;
        }
        else
        {
            return renderStates.Filtering ? linearClampWithMipBias : pointClampWithMipBias;
        }
    }

    /// <summary>
    /// The sampler a sprite drawn in the current SpriteBatch would get: the batch's filter (the default or
    /// its layer's own), with the sprite's wrap. Custom batches that draw textures use it to match sprites.
    /// </summary>
    internal SamplerState GetCurrentSamplerState(bool wrap) => GetSamplerState(new RenderStateVariables
    {
        Filtering = mSpriteBatch?.CurrentParameters?.SamplerState?.Filter == Microsoft.Xna.Framework.Graphics.TextureFilter.Linear,
        Wrap = wrap,
    });

    private SamplerState CloneSamplerStateWithMipBias(SamplerState source)
    {
        var clone = new SamplerState();
        clone.AddressU = source.AddressU;
        clone.AddressV = source.AddressV;
        clone.AddressW = source.AddressW;
        clone.Filter = source.Filter;
        clone.MaxAnisotropy = source.MaxAnisotropy;
        clone.MaxMipLevel = source.MaxMipLevel;
#if !FNA
        clone.BorderColor = source.BorderColor;
        clone.ComparisonFunction = source.ComparisonFunction;
        clone.FilterMode = source.FilterMode;
#endif

        // DirectX seems to throw exceptions on larger negative values, so we'll use a smaller value for the bias.
        // 32 throws an exception, but 16 works fine, so we'll go with that.
        clone.MipMapLevelOfDetailBias = -16;
        return clone;
    }

    private void CreateSamplerStates()
    {
        linearWrapWithMipBias  = CloneSamplerStateWithMipBias(SamplerState.LinearWrap);
        pointWrapWithMipBias   = CloneSamplerStateWithMipBias(SamplerState.PointWrap);
        linearClampWithMipBias = CloneSamplerStateWithMipBias(SamplerState.LinearClamp);
        pointClampWithMipBias  = CloneSamplerStateWithMipBias(SamplerState.PointClamp);
    }


    private void CreateRasterizerStates()
    {
        scissorTestEnabled = new RasterizerState();
        scissorTestDisabled = new RasterizerState();

        scissorTestEnabled.CullMode = CullMode.None;

        scissorTestEnabled.ScissorTestEnable = true;
        scissorTestDisabled.ScissorTestEnable = false;
    }

    private void CreateBasicEffect(GraphicsDevice graphicsDevice)
    {
        basicEffect = new BasicEffect(graphicsDevice);
        basicEffect.TextureEnabled = true;
        basicEffect.LightingEnabled = false;
        basicEffect.FogEnabled = false;
        basicEffect.VertexColorEnabled = true;
    }

    public void Begin(bool createNewParameters = true)
    {
        if(mSpriteBatch.BeginEndState != SpriteBatchStack.SpriteBatchBeginEndState.Began)
        {
            mSpriteBatch.Begin(createNewParameters);
        }
    }

    /// <summary>
    /// Begins the SpriteBatch with the active parameters when another batch ended it. An already-begun
    /// batch was begun with those same parameters, so it is left open: the SpriteBatch is Deferred and
    /// applies its device state when it ends, after any batch that drew while it was open.
    /// </summary>
    internal void BeginWithCurrentParametersIfEnded()
    {
        if (mSpriteBatch.BeginEndState == SpriteBatchStack.SpriteBatchBeginEndState.Began)
        {
            return;
        }

        if (mSpriteBatch.CurrentParameters.HasValue)
        {
            mSpriteBatch.ForceSetRenderStatesToCurrent();
        }
        else
        {
            mSpriteBatch.Begin(createNewParameters: false);
        }
    }

    public void ForceSetRenderStatesToCurrent()
    {
        mSpriteBatch.ForceSetRenderStatesToCurrent();
    }

    internal void End()
    {
        mSpriteBatch.End();
    }

    // Issue #6237: an alpha-only blend (ReplaceAlpha, MinAlpha) on text applies to the text's whole
    // bounds, not just the glyph cells. Unlike a shape, glyph quads never draw outside their cells, but
    // ReplaceAlpha and MinAlpha rewrite the destination color from the source alpha, so a bounds quad
    // drawn before the glyphs would wipe what they then read. So, as for shapes (ShapeRenderer), the
    // stencil buffer carries the work: bit 0 marks the bounds, the glyphs then draw only inside them and
    // set bit 1, and a last bounds quad with alpha 0 draws where bit 1 is unset. Stencil exists only on
    // a bake target that asked for it (IStencilRenderable).
    private readonly DepthStencilState _maskMarkBoundsState = new DepthStencilState
    {
        DepthBufferEnable = false,
        StencilEnable = true,
        StencilFunction = CompareFunction.Always,
        StencilPass = StencilOperation.Replace,
        ReferenceStencil = 1,
        StencilWriteMask = 1,
    };

    private readonly DepthStencilState _maskClipToBoundsState = new DepthStencilState
    {
        DepthBufferEnable = false,
        StencilEnable = true,
        StencilFunction = CompareFunction.Equal,
        StencilPass = StencilOperation.Replace,
        ReferenceStencil = 3,
        StencilMask = 1,
        StencilWriteMask = 2,
    };

    private readonly DepthStencilState _maskCoverOutsideGlyphsState = new DepthStencilState
    {
        DepthBufferEnable = false,
        StencilEnable = true,
        StencilFunction = CompareFunction.Equal,
        StencilPass = StencilOperation.Keep,
        ReferenceStencil = 1,
        StencilMask = 3,
    };

    private static readonly Gum.BlendState _maskNoColorWriteBlendState = new Gum.BlendState
    {
        ColorWriteChannels = Gum.ColorWriteChannels.None,
        ColorWriteChannels1 = Gum.ColorWriteChannels.None,
        ColorWriteChannels2 = Gum.ColorWriteChannels.None,
        ColorWriteChannels3 = Gum.ColorWriteChannels.None,
    };

    private Gum.BlendState? _maskRestoreBlendState;
    private DepthStencilState? _maskRestoreDepthStencilState;

    /// <summary>
    /// Call before drawing text whose blend is alpha-only, with the bounds the blend applies to
    /// (<paramref name="topLeft"/> before rotation, <paramref name="rotationRadians"/> as a SpriteBatch
    /// rotation). Clips the draws that follow to the bounds. Pair with <see cref="EndAlphaBoundsMask"/>.
    /// </summary>
    internal void BeginAlphaBoundsMask(Texture2D pixelTexture, Rectangle? pixelSource, Vector2 topLeft, Vector2 size,
        float rotationRadians, object objectRequestingChange)
    {
        BeginParameters? current = mSpriteBatch.CurrentParameters;
        if (current == null)
        {
            return;
        }

        _maskRestoreBlendState = current.Value.BlendState;
        _maskRestoreDepthStencilState = current.Value.DepthStencilState;

        // The clear needs the batch ended; the replace below begins it again.
        mSpriteBatch.FlushIfBegan();
        mSpriteBatch.GraphicsDevice.Clear(ClearOptions.Stencil, Microsoft.Xna.Framework.Color.Transparent, 0f, 0);

        mSpriteBatch.ReplaceBlendAndDepthStencilState(_maskNoColorWriteBlendState, _maskMarkBoundsState);
        DrawMaskBounds(pixelTexture, pixelSource, topLeft, size, rotationRadians, Color.White, objectRequestingChange);
        mSpriteBatch.ReplaceBlendAndDepthStencilState(_maskRestoreBlendState, _maskClipToBoundsState);
    }

    /// <summary>
    /// Second half of <see cref="BeginAlphaBoundsMask"/>, with the same bounds: applies the blend, with
    /// alpha 0, to the part of the bounds the text did not draw, and restores the render states.
    /// </summary>
    internal void EndAlphaBoundsMask(Texture2D pixelTexture, Rectangle? pixelSource, Vector2 topLeft, Vector2 size,
        float rotationRadians, object objectRequestingChange)
    {
        if (_maskRestoreDepthStencilState == null)
        {
            return;
        }

        mSpriteBatch.ReplaceBlendAndDepthStencilState(_maskRestoreBlendState, _maskCoverOutsideGlyphsState);
        DrawMaskBounds(pixelTexture, pixelSource, topLeft, size, rotationRadians, Color.FromArgb(0, 0, 0, 0), objectRequestingChange);
        mSpriteBatch.ReplaceBlendAndDepthStencilState(_maskRestoreBlendState, _maskRestoreDepthStencilState);
        _maskRestoreDepthStencilState = null;
    }

    private void DrawMaskBounds(Texture2D pixelTexture, Rectangle? pixelSource, Vector2 topLeft, Vector2 size,
        float rotationRadians, Color color, object objectRequestingChange)
    {
        // Not snapped to pixels: the bounds are not a sprite, and the pixel-center rule is what clips them.
        Vector2 scale = new Vector2(
            size.X / (pixelSource?.Width ?? pixelTexture.Width),
            size.Y / (pixelSource?.Height ?? pixelTexture.Height));
        mSpriteBatch.Draw(pixelTexture, topLeft, pixelSource, color, rotationRadians, Vector2.Zero, scale,
            SpriteEffects.None, 0, objectRequestingChange);
    }

    internal void Draw(Texture2D texture2D, Rectangle destinationRectangle, Rectangle sourceRectangle, Color color, object objectRequestingChange)
    {
        if (DrawCommandObserver != null)
        {
            DrawCommandObserver(new SpriteDrawCommand(texture2D, default, destinationRectangle, sourceRectangle, color,
                0, default, default, SpriteEffects.None, 0));
            return;
        }
        mSpriteBatch.Draw(texture2D, destinationRectangle, sourceRectangle, color, objectRequestingChange);
    }

    internal void DrawString(SpriteFont font, string line, Vector2 offset, Color color, object objectRequestingChange)
    {
        mSpriteBatch.DrawString(font, line, offset, color, objectRequestingChange);
    }

    internal void Draw(Texture2D textureToUse, Rectangle destinationRectangle, Rectangle? sourceRectangle, Color color, float rotation, Vector2 origin, SpriteEffects effects, int layerDepth, object objectRequestingChange)
    {
        if (DrawCommandObserver != null)
        {
            DrawCommandObserver(new SpriteDrawCommand(textureToUse, default, destinationRectangle, sourceRectangle, color,
                rotation, origin, default, effects, layerDepth));
            return;
        }
        mSpriteBatch.Draw(textureToUse, destinationRectangle, sourceRectangle, color, rotation, origin, effects, layerDepth, objectRequestingChange);
    }

    internal void Draw(Texture2D textureToUse, Vector2 position, Rectangle? sourceRectangle, Color color, 
        float rotation, Vector2 origin, 
        Vector2 scale, SpriteEffects effects, 
        float depth, 
        object objectRequestingChange, 
        Renderer? renderer = null, 
        bool offsetPixel = true,
        DimensionSnapping dimensionSnapping = DimensionSnapping.SideSnapping)
    {
#if FULL_DIAGNOSTICS
        if (float.IsPositiveInfinity(scale.X))
        {
            throw new ArgumentException("scale.X cannot be positive infinity");
        }
        if (float.IsPositiveInfinity(scale.Y))
        {
            throw new ArgumentException("scale.Y cannot be positive infinity");
        }
#endif

        if (IsColorTextureAlphaFogActive)
        {
            basicEffect.FogColor = new Microsoft.Xna.Framework.Vector3(color.R/255f, color.G/255f, color.B/255f);
        }

        var quarterRotations = System.Math.Abs(rotation / MathHelper.PiOver2);
        var radiansFromPerfectRotation = System.Math.Abs(quarterRotations - MathFunctions.RoundToInt(quarterRotations));


        // 1/90 would be 1 degree. Let's go 1/10th of a degree
        const float errorToTolerate = .1f/90f;


        // don't attempt to do adjustments unless the scale is integer scale
        var isIntegerScale = IsNearWholeNumber(CurrentZoom);

        if (!isIntegerScale && scale.X == scale.Y)
        {
            var zoomScale = CurrentZoom * scale.X;
            isIntegerScale = IsNearWholeNumber(zoomScale);
        }

        var isRotationNearZero = radiansFromPerfectRotation < errorToTolerate;
        // Font-glyph position (origin) snapping no longer requires isIntegerScale -- see
        // ShouldSnapPosition. Dimension (width/height) snapping still does everywhere, and
        // SideSnapping draws (NineSlice, stacked sprites) keep position coupled to it too, so their
        // shared edges stay aligned.
        var shouldSnapPosition = ShouldSnapPosition(isRotationNearZero, offsetPixel, isIntegerScale, dimensionSnapping);
        var shouldSnapDimensions = shouldSnapPosition && isIntegerScale;

        if (shouldSnapPosition)
        {
            var effectivePixelOffsetX = Camera.PixelPerfectOffsetX;
            var effectivePixelOffsetY = Camera.PixelPerfectOffsetY;

            // The rendering of Sprites is done to attempt to minimize distortions, gaps, and overlaps.
            // There are two primary cases that we care about:
            // 1. Prevent gaps/overlaps, mainly when dealing with stacked/adjacent objects. This is primarly
            //    the case for containers that use TopToBottomStack or LeftToRightStack, as well as the individual
            //    sprites in NineSlice.
            // 2. Prevent distortions. This is primarily a concern when rendering fonts.
            // 
            // Until July 1, 2025 Gum prioritized (1), at the cost of (2). However, this was usually an acceptable
            // tradeoff because most of the time Gum is rendered at integer scale. But when it isn't, then (2) is a
            // bigger problem for fonts (such as on Deadvivors https://github.com/vchelaru/Gum/issues/848
            // 
            // To solve (1), the logic for rendering is as follows: 
            // 1. Find each side of the object (top, left, right, bottom)
            // 2. Use rounding to "snap" each side to a screen pixel (considering zoom)
            // 3. After snapping, use the new sizes (right-left, bottom-top) to calculate a new (width, height)
            // 4. Use the new (width,height) to determine the scale values to send to the SpriteBatch
            //
            // This logic can result in some bad sizes when dealing with fonts. As a simplified example, consider a
            // sprite (which could be a letter) that has Y = -0.4999, Height = 1.9999
            // When using side snapping (as outlined above), this would get snapped to:
            // Top = 0, bottom = 1
            // This happens because -.4999 + 1.9999 = 1.4999, which rounds to 1
            // However, when rendering fonts, this really should round to a height of 2.
            // Therefore, the solution is that we need to continue to use the same side-snapping
            // logic when dealing with everything EXCEPT fonts. When dealing with fonts, do size snapping
            // instead.
            float x = MathFunctions.RoundToInt(position.X * CurrentZoom) / CurrentZoom + effectivePixelOffsetX / CurrentZoom;
            float y = MathFunctions.RoundToInt(position.Y * CurrentZoom) / CurrentZoom + effectivePixelOffsetY / CurrentZoom;

            if (!isIntegerScale && dimensionSnapping == DimensionSnapping.DimensionSnapping)
            {
                if (MathFunctions.RoundToInt(quarterRotations) % 2 == 0)
                {
                    // Snap the bottom edge so glyphs of different heights on one baseline end on the same row.
                    float worldHeight = (sourceRectangle?.Height ?? textureToUse.Height) * scale.Y;
                    y = MathFunctions.RoundToInt((position.Y + worldHeight) * CurrentZoom) / CurrentZoom - worldHeight +
                        effectivePixelOffsetY / CurrentZoom;
                }
            }

            // need to also adjust scale:
            if(shouldSnapDimensions)
            {
                int sourceWidth = sourceRectangle?.Width ?? textureToUse.Width;
                int sourceHeight = sourceRectangle?.Height ?? textureToUse.Height;

                var worldWidth = sourceWidth * scale.X;
                var worldHeight = sourceHeight * scale.Y;

                var worldRightAfterRotation = position.X + worldWidth;
                var worldBottomAfterRotation = position.Y + worldHeight;

                var flipVerticalHorizontal =
                    quarterRotations == 1 || quarterRotations == 3;
                if (flipVerticalHorizontal)
                {
                    // invert X/Y width/Heights:
                    worldRightAfterRotation = position.X + worldHeight;
                    worldBottomAfterRotation = position.Y + worldWidth;
                }

                // See above where float x and y are rounded for information on why we do this:
                float worldRightRounded;
                float worldBottomRounded;
                float roundedWidth;
                float roundedHeight;

                if (dimensionSnapping == DimensionSnapping.SideSnapping)
                {
                    worldRightRounded = MathFunctions.RoundToInt(worldRightAfterRotation * CurrentZoom) / CurrentZoom + effectivePixelOffsetX / CurrentZoom;
                    worldBottomRounded = MathFunctions.RoundToInt(worldBottomAfterRotation * CurrentZoom) / CurrentZoom + effectivePixelOffsetY / CurrentZoom;
                    
                    roundedWidth = worldRightRounded - x;
                    roundedHeight = worldBottomRounded - y;
                }
                else // size snapping
                {
                    // Sizes are on screen, like the sides above, so a quarter turn swaps them before the
                    // swap back below (#8998).
                    roundedWidth = MathFunctions.RoundToInt((flipVerticalHorizontal ? worldHeight : worldWidth) * CurrentZoom) / CurrentZoom;
                    roundedHeight = MathFunctions.RoundToInt((flipVerticalHorizontal ? worldWidth : worldHeight) * CurrentZoom) / CurrentZoom;
                }

                if(flipVerticalHorizontal)
                {
                    //scale.X = roundedHeight / sourceHeight;
                    //scale.Y = roundedWidth / sourceWidth;
                    // Since it's rotated, the roundedHeight is after rotation, so that would be 
                    // width before rotation. Therefore roundedHeight/sourceWidth is the proper scale
                    scale.X = roundedHeight / sourceWidth;
                    scale.Y = roundedWidth / sourceHeight;

                }
                else
                {
                    scale.X = roundedWidth / sourceWidth;
                    scale.Y = roundedHeight / sourceHeight;
                }
            }

            position.X = x;
            position.Y = y;
        }

        if (ShouldApplyTieBreakBias(isRotationNearZero, offsetPixel, isIntegerScale))
        {
            position.X += TieBreakBiasInScreenPixels / CurrentZoom;
            position.Y += TieBreakBiasInScreenPixels / CurrentZoom;
        }

        if (DrawCommandObserver != null || DrawObserver != null)
        {
            DrawCommandObserver?.Invoke(new SpriteDrawCommand(textureToUse, position, null, sourceRectangle, color,
                rotation, origin, scale, effects, depth));
            DrawColorObserver?.Invoke(color);
            DrawObserver?.Invoke(position, scale, sourceRectangle);
            return;
        }

        mSpriteBatch.Draw(textureToUse, position, sourceRectangle, color, rotation, origin, scale, effects, depth, objectRequestingChange);
    }

    /// <summary>
    /// Whether a scale is close enough to a whole number that sprites drawn at it can have their sizes
    /// snapped to screen pixels without visible distortion.
    /// </summary>
    internal static bool IsNearWholeNumber(float value) =>
        System.Math.Abs(MathFunctions.RoundToInt(value) - value) < .01f;

    /// <summary>
    /// Tests set this to receive the final (snapped) position, scale and source rectangle of each sprite
    /// draw instead of sending it to the SpriteBatch, which needs a GraphicsDevice.
    /// </summary>
    internal Action<Vector2, Vector2, Rectangle?>? DrawObserver { get; set; }

    /// <summary>Tests set this alongside <see cref="DrawObserver"/> to receive each observed draw's color.</summary>
    internal Action<Color>? DrawColorObserver { get; set; }

    /// <summary>
    /// Tests set this to receive every texture draw, in submission order and with every argument the SpriteBatch
    /// would get, instead of sending it to the SpriteBatch, which needs a GraphicsDevice.
    /// </summary>
    internal Action<SpriteDrawCommand>? DrawCommandObserver { get; set; }


    internal void ClearPerformanceRecordingVariables()
    {
        mSpriteBatch.ClearPerformanceRecordingVariables();
    }
}
