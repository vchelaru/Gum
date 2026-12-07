using Gum.GueDeriving;
using Gum.Wireframe;
using Microsoft.Xna.Framework;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

// Pins the textured connector sample in docs/code/standard-visuals/ninesliceruntime.md. UpdateConnector
// and the setup lines are copied from the page word for word, except the texture, which a test cannot load.
public class NineSliceConnectorSampleTests : BaseTestClass
{
    // Copied from the docs page.
    static void UpdateConnector(NineSliceRuntime connector, GraphicalUiElement from, GraphicalUiElement to)
    {
        float startX = from.AbsoluteLeft + from.AbsoluteWidth / 2;
        float startY = from.AbsoluteTop + from.AbsoluteHeight / 2;
        float endX = to.AbsoluteLeft + to.AbsoluteWidth / 2;
        float endY = to.AbsoluteTop + to.AbsoluteHeight / 2;
        float deltaX = endX - startX;
        float deltaY = endY - startY;

        // X and Y are relative to the connector's parent
        connector.X = startX - (connector.Parent?.AbsoluteLeft ?? 0);
        connector.Y = startY - (connector.Parent?.AbsoluteTop ?? 0);
        connector.Width = System.MathF.Sqrt(deltaX * deltaX + deltaY * deltaY);
        // Positive Rotation turns counterclockwise and Y points down, so the angle is negated
        connector.Rotation = -System.MathF.Atan2(deltaY, deltaX) * 180 / System.MathF.PI;
    }

    // Copied from the docs page, minus the SourceFileName line.
    static NineSliceRuntime CreateConnector()
    {
        var connector = new NineSliceRuntime();
        // Rotation turns the connector around its origin, so the origin goes at the start of the line
        connector.XOrigin = HorizontalAlignment.Left;
        connector.YOrigin = VerticalAlignment.Center;
        // The strip's thickness. Match the texture height so only the length stretches.
        connector.Height = 16;
        connector.AddToRoot();
        return connector;
    }

    static ContainerRuntime CreateBox(GraphicalUiElement parent, float x, float y)
    {
        ContainerRuntime box = new() { X = x, Y = y, Width = 40, Height = 30 };
        parent.Children.Add(box);
        return box;
    }

    static ContainerRuntime CreatePanel(float x, float y)
    {
        ContainerRuntime panel = new() { X = x, Y = y, Width = 300, Height = 300 };
        panel.AddToRoot();
        return panel;
    }

    // The far end is the origin plus the width, turned by the matrix Gum itself draws and hit-tests with.
    static void ShouldRunBetween(NineSliceRuntime connector, float startX, float startY, float endX, float endY)
    {
        connector.AbsoluteX.ShouldBe(startX, 0.01f);
        connector.AbsoluteY.ShouldBe(startY, 0.01f);
        Vector2 alongLength = Vector2.Transform(new Vector2(connector.AbsoluteWidth, 0), connector.GetAbsoluteRotationMatrix());
        (connector.AbsoluteX + alongLength.X).ShouldBe(endX, 0.01f);
        (connector.AbsoluteY + alongLength.Y).ShouldBe(endY, 0.01f);
    }

    [Theory]
    [InlineData(150, 0)]      // right
    [InlineData(-150, 0)]     // left
    [InlineData(0, 120)]      // straight down
    [InlineData(0, -120)]     // straight up
    [InlineData(100, 60)]     // shallow, down right
    [InlineData(20, 200)]     // steep, down right
    [InlineData(-30, -220)]   // steep, up left
    [InlineData(-170, 45)]    // shallow, down left
    [InlineData(130, -130)]   // 45 degrees, up right
    public void UpdateConnector_EndpointsInDifferentParents_ShouldRunFromCenterToCenter(float deltaX, float deltaY)
    {
        ContainerRuntime panelA = CreatePanel(200, 250);
        ContainerRuntime panelB = CreatePanel(220, 270);
        GraphicalUiElement a = CreateBox(panelA, 10, 15);
        // B's center sits at A's center plus the delta.
        GraphicalUiElement b = CreateBox(panelB, -10 + deltaX, -5 + deltaY);
        NineSliceRuntime connector = CreateConnector();

        UpdateConnector(connector, a, b);

        ShouldRunBetween(connector, 230, 280, 230 + deltaX, 280 + deltaY);
    }

    [Fact]
    public void UpdateConnector_ConnectorInOffsetParent_ShouldStillRunFromCenterToCenter()
    {
        GraphicalUiElement a = CreateBox(CreatePanel(0, 0), 100, 100);
        GraphicalUiElement b = CreateBox(CreatePanel(0, 0), 300, 20);
        NineSliceRuntime connector = CreateConnector();
        connector.RemoveFromRoot();
        ContainerRuntime linkLayer = CreatePanel(35, 70);
        linkLayer.Children.Add(connector);

        UpdateConnector(connector, a, b);

        ShouldRunBetween(connector, 120, 115, 320, 35);
    }

    [Fact]
    public void UpdateConnector_AfterEndpointMoves_ShouldFollowIt()
    {
        GraphicalUiElement a = CreateBox(CreatePanel(0, 0), 100, 100);
        GraphicalUiElement b = CreateBox(CreatePanel(0, 0), 300, 100);
        NineSliceRuntime connector = CreateConnector();
        UpdateConnector(connector, a, b);

        b.X = 50;
        b.Y = 400;
        UpdateConnector(connector, a, b);

        ShouldRunBetween(connector, 120, 115, 70, 415);
    }

    [Fact]
    public void Strip_TextureAsTallAsTheConnector_ShouldStretchOnlyTheMiddleAlongTheLength()
    {
        // A 48x18 strip texture drawn 18 tall: 16 pixel end caps, three 6 pixel rows.
        NineSlice strip = new() { Width = 200, Height = 18 };
        strip.SetSingleTexture(NineSliceSourceCutRenderTests.MakeTexture(48, 18));

        strip.RefreshSections();

        Sprite leftCap = strip.GetSection(NineSliceSections.Left);
        Sprite middle = strip.GetSection(NineSliceSections.Center);
        Sprite rightCap = strip.GetSection(NineSliceSections.Right);
        leftCap.Width.ShouldBe(16);
        rightCap.Width.ShouldBe(16);
        middle.Width.ShouldBe(200 - 16 - 16);
        // No row stretches across the thickness.
        middle.Height.ShouldBe(middle.SourceRectangle!.Value.Height);
        strip.GetSection(NineSliceSections.Top).Height.ShouldBe(strip.GetSection(NineSliceSections.Top).SourceRectangle!.Value.Height);
        strip.GetSection(NineSliceSections.Bottom).Height.ShouldBe(strip.GetSection(NineSliceSections.Bottom).SourceRectangle!.Value.Height);
    }
}
