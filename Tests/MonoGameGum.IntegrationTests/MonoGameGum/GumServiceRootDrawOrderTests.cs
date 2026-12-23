using System;
using System.IO;
using System.Linq;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using MonoGameGum.IntegrationTests.MonoGameGum.Rendering;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using Xunit;
using XnaColor = Microsoft.Xna.Framework.Color;

namespace MonoGameGum.IntegrationTests.MonoGameGum;

// The enclosing MonoGameGum namespace holds an obsolete GumService shim; bind to the real type.
using GumService = global::Gum.GumService;

/// <summary>
/// Root draws under PopupRoot and PopupRoot under ModalRoot, whatever order their children were added in, so a
/// combo box drop-down covers everything on Root and a modal covers both.
/// </summary>
[Collection(SharedGame.CollectionName)]
public class GumServiceRootDrawOrderTests : BaseTestClass
{
    private static void AddSquare(InteractiveGue root, float x, XnaColor color)
    {
#pragma warning disable CS0618 // ColoredRectangleRuntime is obsolete; simplest opaque solid fill.
        root.Children.Add(new ColoredRectangleRuntime { X = x, Width = 30, Height = 30, Color = color });
#pragma warning restore CS0618
    }

    private static void RootsShouldDrawInOrder(SharedGameLease game)
    {
        GumService gum = GumService.Default;
        AddSquare(gum.ModalRoot, 20, XnaColor.Blue);
        AddSquare(gum.PopupRoot, 10, XnaColor.Lime);
        AddSquare(gum.Root, 0, XnaColor.Red);

        XnaColor[] pixels = ZoomedCapture.Draw(game.GraphicsDevice, zoom: 1, XnaColor.Black);

        XnaColor[] row = new[] { 5, 15, 25, 45, 55 }.Select(x => pixels[5 * ZoomedCapture.Width + x]).ToArray();
        row.ShouldBe(new[] { XnaColor.Red, XnaColor.Lime, XnaColor.Blue, XnaColor.Blue, XnaColor.Black });
        LayerShouldHoldTheRootsInOrder();
    }

    private static void LayerShouldHoldTheRootsInOrder()
    {
        GumService gum = GumService.Default;
        SystemManagers.Default.Renderer.MainLayer.Renderables.ShouldBe(new[]
        {
            (IRenderableIpso)gum.Root.RenderableComponent,
            (IRenderableIpso)gum.PopupRoot.RenderableComponent,
            (IRenderableIpso)gum.ModalRoot.RenderableComponent,
        });
    }

    [Fact]
    public void Draw_RootIsUnderPopupRootIsUnderModalRoot()
    {
        using GumServiceUnitTests.Game1 game = new();
        game.RunOneFrame();

        RootsShouldDrawInOrder(game);

        GumService.Default.EnableExpandToWindow();
        LayerShouldHoldTheRootsInOrder();
    }

    [Fact]
    public void Draw_AfterAProjectLoad_RootIsUnderPopupRootIsUnderModalRoot()
    {
        string folder = Path.Combine(Path.GetTempPath(), "RootDrawOrder_" + Path.GetRandomFileName());
        Directory.CreateDirectory(folder);
        try
        {
            GumProjectSave project = new GumProjectSave();
            StandardElementsManager.Self.Initialize();
            StandardElementsManager.Self.PopulateProjectWithDefaultStandards(project);
            string projectPath = Path.Combine(folder, "Project.gumx");
            project.Save(projectPath, saveElements: true);
            using GumServiceUnitTests.ProjectGame game = new(projectPath);
            game.RunOneFrame();

            RootsShouldDrawInOrder(game);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
