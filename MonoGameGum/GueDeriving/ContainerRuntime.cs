using Gum.RenderingLibrary;
using Gum.Wireframe;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

#if XNALIKE
using BlendStateAlias = global::Microsoft.Xna.Framework.Graphics.BlendState;
#else
using BlendStateAlias = global::Gum.BlendState;
#endif

#if FRB
namespace MonoGameGum.GueDeriving;
#else
namespace Gum.GueDeriving;
#endif


public class ContainerRuntime : InteractiveGue
{
    public int Alpha
    {
        get => (RenderableComponent as InvisibleRenderable)?.Alpha ?? 255;
        set
        {
            if (RenderableComponent is InvisibleRenderable invisibleRenderable)
            {
                invisibleRenderable.Alpha = value;
                NotifyPropertyChanged();
            }
        }
    }

    /// <summary>Whether this container renders its children to a render target. Settable, unlike the read-only GraphicalUiElement.IsRenderTarget.</summary>
    public new bool IsRenderTarget
    {
        get => (RenderableComponent as InvisibleRenderable)?.IsRenderTarget ?? false;
        set
        {
            if (RenderableComponent is InvisibleRenderable invisibleRenderable)
            {
                invisibleRenderable.IsRenderTarget = value;
                NotifyPropertyChanged();
            }
        }
    }

    /// <summary>
    /// How this container hides children that cross its edges when <see cref="GraphicalUiElement.ClipsChildren"/>
    /// is true. <see cref="global::RenderingLibrary.ClipMode.Scissor"/> (the default) cuts them at the edges.
    /// <see cref="global::RenderingLibrary.ClipMode.Bounds"/> skips every child not fully inside, so nothing is cut and
    /// the batch is not restarted.
    /// </summary>
    public global::RenderingLibrary.ClipMode ClipMode
    {
        get => ClipModeCore;
        set => ClipModeCore = value;
    }

#if XNALIKE
    /// <summary>
    /// An optional shader applied when this container is drawn back to the screen as a
    /// render target. Only has an effect when <see cref="IsRenderTarget"/> is true. The
    /// effect is bound for the single sprite draw that blits the container's render target
    /// to the screen, so it acts as a post-process over the whole container's contents.
    /// </summary>
    public global::Microsoft.Xna.Framework.Graphics.Effect? RenderTargetEffect
    {
        get => (RenderableComponent as InvisibleRenderable)?.RenderTargetEffect
            as global::Microsoft.Xna.Framework.Graphics.Effect;
        set
        {
            if (RenderableComponent is InvisibleRenderable invisibleRenderable)
            {
                invisibleRenderable.RenderTargetEffect = value;
            }
        }
    }

#endif

#if XNALIKE || SKIA
    /// <summary>
    /// How often this render-target container re-renders its children. <see cref="RenderTargetRefreshMode.EveryFrame"/>
    /// (the default) re-bakes every frame. <see cref="RenderTargetRefreshMode.Manual"/> bakes the children once, applies
    /// <see cref="RenderTargetEffect"/> once into the cached result, and then draws that result as a plain sprite
    /// until <see cref="RefreshRenderTarget"/> is called. A Manual container also re-bakes by itself on its first draw,
    /// after it was not drawn for a frame (the cache is released), and when its pixel size or the camera zoom changes.
    /// Changing a child, the effect, or the shader parameters does not re-bake; call <see cref="RefreshRenderTarget"/>.
    /// A <see cref="SpriteRuntime.RenderTargetTextureSource"/> pointing at a Manual container shows the cached image, which
    /// already has <see cref="RenderTargetEffect"/> applied (an EveryFrame source gives the sprite its unshaded target).
    /// Only the layered draw paths bake a Manual container; the GumBatch immediate and deferred paths draw nothing for
    /// one unless a layered draw cached it.
    /// Only has an effect when <see cref="IsRenderTarget"/> is true.
    /// </summary>
    public RenderTargetRefreshMode RenderTargetRefreshMode
    {
        get => (RenderableComponent as InvisibleRenderable)?.RenderTargetRefreshMode ?? RenderTargetRefreshMode.EveryFrame;
        set
        {
            if (RenderableComponent is InvisibleRenderable invisibleRenderable)
            {
                invisibleRenderable.RenderTargetRefreshMode = value;
            }
        }
    }

