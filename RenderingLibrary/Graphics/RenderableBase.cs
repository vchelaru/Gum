using Gum;
using System;
using System.Collections.ObjectModel;
using System.Drawing;
using System.Linq;
using BlendState = Gum.BlendState;

namespace RenderingLibrary.Graphics;

public abstract class RenderableBase : IVisible, IRenderableIpso,
    ISetClipsChildren, IRenderTargetRenderable, IDrawnBoundsRenderable
{
    private RenderTargetUsageHandle? _renderTargetUsage;

    // A MemberwiseClone copies the source's handle; the clone must hold its own.
    private protected void ReacquireRenderTargetUsageAfterClone()
    {
        _renderTargetUsage = _renderTargetUsage != null ? RenderTargetUsageHandle.Acquire() : null;
    }

    public bool IsRenderTarget
    {
        get => _renderTargetUsage != null;
        set
        {
            if (value == (_renderTargetUsage != null))
            {
                return;
            }

            if (value)
            {
                _renderTargetUsage = RenderTargetUsageHandle.Acquire();
            }
            else
            {
                _renderTargetUsage!.Release();
                _renderTargetUsage = null;
            }
        }
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Set this via the strongly-typed runtime property (e.g.
    /// <c>ContainerRuntime.RenderTargetEffect</c>) rather than assigning it directly.
    /// </remarks>
    public object? RenderTargetEffect { get; set; }

    /// <inheritdoc/>
    public ShaderParameterCollection? ShaderParameters { get; set; }

    /// <inheritdoc/>
    public RenderTargetRefreshMode RenderTargetRefreshMode { get; set; }

    /// <inheritdoc/>
    public int RenderTargetRefreshVersion { get; set; }

    /// <inheritdoc/>
    public bool AbsoluteVisible => ((IVisible)this).GetAbsoluteVisible();
    /// <inheritdoc/>
    IVisible? IVisible.Parent { get { return Parent as IVisible; } }

    public BlendState BlendState { get; set; } = BlendState.NonPremultiplied;

    protected ObservableCollectionNoReset<IRenderableIpso> _children = new ();
    public ObservableCollection<IRenderableIpso> Children => _children;
    ColorOperation IRenderableIpso.ColorOperation => ColorOperation.Modulate;
    // If a GUE uses this, it needs to support storing the values.
    public bool ClipsChildren { get; set; }

    float height;
    public float Height
    {
        get { return height; }
        set
        {
            global::RenderingLibrary.Graphics.NonFiniteCheck.ThrowIfNotFinite(value, "Height");
            height = value;
        }
    }

    public string? Name { get; set; }

    protected IRenderableIpso? _parent;
    public IRenderableIpso? Parent
    {
        get { return _parent; }
        set
        {
            if (_parent != value)
            {
                if (_parent != null)
                {
                    _parent.Children.Remove(this);
                }
                _parent = value;
                if (_parent != null)
                {
                    _parent.Children.Add(this);
                }
            }
        }
    }

    float _rotationValue;
    public float Rotation
    {
        get { return _rotationValue; }
        set
        {
            global::RenderingLibrary.Graphics.NonFiniteCheck.ThrowIfNotFinite(value, "Rotation");
            _rotationValue = value;
        }
    }

    public object? Tag { get; set; }

    public bool Visible { get; set; } = true;

    float width;
    public float Width
    {
        get { return width; }
        set
        {
            global::RenderingLibrary.Graphics.NonFiniteCheck.ThrowIfNotFinite(value, "Width");
            width = value;
        }
    }

    public bool Wrap => false;

    float _xValue;
    public float X
    {
        get { return _xValue; }
        set
        {
            global::RenderingLibrary.Graphics.NonFiniteCheck.ThrowIfNotFinite(value, "X");
            _xValue = value;
        }
    }

    float _yValue;
    public float Y
    {
        get { return _yValue; }
        set
        {
            global::RenderingLibrary.Graphics.NonFiniteCheck.ThrowIfNotFinite(value, "Y");
            _yValue = value;
        }
    }

    public float Z { get; set; }

    public bool FlipHorizontal { get; set; }


    int IRenderableIpso.Alpha => 255;


    public virtual string BatchKey => string.Empty;

    /// <summary>
    /// True when <see cref="Render"/> would draw nothing this frame, so the orderers can leave this
    /// renderable out of the draw list. Default false.
    /// </summary>
    public virtual bool RendersNothing => false;

    public virtual object? BatchSortKey => null;


    public virtual void StartBatch(ISystemManagers systemManagers) 
    {
    }
    public virtual void EndBatch(ISystemManagers systemManagers) 
    { 
    }

    public virtual void PreRender() { }

    /// <inheritdoc cref="IRenderable.PreRender(ISystemManagers)"/>
    public virtual void PreRender(ISystemManagers managers) => PreRender();

    public abstract void Render(ISystemManagers managers);

    /// <summary>
    /// Unknown by default, so a derived renderable that draws outside its box is never reordered
    /// past a draw it overlaps. Override it for a renderable whose drawn area is known.
    /// </summary>
    public virtual bool TryGetLocalDrawnBounds(out float left, out float top, out float right, out float bottom)
    {
        left = top = right = bottom = 0;
        return false;
    }


    void IRenderableIpso.SetParentDirect(IRenderableIpso? parent)
    {
        _parent = parent;
    }

    public override string? ToString()
    {
        return Name;
    }
}
