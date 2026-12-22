using Gum;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Wireframe;
using Shouldly;
using SkiaSharp;
using System;
using System.IO;

namespace SkiaGum.Tests;

/// <summary>The project's whole-pixel layout setting on Skia (#9455), on load and on hot reload.</summary>
public class GumServiceSnapLayoutToWholePixelsTests : BaseTestClass
{
    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), "SkiaSnapLayout_" + Guid.NewGuid().ToString("N"));
    private readonly SKSurface _surface = SKSurface.Create(new SKImageInfo(100, 100));

    public GumServiceSnapLayoutToWholePixelsTests()
    {
        Directory.CreateDirectory(_directory);
    }

    public override void Dispose()
    {
        _surface.Dispose();
        try { Directory.Delete(_directory, recursive: true); } catch { /* best-effort */ }
        base.Dispose();
    }

    private string SaveProject(bool snap)
    {
        string gumxPath = Path.Combine(_directory, "Project.gumx");
        GumProjectSave project = new GumProjectSave { SnapLayoutToWholePixels = snap };
        project.Save(gumxPath, saveElements: false);
        return gumxPath;
    }

    private static ContainerRuntime AddFractionalChild(InteractiveGue root)
    {
        ContainerRuntime child = new ContainerRuntime { X = 10.4f, Width = 20 };
        root.Children.Add(child);
        return child;
    }

    [Theory]
    [InlineData(true, 10f)]
    [InlineData(false, 10.4f)]
    public void Initialize_ShouldApplyTheProjectSettingToEveryRoot(bool snap, float expectedLeft)
    {
        GumService.Default.Initialize(_surface.Canvas, 100, 100, SaveProject(snap));

        foreach (InteractiveGue root in new[] { GumService.Default.Root, GumService.Default.PopupRoot, GumService.Default.ModalRoot })
        {
            AddFractionalChild(root).AbsoluteLeft.ShouldBe(expectedLeft, root.Name);
        }
    }

    [Fact]
    public void HotReload_TurningTheSettingOnAndOff_ShouldRelayOutTheRunningTree()
    {
        string gumxPath = SaveProject(snap: false);
        GumService.Default.Initialize(_surface.Canvas, 100, 100, gumxPath);
        ContainerRuntime child = AddFractionalChild(GumService.Default.Root);
        GumService.Default.StartHotReload(gumxPath);
        GumHotReloadManager manager = (GumHotReloadManager)GumService.Default._hotReloadManager!;
        manager.Stop();

        SaveProject(snap: true);
        manager.PerformReload(new GraphicalUiElement[] { GumService.Default.Root });
        child.AbsoluteLeft.ShouldBe(10f);

        SaveProject(snap: false);
        manager.PerformReload(new GraphicalUiElement[] { GumService.Default.Root });
        child.AbsoluteLeft.ShouldBe(10.4f);
    }
}
