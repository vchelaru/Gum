using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;
using Gum.Wireframe;
using RenderingLibrary.Math.Geometry;
using static RenderingLibrary.Graphics.RedrawFingerprint;

namespace RenderingLibrary.Graphics;

// Draw on demand (#9119): a fingerprint of what Draw(SystemManagers) would show. It walks the same draw list
// RenderLayer builds (BuildDrawList with the same clip bounds), so hidden and culled renderables never count, and
// folds in each drawn renderable's draw values plus the camera, viewport and layer settings. Two frames with the
// same fingerprint draw the same picture, except for changes the list below does not read (texture pixels set in
// place, renderable types it does not know: those count as changed every frame).
public partial class Renderer
{
    private readonly List<DrawCommand> _fingerprintCommands = new List<DrawCommand>();
    private ulong _unknownRenderableCounter;

    /// <summary>
    /// A fingerprint of everything <see cref="Draw(SystemManagers)"/> would draw now. Equal fingerprints mean the
    /// same picture (see the class comment for what is not read).
    /// </summary>
    internal ulong ComputeRedrawFingerprint()
    {
        ulong hash = Seed;

        if (GraphicsDevice != null)
        {
            var viewport = GraphicsDevice.Viewport;
            hash = Mix(Mix(Mix(Mix(hash, viewport.X), viewport.Y), viewport.Width), viewport.Height);
        }

        Camera camera = mCamera;
        hash = Mix(Mix(Mix(hash, camera.X), camera.Y), camera.Zoom);
        hash = Mix(Mix(hash, camera.ClientWidth), camera.ClientHeight);
        hash = Mix(hash, (int)camera.CameraCenterOnScreen);

        // Process-wide draw settings.
        hash = Mix(hash, (int)EffectiveTextureFilter);
        hash = Mix(hash, ApplyCameraZoomOnWorldTranslation);
        hash = Mix(Mix(hash, Camera.PixelPerfectOffsetX), Camera.PixelPerfectOffsetY);
        hash = Mix(Mix(hash, (int)Text.TextRenderingMode), (int)Text.TextRenderingPositionMode);

        for (int layerIndex = 0; layerIndex < _layers.Count; layerIndex++)
        {
            Layer layer = _layers[layerIndex];
            hash = MixIdentity(hash, layer);
            LayerCameraSettings? settings = layer.LayerCameraSettings;
            if (settings != null)
            {
                hash = Mix(hash, settings.IsInScreenSpace);
                hash = Mix(hash, settings.Zoom);
                if (settings.Position is System.Numerics.Vector2 position)
                {
                    hash = Mix(Mix(hash, position.X), position.Y);
                }
            }
            hash = Mix(hash, layer.IsLinearFilteringEnabled == null ? 0 : layer.IsLinearFilteringEnabled.Value ? 1 : 2);

            if (layer.Renderables.Count == 0)
            {
                continue;
            }

            // Same order and same list RenderLayer builds.
            layer.SortRenderables();
            if (SiblingOrdering is ILayerClipBoundsOrderer layerOrderer)
            {
                layerOrderer.BuildDrawList(layer, _fingerprintCommands,
                    new ClipBoundsSource(mCamera, layer).WithOffscreenCullMargin(OffscreenCullMarginInPixels));
            }
            else
            {
                SiblingOrdering.BuildDrawList(layer, _fingerprintCommands, mCamera);
            }

            for (int i = 0; i < _fingerprintCommands.Count; i++)
            {
                hash = MixCommand(hash, _fingerprintCommands[i]);
            }
            // Holds no renderables between frames.
            _fingerprintCommands.Clear();
        }

        return hash;
    }

