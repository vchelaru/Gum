using Gum.DataTypes;
using Gum.GueDeriving;
using Shouldly;
using System;
using System.IO;
using Xunit;

namespace RaylibGum.Tests;

/// <summary>The project's font oversampling setting is applied when raylib loads the project (#9456).</summary>
public class GumServiceUseFontOversamplingTests
{
    [Fact]
    public void Initialize_WithTheSettingOn_ShouldTurnOversamplingOn()
    {
        string directory = Path.Combine(Path.GetTempPath(), "RaylibOversampling_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string gumxPath = Path.Combine(directory, "Project.gumx");
        GumProjectSave project = new GumProjectSave { UseFontOversampling = true, FontGenerator = FontGeneratorType.KernSmith };
        project.Save(gumxPath, saveElements: false);
        Gum.GumService.Default.Uninitialize();
        // Other tests set it from code, which wins over the project.
        TextRuntime.UseFontOversamplingFromCode = null;

        try
        {
            Gum.GumService.Default.Initialize(gumxPath);

            TextRuntime.UseFontOversampling.ShouldBeTrue();
        }
        finally
        {
            Gum.GumService.Default.Uninitialize();
            TestAssemblyInitialize.ApplyDefaultTestState();
            try { Directory.Delete(directory, recursive: true); } catch { /* best effort */ }
        }
    }
}
