using Gum;
using Gum.Forms.Controls;
using Gum.Input;
using Shouldly;
using SkiaHostTests;
using SkiaSharp;
using System.Numerics;

namespace BrutalGum.Tests;

/// <summary>
/// <see cref="Gum.Input.Cursor.PositionMapper"/> on a host whose device read is private (no subclass seam):
/// the mapper alone puts the host's cursor onto a Button.
/// </summary>
public class CursorPositionMapperBrutalTests : BaseTestClass
{
    private readonly FakeBrutalInput _host = new();
    private double _time = 100;

    public CursorPositionMapperBrutalTests()
    {
        GumService.Default.Uninitialize();
        InitializeOver(_host);
    }

    public override void Dispose()
    {
        base.Dispose();
        GumService.Default.Uninitialize();
        InitializeOver(TestAssemblyInitialize.Input);
        SkiaHostTestBase.CaptureRenderableBaseline();
        FrameworkElement.KeyboardsForUiControl.Clear();
    }

    private static void InitializeOver(IBrutalInput input)
    {
        SKSurface surface = SKSurface.Create(new SKImageInfo(SkiaHostTestFramework.CanvasWidth, SkiaHostTestFramework.CanvasHeight));
        GumService.Default.Initialize(surface.Canvas, input, SkiaHostTestFramework.CanvasWidth, SkiaHostTestFramework.CanvasHeight);
    }

    private void Frame() => GumService.Default.Update(_time += 1);

    private (Button button, int[] counts) AddButton()
    {
        Button button = new();
        button.AddToRoot();
        button.X = 10;
        button.Y = 10;
        button.Width = 100;
        button.Height = 40;
        int[] counts = new int[2];
        button.Visual.Push += (_, _) => counts[0]++;
        button.Click += (_, _) => counts[1]++;
        return (button, counts);
    }

    private void PressAndRelease()
    {
        Frame();
        _host.HeldButtons.Add(MouseButton.Left);
        Frame();
        _host.HeldButtons.Remove(MouseButton.Left);
        Frame();
    }

    [Fact]
    public void PositionMapper_MapsScreenPointOntoButton_ButtonGetsPushAndClick()
    {
        (_, int[] counts) = AddButton();
        // The host cursor is far from the button; the mapper puts it on the button's center.
        _host.CursorX = 600;
        _host.CursorY = 400;
        GumService.Default.Cursor.PositionMapper = _ => new Vector2(60, 30);

        PressAndRelease();

        counts[0].ShouldBe(1);
        counts[1].ShouldBe(1);
    }

    [Fact]
    public void PositionMapper_ReturnsNull_HoversAndClicksNothing()
    {
        (_, int[] counts) = AddButton();
        _host.CursorX = 60;
        _host.CursorY = 30;
        GumService.Default.Cursor.PositionMapper = _ => null;

        PressAndRelease();

        counts[0].ShouldBe(0);
        counts[1].ShouldBe(0);
        GumService.Default.Cursor.VisualOver.ShouldBeNull();
    }
}