    /// <summary>
    /// Makes a <see cref="RenderTargetRefreshMode.Manual"/> container re-bake the next time it is drawn. Has no
    /// effect in <see cref="RenderTargetRefreshMode.EveryFrame"/> mode, which re-bakes anyway.
    /// </summary>
    public void RefreshRenderTarget()
    {
        if (RenderableComponent is InvisibleRenderable invisibleRenderable)
        {
            invisibleRenderable.RefreshRenderTarget();
        }
    }
#endif

#if RAYLIB
    /// <summary>
    /// An optional GLSL <see cref="global::Raylib_cs.Shader"/> applied when this container is drawn
    /// back to the screen as a render target. Only has an effect when <see cref="IsRenderTarget"/>
    /// is true. The shader is bound (<c>BeginShaderMode</c>) for the single texture draw that
    /// composites the container's baked render target, so it acts as a post-process over the whole
    /// container's contents. Load a shader with <c>Raylib.LoadShader</c> /
    /// <c>Raylib.LoadShaderFromMemory</c> and assign it here (raylib loads GLSL directly, so no
    /// shader-compiler dependency is needed).
    /// </summary>
    public global::Raylib_cs.Shader? RenderTargetEffect
    {
        get => (RenderableComponent as InvisibleRenderable)?.RenderTargetEffect
            as global::Raylib_cs.Shader?;
        set
        {
            if (RenderableComponent is InvisibleRenderable invisibleRenderable)
            {
                invisibleRenderable.RenderTargetEffect = value;
            }
        }
    }
#elif SKIA
    /// <summary>
    /// An optional compiled SkSL <see cref="global::SkiaSharp.SKRuntimeEffect"/> applied when this
    /// container is drawn back to the screen as a render target. Only has an effect when
    /// <see cref="IsRenderTarget"/> is true. The effect is image-independent (it declares a
    /// <c>uniform shader SpriteTexture</c> child) — the baked render-target image is bound to that
    /// child and the resulting <c>SKShader</c> built only at composite time, since the image isn't
    /// known until the bake completes. Compile SkSL with
    /// <c>SKRuntimeEffect.CreateShader(sksl, out errors)</c> and assign the result here.
    /// </summary>
    public global::SkiaSharp.SKRuntimeEffect? RenderTargetEffect
    {
        get => (RenderableComponent as InvisibleRenderable)?.RenderTargetEffect
            as global::SkiaSharp.SKRuntimeEffect;
        set
        {
            if (RenderableComponent is InvisibleRenderable invisibleRenderable)
            {
                invisibleRenderable.RenderTargetEffect = value;
            }
        }
    }
#endif

#if XNALIKE || RAYLIB || SKIA
    /// <summary>
    /// A file reference (e.g. a <c>.fx</c> path on XNA-likes, a <c>.fs</c>/<c>.glsl</c> path on
    /// raylib, or a <c>.sksl</c> path on Skia) to a post-process shader applied when this container
    /// is drawn back to the screen as a render target. Mirrors how a Sprite references a texture:
    /// setting this routes through the string property path, which resolves the reference via the
    /// active backend's registered resolver (XNA-like/raylib:
    /// <c>Gum.Wireframe.CustomSetPropertyOnRenderable.RenderTargetEffectResolver</c>; Skia:
    /// <c>SkiaGum.CustomSetPropertyOnRenderable.RenderTargetEffectResolver</c>) and assigns the
    /// result to <see cref="RenderTargetEffect"/>. With no resolver registered (or one that returns null
    /// for the file), whatever the extension, the assignment fails like a missing file: it honors
    /// <c>GraphicalUiElement.MissingFileBehavior</c> (throwing by default once the GumService is
    /// initialized; <c>ConsumeSilently</c> reports through <c>PropertyAssignmentError</c> and renders
    /// unshaded) and the message suggests registering a resolver, for example the ShadowDusk package for
    /// the runtime (<c>Gum.MonoGame.ShadowDusk</c>, which sets itself up; the raylib and Skia packages also need
    /// <c>UseShadowDusk()</c> once at startup, before
    /// creating any element that uses a SourceShaderFile). Only has an effect when
    /// <see cref="IsRenderTarget"/> is true. Write-only: there is no backing field; the resolved
    /// effect is read back via <see cref="RenderTargetEffect"/>.
    /// </summary>
    public string? SourceShaderFile
    {
        set => base.SetProperty("SourceShaderFile", value);
    }
#endif

    private void SetShaderParameterValue(string name, ShaderParameterValue value)
    {
        if (RenderableComponent is InvisibleRenderable invisibleRenderable)
        {
            invisibleRenderable.ShaderParameters ??= new ShaderParameterCollection();
            invisibleRenderable.ShaderParameters.Set(name, value);
        }
    }

    /// <summary>
    /// Sets a float parameter of this container's render-target shader. The value is applied to the
    /// shader just before the container is drawn back to the screen, so several containers can share
    /// one shader with different values. A name the shader does not declare is ignored. Setting an
    /// existing name does not allocate.
    /// </summary>
    public void SetShaderParameter(string name, float value) =>
        SetShaderParameterValue(name, ShaderParameterValue.FromFloat(value));

    /// <summary>Sets an int parameter of this container's render-target shader.</summary>
    public void SetShaderParameter(string name, int value) =>
        SetShaderParameterValue(name, ShaderParameterValue.FromInt(value));

