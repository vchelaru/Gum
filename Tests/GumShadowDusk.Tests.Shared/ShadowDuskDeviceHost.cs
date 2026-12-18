using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Xunit;
#if WINDOWSDX
using System.Windows.Forms;
#endif

// The tests share the process-wide shader resolver and ShadowDusk's registration, so no two run at once.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace GumShadowDusk.Tests;

/// <summary>A graphics device with nothing visible: a hidden window on the DirectX projects, a Game on GL.</summary>
internal sealed class ShadowDuskDeviceHost : IDisposable
{
    public const int Size = 128;

#if WINDOWSDX
    private readonly Form _form;

    private ShadowDuskDeviceHost(Form form, GraphicsDevice graphicsDevice)
    {
        _form = form;
        GraphicsDevice = graphicsDevice;
    }
#else
    private readonly Game _game;

    private ShadowDuskDeviceHost(Game game)
    {
        _game = game;
        GraphicsDevice = game.GraphicsDevice;
    }
#endif

    public GraphicsDevice GraphicsDevice { get; }

    public static ShadowDuskDeviceHost CreateOrSkip()
    {
#if WINDOWSDX
        Assert.SkipUnless(OperatingSystem.IsWindows(), "DirectX needs Windows.");

        // Touching Handle creates the window without showing it.
        Form form = new Form { Width = Size, Height = Size };
        IntPtr handle = form.Handle;
        PresentationParameters parameters = new PresentationParameters
        {
            BackBufferWidth = Size,
            BackBufferHeight = Size,
            BackBufferFormat = SurfaceFormat.Color,
            DepthStencilFormat = DepthFormat.None,
            DeviceWindowHandle = handle,
            IsFullScreen = false,
        };

        try
        {
            return new ShadowDuskDeviceHost(form, new GraphicsDevice(GraphicsAdapter.DefaultAdapter, GraphicsProfile.HiDef, parameters));
        }
        catch (Exception exception) when (exception is NoSuitableGraphicsDeviceException
            or DllNotFoundException or PlatformNotSupportedException)
        {
            // A machine with no usable DirectX 11 adapter or native library (some CI runners): only these exceptions skip,
            // so a real failure on a machine that has an adapter still fails.
            form.Dispose();
            Assert.Skip("No DirectX 11 graphics device on this machine: " + exception.Message);
            throw;
        }
#else
        HostGame game = new HostGame();
        game.RunOneFrame();
        return new ShadowDuskDeviceHost(game);
#endif
    }

    public void Dispose()
    {
#if WINDOWSDX
        GraphicsDevice.Dispose();
        _form.Dispose();
#else
        _game.Dispose();
#endif
    }

#if !WINDOWSDX
    private sealed class HostGame : Game
    {
        public HostGame()
        {
            new GraphicsDeviceManager(this) { GraphicsProfile = GraphicsProfile.HiDef };
        }
    }
#endif
}
