// Gum automation's Silk.NET adapter, used with GumAutomation.SkiaHost.cs.
using Gum.Wireframe;
using Silk.NET.Input;
using Silk.NET.Maths;
using Silk.NET.Windowing;

namespace Gum.Automation;

public sealed partial class GumAutomationHost
{
    /// <summary>
    /// A host for <paramref name="window"/> when <paramref name="args"/> contain <see cref="ScriptFlag"/>,
    /// otherwise null. Call it after <c>window.Initialize()</c>. When the script ends the window is closed,
    /// so a <c>while (!window.IsClosing)</c> loop ends.
    /// </summary>
    /// <param name="args">The process arguments.</param>
    /// <param name="window">The game's window.</param>
    /// <param name="extraRoots">
    /// Elements searched by name after GumService's roots, for visuals added with
    /// <c>AddToManagers</c> instead of <c>AddToRoot</c>. Enumerated on each search, so a list filled later works.
    /// </param>
    public static GumAutomationHost? FromArgs(string[] args, IWindow window, IEnumerable<GraphicalUiElement>? extraRoots = null) =>
        FromArgs(args, game: null, extraRoots,
            hideBeforeShow: () => window.Position = new Vector2D<int>(-32000, -32000),
            saveFrame: path => SaveSkiaFrame(window.FramebufferSize.X, window.FramebufferSize.Y, path),
            exit: window.Close);
}

public sealed partial class ScriptedKeyboard
{
    /// <inheritdoc/>
    protected override bool IsKeyPressed(Key key) => _heldThisFrame.Any(held => TryGetDeviceKey(held, out Key device) && device == key);
}