    private ulong MixCommand(ulong hash, in DrawCommand command)
    {
        IRenderableIpso target = command.Target;
        hash = Mix(hash, (int)command.Kind);
        hash = MixIdentity(hash, target);
        hash = Mix(hash, command.EnclosingBoundsClip);

        switch (command.Kind)
        {
            case DrawCommandKind.DrawRenderable:
                hash = Mix(hash, command.InheritedAlpha);
                return MixRenderable(hash, target);
            case DrawCommandKind.BeginClip:
                // The scissor comes from the clipper's bounds.
                return MixBounds(hash, target);
            default:
                return hash;
        }
    }

    private static ulong MixBounds(ulong hash, IRenderableIpso renderable)
    {
        hash = Mix(Mix(hash, renderable.GetAbsoluteLeft()), renderable.GetAbsoluteTop());
        hash = Mix(Mix(hash, renderable.Width), renderable.Height);
        return Mix(hash, renderable.GetAbsoluteRotation());
    }

    private ulong MixRenderable(ulong hash, IRenderableIpso renderable)
    {
        hash = MixBounds(hash, renderable);
        hash = Mix(hash, renderable.GetAbsoluteFlipHorizontal());
        hash = Mix(hash, renderable.Alpha);
        hash = Mix(hash, (int)renderable.ColorOperation);
        hash = MixIdentity(hash, renderable.BlendState);
        hash = Mix(hash, renderable.Wrap);
        hash = Mix(hash, renderable.IsRenderTarget);

        object? contained = renderable is GraphicalUiElement element ? element.RenderableComponent : renderable;

        if (contained is IRenderableIpso containedIpso && !ReferenceEquals(containedIpso, renderable))
        {
            // The contained renderable's own size and position are what it draws with.
            hash = Mix(Mix(hash, containedIpso.X), containedIpso.Y);
            hash = Mix(Mix(hash, containedIpso.Width), containedIpso.Height);
            hash = Mix(hash, containedIpso.Rotation);
            hash = Mix(hash, containedIpso.Alpha);
            hash = MixIdentity(hash, containedIpso.BlendState);
        }

        if (contained is IRenderTargetRenderable renderTarget)
        {
            hash = MixIdentity(hash, renderTarget.RenderTargetEffect);
            hash = Mix(hash, (int)renderTarget.RenderTargetRefreshMode);
            hash = Mix(hash, renderTarget.RenderTargetRefreshVersion);
            ShaderParameterCollection? parameters = renderTarget.ShaderParameters;
            if (parameters != null)
            {
                foreach (KeyValuePair<string, ShaderParameterValue> pair in parameters)
                {
                    ShaderParameterValue value = pair.Value;
                    hash = Mix(hash, pair.Key);
                    hash = Mix(Mix(Mix(Mix(Mix(hash, (int)value.Kind), value.X), value.Y), value.Z), value.W);
                }
            }
        }

        switch (contained)
        {
            case Sprite sprite:
                hash = MixIdentity(hash, sprite.Texture);
                hash = Mix(hash, sprite.Color);
                hash = Mix(hash, sprite.SourceRectangle);
                hash = Mix(Mix(hash, sprite.FlipVertical), sprite.FlipDiagonal);
                // Its own Wrap: a non-power-of-two texture tiles with several draws while the renderer-facing Wrap is false.
                hash = Mix(hash, sprite.Wrap);
                hash = MixAnimationFrame(hash, sprite.AnimationLogic);
                if (sprite.RenderTargetTextureSource is IRenderableIpso source)
                {
                    // The sprite shows another container's baked picture.
                    hash = MixSubtree(MixRenderable(hash, source), source);
                }
                break;
            case Text text:
                hash = Mix(hash, text.RawText);
                // The drawn lines, so anything that rewraps counts (wrap width override, measurement font, global scale).
                List<string> lines = text.WrappedText;
                hash = Mix(hash, lines.Count);
                for (int i = 0; i < lines.Count; i++)
                {
                    hash = Mix(hash, lines[i]);
                }
                hash = Mix(hash, text.Color);
                hash = MixIdentity(hash, text.BitmapFont);
                hash = MixIdentity(hash, text.MeasurementFont);
                hash = Mix(Mix(hash, text.FontScale), text.EffectiveFontScale);
                hash = Mix(Mix(hash, (int)text.HorizontalAlignment), (int)text.VerticalAlignment);
                hash = Mix(hash, text.MaxLettersToShow ?? -1);
                hash = Mix(hash, text.MaxNumberOfLines ?? -1);
                hash = Mix(Mix(hash, text.LetterSpacing), text.LineHeightMultiplier);
                hash = Mix(hash, text.Width);
                hash = Mix(hash, text.IsTruncatingWithEllipsisOnLastLine);
                hash = Mix(hash, (int)text.TextOverflowVerticalMode);
                hash = Mix(hash, (int)text.OverlapDirection);
                hash = Mix(hash, text.OverrideTextRenderingPositionMode.HasValue ? (int)text.OverrideTextRenderingPositionMode.Value : -1);
                hash = Mix(hash, text.HasDropshadow);
                hash = Mix(hash, text.DropshadowColor);
                hash = Mix(Mix(hash, text.DropshadowOffsetX), text.DropshadowOffsetY);
                hash = MixInlineVariables(hash, text.InlineVariables);
#if !FRB
                // Changes once for each wait, when the zoom has settled, so a text that no draw reaches cannot ask for more than one.
                if (text.ZoomSettlesAt != null && Gum.GueDeriving.TextRuntime.OversamplingClock() >= text.ZoomSettlesAt
                    && !IsInsideManualBake(renderable))
                {
                    hash = Mix(hash, text.ZoomSettlesAt.Value.Ticks.GetHashCode());
                }
#endif
                hash = Mix(hash, text.RenderBoundary);
                break;
            case NineSlice nineSlice:
                hash = Mix(hash, nineSlice.Color);
                hash = MixIdentity(hash, nineSlice.TopLeftTexture);
                hash = MixIdentity(hash, nineSlice.TopTexture);
                hash = MixIdentity(hash, nineSlice.TopRightTexture);
                hash = MixIdentity(hash, nineSlice.LeftTexture);
                hash = MixIdentity(hash, nineSlice.CenterTexture);
                hash = MixIdentity(hash, nineSlice.RightTexture);
                hash = MixIdentity(hash, nineSlice.BottomLeftTexture);
                hash = MixIdentity(hash, nineSlice.BottomTexture);
                hash = MixIdentity(hash, nineSlice.BottomRightTexture);
                hash = Mix(hash, nineSlice.SourceRectangle);
                hash = Mix(hash, nineSlice.CustomFrameTextureCoordinateWidth);
                hash = Mix(Mix(Mix(Mix(hash, nineSlice.CustomFrameTextureCoordinateLeft), nineSlice.CustomFrameTextureCoordinateTop),
                    nineSlice.CustomFrameTextureCoordinateRight), nineSlice.CustomFrameTextureCoordinateBottom);
                hash = Mix(hash, nineSlice.BorderScale);
                hash = Mix(Mix(Mix(Mix(hash, nineSlice.CustomBorderScaleLeft), nineSlice.CustomBorderScaleTop),
                    nineSlice.CustomBorderScaleRight), nineSlice.CustomBorderScaleBottom);
                hash = Mix(hash, nineSlice.IsTilingMiddleSections);
                hash = Mix(Mix(Mix(hash, nineSlice.FlipHorizontal), nineSlice.FlipVertical), nineSlice.FlipDiagonal);
                hash = MixAnimationFrame(hash, nineSlice.AnimationLogic);
                break;
            case SolidRectangle solidRectangle:
                hash = Mix(hash, solidRectangle.Color);
                break;
            case LineRectangle lineRectangle:
                hash = Mix(hash, lineRectangle.Color);
                hash = Mix(Mix(hash, lineRectangle.IsDotted), lineRectangle.LinePixelWidth);
                break;
            case LineCircle lineCircle:
                hash = Mix(Mix(hash, lineCircle.Color), lineCircle.Radius);
                hash = Mix(Mix(hash, (int)lineCircle.CircleOrigin), lineCircle.LinePixelWidth);
                break;
            case LinePolygon linePolygon:
                hash = Mix(hash, linePolygon.Color);
                hash = Mix(Mix(hash, linePolygon.IsDotted), linePolygon.LinePixelWidth);
                hash = Mix(hash, linePolygon.PointCount);
                for (int i = 0; i < linePolygon.PointCount; i++)
                {
                    System.Numerics.Vector2 point = linePolygon.PointAt(i);
                    hash = Mix(Mix(hash, point.X), point.Y);
                }
                break;
            case Line line:
                hash = Mix(hash, line.Color);
                hash = Mix(Mix(hash, line.RelativePoint.X), line.RelativePoint.Y);
                hash = Mix(Mix(hash, line.IsDotted), line.LinePixelWidth);
                break;
            case LineGrid lineGrid:
                hash = Mix(Mix(Mix(hash, lineGrid.Color), lineGrid.RowCount), lineGrid.ColumnCount);
                hash = Mix(Mix(hash, lineGrid.RowWidth), lineGrid.ColumnWidth);
                break;
            case FilledStrokedRectangle filledStroked:
                hash = Mix(Mix(hash, filledStroked.FillColor), filledStroked.StrokeColor);
                hash = Mix(Mix(hash, filledStroked.IsFilled), filledStroked.StrokeWidth);
                break;
            case IRedrawFingerprintRenderable custom:
                hash = custom.MixRedrawFingerprint(hash, renderable);
                break;
            case InvisibleRenderable:
            case null:
                break;
            default:
                // A renderable this list does not read: assume it changed, so it is never stale.
                hash = Mix(hash, ++_unknownRenderableCounter);
                break;
        }

        if (renderable.IsRenderTarget)
        {
            // Its children are baked in PreRender and never reach the draw list.
            hash = MixSubtree(hash, renderable);
        }

        return hash;
    }

