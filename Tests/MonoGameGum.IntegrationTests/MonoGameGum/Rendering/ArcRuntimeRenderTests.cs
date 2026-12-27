using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Renderables;
using Gum.Wireframe;
using GumRuntime;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using System.Linq;
using Xunit;
using XnaColor = Microsoft.Xna.Framework.Color;

namespace MonoGameGum.IntegrationTests.MonoGameGum.Rendering;

/// <summary>
/// #9977: an Arc from code and one a project creates, with Gum.Shapes and without it. Without means the shape
/// renderer was not initialized, which is what an <see cref="ArcRuntime"/> decides by. Real GL.
/// </summary>
[Collection(SharedGame.CollectionName)]
public class ArcRuntimeRenderTests : BaseTestClass
{
    private const int CaptureSize = 120;

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Arc_DrawsAThickBandInItsBox(bool hasShapes, bool isFromProject)
    {
        using ShapeGameLease game = new ShapeGameLease();
        ShapeRenderer.Self.SetIsInitializedForTesting(hasShapes);
        try
        {
            GraphicalUiElement arc = isFromProject
                ? ElementSaveExtensions.CreateGueForElement(new StandardElementSave { Name = "Arc" })
                : new ArcRuntime();
            (arc.RenderableComponent is DefaultArcRenderable).ShouldBe(!hasShapes);
            arc.Width = 100;
            arc.Height = 100;
            arc.SetProperty("Thickness", 20f);
            arc.SetProperty("SweepAngle", 180f);
            arc.SetProperty("Red", 0);

            XnaColor[] pixels = Capture(game.GraphicsDevice, arc);

            // The top half of a ring from 0 to 100, seen down its middle column.
            pixels[(10 * CaptureSize) + 50].ShouldBe(XnaColor.Cyan, "in the band");
            pixels[(17 * CaptureSize) + 50].ShouldBe(XnaColor.Cyan, "thicker than the default 10");
            pixels[(25 * CaptureSize) + 50].ShouldBe(XnaColor.Black, "inside the ring");
            pixels[(90 * CaptureSize) + 50].ShouldBe(XnaColor.Black, "in the half that is not swept");
        }
        finally
        {
            ShapeRenderer.Self.SetIsInitializedForTesting(true);
        }
    }

    [Fact]
    public void Clone_WithShapes_DrawsItsOwnThickness()
    {
        using ShapeGameLease game = new ShapeGameLease();
        ArcRuntime original = new ArcRuntime { Thickness = 20, Color = XnaColor.Cyan };
        ArcRuntime clone = (ArcRuntime)original.Clone();
        clone.Thickness = 30;

        XnaColor[] clonePixels = Capture(game.GraphicsDevice, clone);
        XnaColor[] originalPixels = Capture(game.GraphicsDevice, original);

        original.RenderableComponent.ShouldNotBeOfType<DefaultArcRenderable>();
        // Column 60 crosses the top right quarter's band about 25 units from its outside edge.
        clonePixels[(25 * CaptureSize) + 60].ShouldBe(XnaColor.Cyan, "the clone's 30");
        originalPixels[(25 * CaptureSize) + 60].ShouldBe(XnaColor.Black, "the original's 20");
        originalPixels[(12 * CaptureSize) + 60].ShouldBe(XnaColor.Cyan, "the original's 20");
    }

#pragma warning disable CS0618 // projects' generated code casts to the obsolete type (#3380)
    [Fact]
    public void ProjectArc_IsTheObsoleteType()
    {
        using ShapeGameLease game = new ShapeGameLease();

        ElementSaveExtensions.CreateGueForElement(new StandardElementSave { Name = "Arc" })
            .ShouldBeOfType<global::MonoGameGum.GueDeriving.ArcRuntime>();
    }
#pragma warning restore CS0618

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ThicknessChange_IsSeenBeforeDraw(bool hasShapes)
    {
        using ShapeGameLease game = new ShapeGameLease();
        ShapeRenderer.Self.SetIsInitializedForTesting(hasShapes);
        try
        {
            ArcRuntime arc = new ArcRuntime();
            arc.AddToManagers(SystemManagers.Default, null);
            Renderer renderer = SystemManagers.Default.Renderer;
            renderer.Draw(SystemManagers.Default);
            ulong before = renderer.ComputeRedrawFingerprint();
            renderer.ComputeRedrawFingerprint().ShouldBe(before);

            arc.Thickness = 20;
            ulong thicker = renderer.ComputeRedrawFingerprint();
            arc.StrokeWidthUnits = DimensionUnitType.ScreenPixel;
            ulong otherUnits = renderer.ComputeRedrawFingerprint();

            arc.RemoveFromManagers();
            thicker.ShouldNotBe(before);
            otherUnits.ShouldNotBe(thicker);
        }
        finally
        {
            ShapeRenderer.Self.SetIsInitializedForTesting(true);
        }
    }

    private static XnaColor[] Capture(GraphicsDevice device, GraphicalUiElement element)
    {
        SystemManagers managers = SystemManagers.Default;
        element.AddToManagers(managers, null);
        element.UpdateLayout();
        using RenderTarget2D capture = new RenderTarget2D(device, CaptureSize, CaptureSize);
        device.SetRenderTarget(capture);
        device.Clear(XnaColor.Black);
        managers.Renderer.Draw(managers);
        device.SetRenderTarget(null);
        element.RemoveFromManagers();

        XnaColor[] pixels = new XnaColor[CaptureSize * CaptureSize];
        capture.GetData(pixels);
        return pixels;
    }
}
