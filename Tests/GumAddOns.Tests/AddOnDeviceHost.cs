using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

// The packages' module initializers and the tests share process-wide state (GumServiceEvents, the font creator, the
// shape renderer, the expression evaluator), so no two tests run at once.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace GumAddOns.Tests;

/// <summary>A real MonoGame DesktopGL device with the HiDef profile Gum.Shapes needs, from a Game that ran one frame.</summary>
internal sealed class AddOnDeviceHost : IDisposable
{
    private readonly HostGame _game;

    public AddOnDeviceHost()
    {
        _game = new HostGame();
        _game.RunOneFrame();
    }

    public GraphicsDevice GraphicsDevice => _game.GraphicsDevice;

    public void Dispose() => _game.Dispose();

    private sealed class HostGame : Game
    {
        public HostGame()
        {
            new GraphicsDeviceManager(this) { GraphicsProfile = GraphicsProfile.HiDef };
        }
    }
}
