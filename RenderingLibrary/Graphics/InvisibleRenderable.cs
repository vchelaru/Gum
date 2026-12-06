using Gum;
using System;
using System.Collections.ObjectModel;
using System.Drawing;
using System.Linq;
using BlendState = Gum.BlendState;

namespace RenderingLibrary.Graphics;

public class InvisibleRenderable : RenderableBase, ICloneable, IRenderableIpso, IFadesChildrenRenderable
{

    // Is this actually needed publicly?
    // Yes, it is set by CustomSetPropertyOnRenderable
    public virtual int Alpha { get; set; } = 255;

    int IRenderableIpso.Alpha => (int)this.Alpha;

    /// <summary>
    /// A Container fades its children by its <see cref="Alpha"/>. Only a plain InvisibleRenderable is a
    /// Container: renderables derived from it (raylib's Sprite and shapes, for example) draw themselves
    /// and keep their alpha to themselves.
    /// </summary>
    public virtual bool FadesChildren => GetType() == typeof(InvisibleRenderable);

    /// <summary>
    /// Normalizes an alpha value arriving from the string-based property dispatch, which is an
    /// int or a float depending on caller, into the int the Alpha properties expect. Lives here
    /// (shared, FRB-compiled source) rather than on a GueDeriving runtime so both the core and
    /// Skia dispatchers - and the FRB build, which compiles no GueDeriving runtimes - can reach
    /// the same normalization. Unrecognized value types fall back to fully opaque.
    /// </summary>
    public static int NormalizeDispatchedAlpha(object value)
    {
        if (value is int intValue)
        {
            return intValue;
        }
        else if (value is float floatValue)
        {
            return (int)floatValue;
        }
        else
        {
            return 255;
        }
    }

    public override void Render(ISystemManagers managers)
    {

    }

    /// <summary>
    /// The layout box. It draws nothing itself, but a container's box is what keeps its children
    /// after it in <c>BatchKeyGroupedOrderer</c>. A derived class may draw in <see cref="Render"/>,
    /// so it stays unknown unless it overrides this.
    /// </summary>
    public override bool TryGetLocalDrawnBounds(out float left, out float top, out float right, out float bottom)
    {
        if (GetType() != typeof(InvisibleRenderable))
        {
            return base.TryGetLocalDrawnBounds(out left, out top, out right, out bottom);
        }

        this.GetLocalLayoutBounds(out left, out top, out right, out bottom);
        return true;
    }

    object ICloneable.Clone()
    {
        return Clone();
    }
    /// <summary>
    /// Creates a copy with its own children collection and no parent. A derived renderable that
    /// holds mutable reference state (such as a point list) overrides this to copy it.
    /// </summary>
    public virtual InvisibleRenderable Clone()
    {
        var newInstance = (InvisibleRenderable)this.MemberwiseClone();
        ((IRenderableIpso)newInstance).SetParentDirect(null);

        newInstance._children = new ();
        newInstance.ReacquireRenderTargetUsageAfterClone();

        return newInstance;
    }

}
