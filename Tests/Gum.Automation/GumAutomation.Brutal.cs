// Gum automation's BRUTAL adapter, used with GumAutomation.SkiaHost.cs.
using Brutal.GlfwApi;
using Gum.Wireframe;
using GumKeys = Gum.Forms.Input.Keys;

namespace Gum.Automation;

public sealed partial class GumAutomationHost
{
    /// <summary>
    /// A host for <paramref name="window"/> when <paramref name="args"/> contain <see cref="ScriptFlag"/>,
    /// otherwise null. Call it after the window is created. When the script ends the window is marked to
    /// close, so a <c>while (!window.ShouldClose)</c> loop ends.
    /// </summary>
    /// <param name="args">The process arguments.</param>
    /// <param name="window">The game's window.</param>
    /// <param name="extraRoots">
    /// Elements searched by name after GumService's roots, for visuals added with
    /// <c>AddToManagers</c> instead of <c>AddToRoot</c>. Enumerated on each search, so a list filled later works.
    /// </param>
    public static GumAutomationHost? FromArgs(string[] args, GlfwWindow window, IEnumerable<GraphicalUiElement>? extraRoots = null) =>
        FromArgs(args, game: null, extraRoots,
            hideBeforeShow: () => window.Position = new Brutal.Numerics.int2(-32000, -32000),
            saveFrame: path => SaveSkiaFrame(window.FramebufferSize.X, window.FramebufferSize.Y, path),
            exit: () => window.ShouldClose = true);

    /// <summary>
    /// When <paramref name="args"/> ask for a hidden script run, sets the GLFW hints that stop the next
    /// window from taking focus when it is shown. Call it just before <c>Glfw.CreateWindow</c>;
    /// <c>FromArgs</c> then moves the window off-screen.
    /// </summary>
    /// <param name="args">The process arguments.</param>
    public static void ApplyWindowHints(string[] args)
    {
        if (args.Contains(ScriptFlag) && args.Contains(HideFlag))
        {
            Glfw.WindowHint(GlfwWindowHint.Focused, Glfw.Constants.GLFW_FALSE);
            Glfw.WindowHint(GlfwWindowHint.FocusOnShow, Glfw.Constants.GLFW_FALSE);
        }
    }
}

public sealed partial class ScriptedKeyboard
{
    /// <inheritdoc/>
    protected override bool IsDeviceKeyDown(GumKeys key) => IsHeld(key);
}
