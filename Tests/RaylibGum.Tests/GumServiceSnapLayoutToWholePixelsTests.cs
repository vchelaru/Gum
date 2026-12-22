using Gum.DataTypes;
using Gum.GueDeriving;
using Shouldly;
using System;
using System.IO;
using Xunit;

namespace RaylibGum.Tests;

/// <summary>The project's whole-pixel layout setting is applied when raylib loads the project (#9455).</summary>
public class GumServiceSnapLayoutToWholePixelsTests
{
    [Fact]
    public void Initialize_WithTheSettingOn_ShouldSnapTheRoot()
    {
        string directory = Path.Combine(Path.GetTempPath(), "RaylibSnapLayout_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string gumxPath = Path.Combine(directory, "Project.gumx");
        GumProjectSave project = new GumProjectSave { SnapLayoutToWholePixels = true };
        project.Save(gumxPath, saveElements: false);
        Gum.GumService.Default.Uninitialize();

        try
        {
            Gum.GumService.Default.Initialize(gumxPath);
            ContainerRuntime child = new ContainerRuntime { X = 10.4f, Width = 20 };
            Gum.GumService.Default.Root.Children.Add(child);

            child.AbsoluteLeft.ShouldBe(10f);
        }
        finally
        {
            Gum.GumService.Default.Uninitialize();
            TestAssemblyInitialize.ApplyDefaultTestState();
            try { Directory.Delete(directory, recursive: true); } catch { /* best effort */ }
        }
    }
}