    // Each markup run's name, range and value. A built-in effect ([Wave], ...) adds its clock; a registered [Custom]
    // function can read anything, so it counts as changed every read (the rule IAnimatingRenderable.IsAnimating uses).
    private ulong MixInlineVariables(ulong hash, List<InlineVariable> variables)
    {
        hash = Mix(hash, variables.Count);
        bool hasEffect = false;
        bool hasCustomFunction = false;
        for (int i = 0; i < variables.Count; i++)
        {
            InlineVariable variable = variables[i];
            hash = Mix(hash, variable.VariableName);
            hash = Mix(Mix(hash, variable.StartIndex), variable.CharacterCount);
            object? value = variable.Value;
            if (value is ParameterizedLetterCustomizationCall call)
            {
                hash = Mix(Mix(Mix(hash, call.FunctionName), call.CharacterIndex), call.TextBlock);
                hash = MixIdentity(hash, call.BuiltInEffect);
                if (call.BuiltInEffect != null)
                {
                    hasEffect = true;
                }
                else if (!hasCustomFunction && (call.Function != null || call.ContextFunction != null))
                {
                    hasCustomFunction = true;
                }
            }
            else
            {
                // Color, byte and float hash by value; a font by reference.
                hash = Mix(hash, value == null ? 0 : value.GetHashCode());
            }
        }
        if (hasEffect)
        {
            hash = Mix(hash, Gum.Wireframe.BbCodeTextEffect.TimeSeconds());
        }
        if (hasCustomFunction)
        {
            hash = Mix(hash, ++_unknownRenderableCounter);
        }
        return hash;
    }

