#if SKIA
using Gum.GueDeriving;
using SkiaGum.Renderables;
using SkiaSharp;
#endif
using Gum;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Diagnostics.CodeAnalysis;

namespace RenderingLibrary.Graphics;

/// <remarks>
/// The type annotation makes the trimmer keep the public properties of every renderable. The
/// data-driven variable path (<c>ApplyState</c> → <c>SetProperty</c>) falls back to resolving them
/// by name through reflection, so they would silently stop applying if they were trimmed.
/// </remarks>
[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)]
public interface IRenderableIpso : IRenderable, IPositionedSizedObject, IVisible
{
    bool IsRenderTarget { get; }

    int Alpha { get; }
    bool ClipsChildren { get;  }
    new IRenderableIpso? Parent { get; set; }
    ObservableCollection<IRenderableIpso> Children { get; }
    ColorOperation ColorOperation { get; }

    void SetParentDirect(IRenderableIpso? newParent);

}

/// <summary>
/// Implemented by a layout wrapper (e.g. <c>GraphicalUiElement</c>) that owns a separate, inner
/// renderable object. Backend-agnostic code that needs to reach the actual drawable object a
/// wrapper wraps — e.g. the off-screen cull test needing <see cref="IWrappedText"/>, which is
/// implemented by the renderable, not the wrapper — can check for this interface instead of
/// depending on the wrapper type directly (which would require a dependency this project doesn't
/// have). See #4144.
/// </summary>
public interface IHasRenderableComponent
{
    IRenderable? RenderableComponent { get; }
}

/// <summary>
/// Reports the area a renderable draws to, which can be larger than its layout box: text lines past
/// <c>Height</c>, a drop shadow, anti-aliasing, a line's stroke. <c>BatchKeyGroupedOrderer</c> reads it
/// to decide which draws overlap and so must keep their order. A renderable that does not implement
/// this, or returns false, is treated as overlapping every other draw.
/// </summary>
public interface IDrawnBoundsRenderable
{
    /// <summary>
    /// Writes a rectangle that contains every pixel this renderable draws, in world units relative to
    /// its absolute top-left before rotation (the caller applies the absolute rotation), and returns
    /// true. Returns false when the drawn area is not known.
    /// </summary>
    bool TryGetLocalDrawnBounds(out float left, out float top, out float right, out float bottom);
}

/// <summary>
/// Implemented by renderables that can act as a render target: their children are drawn into an
/// offscreen texture which is then blitted back to the screen, optionally post-processed. This is
/// the shared home for render-target state that is NOT universal to every renderable, so the
/// <c>Renderer</c> can drive render-target rendering without knowing the concrete renderable type.
/// Both the runtime container renderable (<see cref="RenderableBase"/>, e.g.
/// <c>InvisibleRenderable</c>) and the Gum editor's container renderable
/// (<c>RenderingLibrary.Math.Geometry.LineRectangle</c>, which carries the editor outline)
/// implement it. The universal render-target inputs — <c>IsRenderTarget</c> and <c>Alpha</c> —
/// already live on <see cref="IRenderableIpso"/>; this interface is the place to add further
/// render-target-only state in the future.
/// </summary>
public interface IRenderTargetRenderable
{
    /// <summary>
    /// Optional post-process effect applied when the render target's cached texture is blitted back
    /// to the screen (issue #816). Typed <c>object?</c> so the shared rendering layer stays
    /// backend-agnostic; the xnalike <c>Renderer</c> casts it to a MonoGame <c>Effect</c>. Null
    /// means the container is blitted unshaded.
    /// </summary>
    object? RenderTargetEffect { get; set; }

    /// <summary>
    /// Shader parameter values applied to <see cref="RenderTargetEffect"/> just before each blit.
    /// Null until the first parameter is set, so containers without one pay nothing.
    /// </summary>
    ShaderParameterCollection? ShaderParameters { get; set; }

