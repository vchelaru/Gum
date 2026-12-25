using Apos.Shapes;
using Gum.Wireframe;
using System.IO;

namespace Gum.Content;

/// <summary>
/// Loads and caches <see cref="ShapeSvg"/> documents for the Apos.Shapes-backed
/// <see cref="Gum.GueDeriving.SvgRuntime"/>.
/// </summary>
/// <remarks>
/// Apos.Shapes does no caching of its own — <see cref="ShapeSvg"/>'s own documentation says
/// "loading is the expensive part, so load a drawing once and keep it," and one document can back
/// any number of batches.
/// </remarks>
public static class ShapeSvgLoader
{
    /// <summary>
    /// Returns the <see cref="ShapeSvg"/> for <paramref name="fileName"/>, loading and caching it
    /// on first request. A file that is missing or isn't SVG this can read follows
    /// <see cref="GraphicalUiElement.MissingFileBehavior"/> like a Sprite's image does:
    /// <c>ThrowException</c> throws a <see cref="FileNotFoundException"/> naming the file, otherwise
    /// this returns <c>null</c> and raises <c>PropertyAssignmentError</c>. A failure is never cached,
    /// so a file fixed on disk loads on the next call.
    /// </summary>
    public static ShapeSvg? Load(string fileName) => Load(fileName, owner: null);

    /// <summary>
    /// <see cref="Load(string)"/> that also names <paramref name="owner"/> (by its Tag) in a failure message.
    /// </summary>
    internal static ShapeSvg? Load(string fileName, GraphicalUiElement? owner) =>
        DocumentLoader.Load(fileName, owner, "Svg", "an SVG",
            static stream => ShapeSvg.TryLoad(stream, out ShapeSvg? svg) ? svg : null);
}