    // The current frame and its offset, which a glide moves between frame changes and a Sprite or NineSlice reads
    // only when it draws.
    private static ulong MixAnimationFrame(ulong hash, RenderingLibrary.Graphics.Animation.AnimationChainLogic animation)
    {
        Gum.Graphics.Animation.AnimationChain? chain = animation.CurrentChain;
        if (chain == null)
        {
            return Mix(hash, 0);
        }
        hash = MixIdentity(hash, chain);
        hash = Mix(hash, animation.CurrentFrameIndex);
        (float x, float y) = animation.CurrentOffset;
        return Mix(Mix(hash, x), y);
    }

#if !FRB
    // Whether the renderable is part of a Manual container's cached image, which stays as it is until the game refreshes it.
    private bool IsInsideManualBake(IRenderableIpso renderable)
    {
        for (IRenderableIpso? ancestor = renderable.Parent; ancestor != null; ancestor = ancestor.Parent)
        {
            if (ancestor.IsRenderTarget && TryGetManualBakePlan(ancestor, out _))
            {
                return true;
            }
        }
        return false;
    }
#endif

    // Visible descendants of a baked container. Not culled, so a change to a child the bake clips away still counts.
    private ulong MixSubtree(ulong hash, IRenderableIpso container)
    {
        ObservableCollection<IRenderableIpso> children = container.Children;
        if (children == null)
        {
            return hash;
        }
        for (int i = 0; i < children.Count; i++)
        {
            IRenderableIpso child = children[i];
            if (!child.Visible)
            {
                continue;
            }
            hash = MixIdentity(hash, child);
            hash = MixRenderable(hash, child);
            if (!child.IsRenderTarget)
            {
                hash = MixSubtree(hash, child);
            }
        }
        return hash;
    }
}

