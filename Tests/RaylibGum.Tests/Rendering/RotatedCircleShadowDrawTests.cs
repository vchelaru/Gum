using Gum.GueDeriving;
using Raylib_cs;
using RaylibGum.Tests.Helpers;
using Shouldly;

namespace RaylibGum.Tests.Rendering;

/// <summary>
/// The dropshadow offset of a rotated raylib CircleRuntime turns with the circle, as on Skia (#9953).
/// </summary>
public class RotatedCircleShadowDrawTests : BaseTestClass
{
    private static readonly Color Backdrop = new((byte)30, (byte)30, (byte)30, (byte)255);

    [Theory]
    [InlineData(0, 90, 0)]
    [InlineData(0, 30, 60)]
    [InlineData(6, 90, 0)]
    [InlineData(6, 30, 60)]
    public void Draw_CircleTurned90Degrees_DrawsItsShadowAboveIt(float blur, float rotation, float parentRotation)
    {
        PixelGrid pixels = Draw(isFilled: true, blur, rotation, parentRotation);

        // The circle covers 40 to 70 across and 60 to 90 down, so its shadow's middle is 40 above (55, 75).
        pixels.ShouldMatchPixel(55, 35, Color.Red);
        pixels.ShouldMatchPixel(95, 75, Backdrop);
    }

    [Theory]
    [InlineData(0, 90, 0)]
    [InlineData(0, 30, 60)]
    [InlineData(4, 90, 0)]
    [InlineData(4, 30, 60)]
    public void Draw_CircleOutlineTurned90Degrees_DrawsTheShadowOfItsOutlineAboveIt(float blur, float rotation, float parentRotation)
    {
        PixelGrid pixels = Draw(isFilled: false, blur, rotation, parentRotation);

        // The outline is 6 thick, so the middle of its shadow's top edge is at (55, 23). Unturned it is at (95, 63).
        int top = pixels[55, 23].R;
        top.ShouldBeGreaterThan(150);
        ((int)pixels[55, 35].R).ShouldBeLessThan(top / 2);
        pixels.ShouldMatchPixel(95, 63, Backdrop);
    }

    private static PixelGrid Draw(bool isFilled, float blur, float rotation, float parentRotation) =>
        RaylibPixelHarness.Render(120, 120, Backdrop, container =>
        {
            ContainerRuntime parent = new() { X = 40, Y = 90, Width = 0, Height = 0, Rotation = parentRotation };
            parent.AddChild(new CircleRuntime
            {
                Width = 30,
                Height = 30,
                Rotation = rotation,
                IsFilled = isFilled,
                FillColor = Color.Green,
                StrokeColor = Color.Green,
                StrokeWidth = isFilled ? 0 : 6,
                HasDropshadow = true,
                DropshadowColor = Color.Red,
                DropshadowBlur = blur,
                DropshadowOffsetX = 40,
                DropshadowOffsetY = 0,
            });
            container.AddChild(parent);
        });
}
