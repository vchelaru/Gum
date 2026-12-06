using Raylib_cs;
using RenderingLibrary.Graphics;

namespace Gum.Renderables;

/// <summary>Applies the alpha a renderable inherits from its Container ancestors (<see cref="ContainerAlpha"/>) to a raylib color.</summary>
internal static class ContainerAlphaExtensions
{
    /// <summary>The straight (not premultiplied) color with its alpha multiplied by <see cref="ContainerAlpha.Current"/>.</summary>
    public static Color WithContainerAlpha(this Color color) =>
        ContainerAlpha.Current >= 1f ? color : new Color(color.R, color.G, color.B, (byte)ContainerAlpha.Apply(color.A));
}
