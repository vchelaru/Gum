using RenderingLibrary.Graphics;
using System;
using System.Collections.Generic;

namespace MonoGameGum.Tests.RenderingLibraries;

/// <summary>
/// Records what a draw submits to the SpriteBatch through <see cref="SpriteRenderer.DrawCommandObserver"/>, so a
/// rendering change can be shown to submit exactly what it did before: same texture, position, destination, source
/// rectangle, color, rotation, origin, scale, effects and depth, in the same order.
/// </summary>
internal static class SpriteSubmissions
{
    /// <summary>The fields each recorded command holds, for test output.</summary>
    public const string CoveredFields =
        "texture identity, position, destination rectangle, source rectangle, color, rotation, origin, scale, effects, depth; in submission order";

    /// <summary>Runs <paramref name="draw"/> with <paramref name="spriteRenderer"/> recording, and returns what it submitted.</summary>
    public static List<SpriteDrawCommand> Record(SpriteRenderer spriteRenderer, Action draw)
    {
        List<SpriteDrawCommand> commands = new();
        Action<SpriteDrawCommand>? previous = spriteRenderer.DrawCommandObserver;
        spriteRenderer.DrawCommandObserver = commands.Add;
        try
        {
            draw();
        }
        finally
        {
            spriteRenderer.DrawCommandObserver = previous;
        }
        return commands;
    }

    /// <summary>
    /// The number of runs of consecutive commands on the same texture. A SpriteBatch in deferred mode starts a new
    /// batch at each texture change, so this is the batch count the commands cost.
    /// </summary>
    public static int TextureRuns(IReadOnlyList<SpriteDrawCommand> commands)
    {
        int runs = 0;
        for (int i = 0; i < commands.Count; i++)
        {
            if (i == 0 || !ReferenceEquals(commands[i].Texture, commands[i - 1].Texture))
            {
                runs++;
            }
        }
        return runs;
    }
}