    /// <summary>Sets a bool parameter of this container's render-target shader.</summary>
    public void SetShaderParameter(string name, bool value) =>
        SetShaderParameterValue(name, ShaderParameterValue.FromBool(value));

    /// <summary>Sets a two component float vector parameter of this container's render-target shader.</summary>
    public void SetShaderParameter(string name, float x, float y) =>
        SetShaderParameterValue(name, ShaderParameterValue.FromVector2(x, y));

    /// <summary>Sets a three component float vector parameter of this container's render-target shader.</summary>
    public void SetShaderParameter(string name, float x, float y, float z) =>
        SetShaderParameterValue(name, ShaderParameterValue.FromVector3(x, y, z));

    /// <summary>
    /// Sets a four component float vector parameter of this container's render-target shader. Pass a
    /// color as its red, green, blue and alpha components in the 0 to 1 range.
    /// </summary>
    public void SetShaderParameter(string name, float x, float y, float z, float w) =>
        SetShaderParameterValue(name, ShaderParameterValue.FromVector4(x, y, z, w));

    /// <summary>Sets a two component float vector parameter of this container's render-target shader.</summary>
    public void SetShaderParameter(string name, System.Numerics.Vector2 value) =>
        SetShaderParameterValue(name, ShaderParameterValue.FromVector2(value.X, value.Y));

    /// <summary>Sets a three component float vector parameter of this container's render-target shader.</summary>
    public void SetShaderParameter(string name, System.Numerics.Vector3 value) =>
        SetShaderParameterValue(name, ShaderParameterValue.FromVector3(value.X, value.Y, value.Z));

    /// <summary>Sets a four component float vector parameter of this container's render-target shader.</summary>
    public void SetShaderParameter(string name, System.Numerics.Vector4 value) =>
        SetShaderParameterValue(name, ShaderParameterValue.FromVector4(value.X, value.Y, value.Z, value.W));

    /// <summary>Removes every shader parameter set with <c>SetShaderParameter</c>.</summary>
    public void ClearShaderParameters()
    {
        if (RenderableComponent is InvisibleRenderable invisibleRenderable)
        {
            invisibleRenderable.ShaderParameters?.Clear();
        }
    }


#if !SOKOL
    // Falls back to the renderable default when there is no renderable (fullInstantiation: false),
    // matching how Alpha and IsRenderTarget fall back.
    global::Gum.BlendState ContainedBlendState =>
        RenderableComponent?.BlendState ?? global::Gum.BlendState.NonPremultiplied;

    public BlendStateAlias BlendState
    {
#if XNALIKE
        get => ContainedBlendState.ToXNA();
#else
        get => ContainedBlendState;
#endif
        set
        {
            if (RenderableComponent is InvisibleRenderable invisibleRenderable)
            {
#if XNALIKE
                invisibleRenderable.BlendState = value.ToGum();
#else
                invisibleRenderable.BlendState = value;
#endif
                NotifyPropertyChanged();
                NotifyPropertyChanged(nameof(Blend));
            }
        }
    }

    public Gum.RenderingLibrary.Blend? Blend
    {
        get
        {
            return Gum.RenderingLibrary.BlendExtensions.ToBlend(ContainedBlendState);
        }
        set
        {
            if (value.HasValue)
            {
#if XNALIKE
                BlendState = value.Value.ToBlendState().ToXNA();
#else
                BlendState = value.Value.ToBlendState();
#endif
            }
            // NotifyPropertyChanged handled by BlendState:
        }
    }
#endif

    public ContainerRuntime()
    {
        Instantiate();
    }

    public ContainerRuntime(bool fullInstantiation = true)
    {
        if (fullInstantiation)
        {
            Instantiate();
        }
    }

    private void Instantiate()
    {
        SetContainedObject(new InvisibleRenderable());
        HasEvents = true;
        Width = 150;
        Height = 150;
    }

#if !SOKOL
    /// <inheritdoc cref="GraphicalUiElement.AddToManagers()"/>
    [Obsolete("Use the AddToRoot extension method instead (e.g. myContainer.AddToRoot()).")]
    public new void AddToManagers() => base.AddToManagers(SystemManagers.Default, layer: null);
#endif

    // Container is a transparent wrapper whose own Render is a no-op (InvisibleRenderable).
    // BatchKey must match what StartBatch actually begins — and StartBatch begins nothing
    // here. Returning a child's BatchKey to "pre-claim" a batch is a broken peephole: the
    // claim suppresses the first child's batch transition (keys match, transition skipped),
    // but the matching batch was never actually started. The first descendant shape then
    // queues into a stale or absent batch, producing intermittent draw-order artifacts that
    // depend on whatever state leaked in from the prior Renderer.Begin/End cycle. Empty key
    // lets each child fire its own transition normally.
    public override string BatchKey => string.Empty;

    public override object? BatchSortKey => null;
}
