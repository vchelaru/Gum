using Gum.DataTypes;
using Gum.GueDeriving;
using RenderingLibrary;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// ScreenPixel width and height are divided by the camera zoom, so they stay the same size on screen,
/// whether or not the visual has managers (issue #9409).
/// </summary>
public class ScreenPixelLayoutTests : BaseTestClass
{
    [Theory]
    [InlineData(2f, false, 20f)]
    [InlineData(2f, true, 20f)]
    [InlineData(1f, false, 40f)]
    public void ScreenPixelWidth_ShouldDivideByCameraZoom(float zoom, bool isManaged, float expectedWidth)
    {
        float zoomBefore = SystemManagers.Default.Renderer.Camera.Zoom;
        ContainerRuntime sut = new();
        try
        {
            SystemManagers.Default.Renderer.Camera.Zoom = zoom;
            if (isManaged)
            {
                sut.AddToRoot();
            }
            sut.Width = 40;
            sut.WidthUnits = DimensionUnitType.ScreenPixel;

            sut.UpdateLayout();

            sut.GetAbsoluteWidth().ShouldBe(expectedWidth);
        }
        finally
        {
            sut.RemoveFromRoot();
            SystemManagers.Default.Renderer.Camera.Zoom = zoomBefore;
        }
    }

    [Theory]
    [InlineData(2f, false, 20f)]
    [InlineData(2f, true, 20f)]
    [InlineData(1f, false, 40f)]
    public void ScreenPixelHeight_ShouldDivideByCameraZoom(float zoom, bool isManaged, float expectedHeight)
    {
        float zoomBefore = SystemManagers.Default.Renderer.Camera.Zoom;
        ContainerRuntime sut = new();
        try
        {
            SystemManagers.Default.Renderer.Camera.Zoom = zoom;
            if (isManaged)
            {
                sut.AddToRoot();
            }
            sut.Height = 40;
            sut.HeightUnits = DimensionUnitType.ScreenPixel;

            sut.UpdateLayout();

            sut.GetAbsoluteHeight().ShouldBe(expectedHeight);
        }
        finally
        {
            sut.RemoveFromRoot();
            SystemManagers.Default.Renderer.Camera.Zoom = zoomBefore;
        }
    }
}
