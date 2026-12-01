using Gum.Avalonia.Tests.EndToEnd;
using Gum.Avalonia.Tests.Harness;
using Gum.DataTypes;
using RenderingLibrary.Graphics;

namespace Gum.Avalonia.Tests.Screenshots;

/// <summary>
/// The origin X of a selected instance on the editor canvas at several canvas zooms, for a PR's
/// before/after images. Uses only API that main already has, so the same file renders the
/// "before" side.
/// </summary>
[Trait("Category", PrScreenshot.Category)]
public class OriginMarkerScreenshotTests
{
    [Fact]
    public void SelectedInstanceOriginAtCanvasZooms() => PrScreenshot.Run(() =>
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        using CanvasHarness canvas = new CanvasHarness();

        ComponentSave button = canvas.Project.AddComponent("Button");
        InstanceSave box = canvas.AddInstance(button, "Box", "Rectangle", x: 300, y: 300, width: 100, height: 100);
        button.DefaultState!.SetValue("Box.XOrigin", HorizontalAlignment.Center, "HorizontalAlignment");
        button.DefaultState!.SetValue("Box.YOrigin", VerticalAlignment.Center, "VerticalAlignment");
        canvas.Wireframe.RefreshAll(forceLayout: true);
        canvas.Tree.Click(canvas.Tree.NodeFor(box));
        try
        {
            foreach (int percentZoom in new[] { 100, 400, 50 })
            {
                canvas.Editor.PercentZoom = percentZoom;
                canvas.CenterCameraOn(300, 300);
                canvas.Frame();
                string path = PrScreenshot.SaveWindow(canvas.Input.Window, $"origin-x-canvas-zoom-{percentZoom}");
                // Where the X is, for cropping the PNG to it.
                global::Avalonia.Point center = canvas.WindowPointOf(300, 300);
                File.WriteAllText(Path.ChangeExtension(path, ".center.txt"), $"{(int)center.X} {(int)center.Y}");
            }
        }
        finally
        {
            canvas.ResetCamera();
            canvas.Frame();
        }
    });
}