/// <summary>
/// Implemented by a renderable declared outside RenderingLibrary (Apos shapes, the default arc) to fold the values it draws with into the redraw
/// fingerprint (#9119). RenderingLibrary's own renderables are read by <see cref="Renderer"/> directly.
/// </summary>
internal interface IRedrawFingerprintRenderable
{
    /// <param name="drawnAs">What the draw list holds: the runtime that owns this renderable, or the renderable itself.</param>
    ulong MixRedrawFingerprint(ulong hash, IRenderableIpso drawnAs);
}

/// <summary>Mixing helpers for the redraw fingerprint (#9119).</summary>
internal static class RedrawFingerprint
{
    internal const ulong Seed = 14695981039346656037UL;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ulong Mix(ulong hash, ulong value)
    {
        hash ^= value;
        hash *= 0x9E3779B97F4A7C15UL;
        return hash ^ (hash >> 29);
    }

    internal static ulong Mix(ulong hash, double value) => Mix(hash, (ulong)System.BitConverter.DoubleToInt64Bits(value));
    internal static ulong Mix(ulong hash, float value) => Mix(hash, (ulong)(uint)System.BitConverter.SingleToInt32Bits(value));
    internal static ulong Mix(ulong hash, int value) => Mix(hash, (ulong)(uint)value);
    internal static ulong Mix(ulong hash, bool value) => Mix(hash, value ? 1UL : 2UL);
    internal static ulong MixIdentity(ulong hash, object? value) =>
        Mix(hash, value == null ? 0UL : (ulong)(uint)RuntimeHelpers.GetHashCode(value));
    internal static ulong Mix(ulong hash, float? value) => value.HasValue ? Mix(Mix(hash, 1), value.Value) : Mix(hash, 0);
    internal static ulong Mix(ulong hash, System.Drawing.Color color) => Mix(hash, color.ToArgb());
    internal static ulong Mix(ulong hash, string? value) => value == null ? Mix(hash, 0) : Mix(Mix(hash, value.Length), value.GetHashCode());

    internal static ulong Mix(ulong hash, System.Drawing.Rectangle? rectangle)
    {
        if (!rectangle.HasValue)
        {
            return Mix(hash, 0);
        }
        System.Drawing.Rectangle r = rectangle.Value;
        return Mix(Mix(Mix(Mix(hash, r.X), r.Y), r.Width), r.Height);
    }
}