    /// <summary>
    /// How often the container re-renders its children into its render target. The default,
    /// <see cref="RenderTargetRefreshMode.EveryFrame"/>, re-bakes every frame.
    /// </summary>
    RenderTargetRefreshMode RenderTargetRefreshMode { get; set; }

    /// <summary>
    /// Incremented by <see cref="RenderTargetRenderableExtensions.RefreshRenderTarget"/>. A
    /// <see cref="RenderTargetRefreshMode.Manual"/> container re-bakes when its cached image was baked at an
    /// older value.
    /// </summary>
    int RenderTargetRefreshVersion { get; set; }
}

/// <summary>
/// How often a render-target container re-renders its children into its render target.
/// </summary>
public enum RenderTargetRefreshMode
{
    /// <summary>Re-bake and re-composite every frame. Always correct, costs a render-target round trip per container per frame.</summary>
    EveryFrame,

    /// <summary>
    /// Bake once, keep the result, and draw it as a plain sprite until the container is told to refresh,
    /// changes size, the camera zoom changes, or the cache is released because the container was not drawn for a frame.
    /// A <c>Sprite.RenderTargetTextureSource</c> that points at a manual container shows the cached image, which already
    /// has the container's effect applied (an every-frame source hands over its unshaded target). Only the layered
    /// draw paths bake a manual container; the GumBatch immediate and deferred paths draw nothing for one unless a
    /// layered draw cached it, and render targets nested in <c>GumBatch.Draw</c> are not supported there at all.
    /// </summary>
    Manual,
}

public static class RenderTargetRenderableExtensions
{
    /// <summary>Makes a <see cref="RenderTargetRefreshMode.Manual"/> container re-bake the next time it is drawn.</summary>
    public static void RefreshRenderTarget(this IRenderTargetRenderable renderable) =>
        renderable.RenderTargetRefreshVersion++;
}

/// <summary>
/// Implemented by a renderable that needs a stencil buffer on the render target it is baked into
/// (issue #5696). The xnalike <c>Renderer</c> allocates a stencil-capable bake target only for a
/// container whose subtree holds a visible renderable reporting true here.
/// </summary>
public interface IStencilRenderable
{
    /// <summary>True while the renderable's current state draws through the stencil buffer.</summary>
    bool RequiresStencilBuffer { get; }
}

/// <summary>
/// Implemented by a renderable (or its runtime wrapper) that displays another container's baked
/// render-target texture as its pixel source. The <c>Renderer</c>'s render-target detection walk
/// (<c>CollectReferencedRenderTargets</c>) tests for this interface to discover which containers
/// must bake this frame — even invisible ones, as long as a visible referencer points at them.
/// Type-neutral (the source is an <see cref="IRenderableIpso"/>, not a backend texture type) so it
/// lives here in GumCommon and every backend — xnalike, raylib, Skia — implements the one path.
/// </summary>
public interface IRenderTargetTextureReferencer
{
    IRenderableIpso? RenderTargetTextureSource { get; }
}


public static class IRenderableIpsoExtensions
{
    /// <summary>
    /// Whether this or an ancestor below the nearest render target is not visible. A render target (this one
    /// included) is laid out while hidden because something else may draw it, so a hidden render target does
    /// not hide what it holds, but an element hidden inside one is hidden like it would be anywhere else.
    /// </summary>
    public static bool IsHiddenWithinRenderTarget(this IRenderableIpso ipso)
    {
        for (IRenderableIpso? current = ipso; current != null; current = current.Parent)
        {
            if (current.IsRenderTarget)
            {
                return false;
            }
            if (current is IVisible visible && !visible.Visible)
            {
                return true;
            }
        }
        return false;
    }

    public static bool IsInRenderTargetRecursively(this IRenderableIpso ipso)
    {
        if(ipso.IsRenderTarget)
        {
            return true;
        }
        else if(ipso.Parent != null)
        {
            return ipso.Parent.IsInRenderTargetRecursively();
        }
        else
        {
            return false;
        }
    }
}

