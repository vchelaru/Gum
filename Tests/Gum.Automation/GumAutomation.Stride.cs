// Gum automation's Stride adapter, used with GumAutomation.SkiaHost.cs.
using Gum.Wireframe;
using Stride.Engine;
using StrideKeys = Stride.Input.Keys;

namespace Gum.Automation;

public sealed partial class GumAutomationHost
{
    /// <summary>
    /// A host for <paramref name="game"/> when <paramref name="args"/> contain <see cref="ScriptFlag"/>,
    /// otherwise null. Call it after <c>GumUI.Initialize(game)</c>. Stride ticks Gum itself, so the host
    /// adds a script that calls <see cref="BeforeUpdate"/> in each frame's update, before Gum's draw-time
    /// update; the game calls nothing per frame. When the script ends the game exits.
    /// </summary>
    /// <param name="args">The process arguments.</param>
    /// <param name="game">The game the script drives.</param>
    /// <param name="extraRoots">
    /// Elements searched by name after GumService's roots, for visuals added with
    /// <c>AddToManagers</c> instead of <c>AddToRoot</c>. Enumerated on each search, so a list filled later works.
    /// </param>
    public static GumAutomationHost? FromArgs(string[] args, Game game, IEnumerable<GraphicalUiElement>? extraRoots = null)
    {
        GumAutomationHost? host = FromArgs(args, game: null, extraRoots,
            hideBeforeShow: () => game.Window.Position = new Stride.Core.Mathematics.Int2(-32000, -32000),
            saveFrame: path => SaveSkiaFrame(game.Window.ClientBounds.Width, game.Window.ClientBounds.Height, path),
            exit: game.Exit);
        if (host != null)
        {
            game.Script.AddTask(async () =>
            {
                while (!host.IsFinished)
                {
                    host.BeforeUpdate();
                    await game.Script.NextFrame();
                }
            });
        }
        return host;
    }
}

public sealed partial class ScriptedKeyboard
{
    /// <inheritdoc/>
    protected override bool IsDeviceKeyPressed(StrideKeys key) =>
        _heldThisFrame.Any(held => TryGetDeviceKey(held, out StrideKeys device) && device == key);
}