/// <summary>
/// An ObservableCollection that throws on any mutation attempt.
/// Used as a shared empty sentinel so callers never receive null.
/// </summary>
public class FrozenObservableCollection<T> : ObservableCollection<T>
{
    protected override void InsertItem(int index, T item) =>
        throw new NotSupportedException("Collection is read-only.");
    protected override void RemoveItem(int index) =>
        throw new NotSupportedException("Collection is read-only.");
    protected override void SetItem(int index, T item) =>
        throw new NotSupportedException("Collection is read-only.");
    protected override void ClearItems() =>
        throw new NotSupportedException("Collection is read-only.");
    protected override void MoveItem(int oldIndex, int newIndex) =>
        throw new NotSupportedException("Collection is read-only.");
}

public class ObservableCollectionNoReset<T> : ObservableCollection<T>
{
    protected override void ClearItems()
    {
        List<T> removed = new List<T>(this);
        if(this.Count > 0)
        {
            base.ClearItems();
            var args = new NotifyCollectionChangedEventArgs(
                NotifyCollectionChangedAction.Remove, 
                removed,
                0);
            base.OnCollectionChanged(args);
        }
    }

    protected override void OnCollectionChanged(NotifyCollectionChangedEventArgs e)
    {
        if (e.Action != NotifyCollectionChangedAction.Reset)
            base.OnCollectionChanged(e);
    }

    /// <summary>
    /// Inserts an item without raising CollectionChanged. Used by wrappers that mirror this
    /// collection and raise their own notification, so an event here would only allocate args for
    /// a handler that ignores them.
    /// </summary>
    public void InsertWithoutNotification(int index, T item)
    {
        Items.Insert(index, item);
        OnItemsChangedWithoutNotification();
    }

    /// <summary>
    /// Removes the item at the specified index without raising CollectionChanged. See
    /// <see cref="InsertWithoutNotification"/> for when to use this.
    /// </summary>
    public void RemoveAtWithoutNotification(int index)
    {
        Items.RemoveAt(index);
        OnItemsChangedWithoutNotification();
    }

    /// <summary>
    /// Replaces the item at the specified index without raising CollectionChanged. See
    /// <see cref="InsertWithoutNotification"/> for when to use this.
    /// </summary>
    public void SetWithoutNotification(int index, T item)
    {
        Items[index] = item;
        OnItemsChangedWithoutNotification();
    }

    /// <summary>
    /// Removes all items without raising CollectionChanged. See
    /// <see cref="InsertWithoutNotification"/> for when to use this.
    /// </summary>
    public void ClearWithoutNotification()
    {
        Items.Clear();
        OnItemsChangedWithoutNotification();
    }

    /// <summary>
    /// Called after a *WithoutNotification method changed the items, so a subclass that caches facts
    /// about its items can drop them.
    /// </summary>
    protected virtual void OnItemsChangedWithoutNotification()
    {
    }

    /// <summary>
    /// Moves an item without raising CollectionChanged. See
    /// <see cref="InsertWithoutNotification"/> for when to use this.
    /// </summary>
    public void MoveWithoutNotification(int oldIndex, int newIndex)
    {
        T item = Items[oldIndex];
        Items.RemoveAt(oldIndex);
        Items.Insert(newIndex, item);
        OnItemsChangedWithoutNotification();
    }
}
/// <summary>
/// Implemented by a renderable whose <see cref="IRenderableIpso.Alpha"/> fades its children: a Container
/// (<see cref="InvisibleRenderable"/>, or the Gum editor's container outline). Other parents, such as a
/// half-transparent rectangle behind opaque text, keep their alpha to themselves.
/// </summary>
public interface IFadesChildrenRenderable
{
    /// <summary>True when this renderable's alpha multiplies into every descendant's drawn alpha.</summary>
    bool FadesChildren { get; }
}
