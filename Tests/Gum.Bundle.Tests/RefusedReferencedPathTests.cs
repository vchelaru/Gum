using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Gum.DataTypes;
using Shouldly;

namespace Gum.Bundle.Tests;

/// <summary>
/// Packing a project and reading its loose files refuse a network or device path the project names,
/// reporting it as missing instead of opening it (#8909). The device-path spelling (<c>\\?\</c>) of a
/// file that exists is used so the test is red without the refusal and never touches the network.
/// </summary>
public class RefusedReferencedPathTests : IDisposable
{
    private readonly List<string> _tempDirectories = new List<string>();
    private static readonly byte[] EmptyContent = TestProjectBuilder.EmptyXmlBytes;

    [Fact]
    public void Walk_reports_a_sprite_texture_on_a_device_path_as_missing()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }
        string root = CreateProjectRoot(new[]
        {
            ("Components/Hero.gucx", EmptyContent),
            ("Art/hero.png", EmptyContent),
        });
        string devicePath = @"\\?\" + Path.Combine(root, "Art", "hero.png");
        ComponentSave component = TestProjectBuilder.BuildComponent("Hero");
        TestProjectBuilder.AddSpriteInstance(component, "Sprite", devicePath);
        GumProjectSave project = TestProjectBuilder.BuildProject(components: new[] { component });

        WalkResult result = new GumProjectDependencyWalker().Walk(project, root, GumBundleInclusion.Core | GumBundleInclusion.ExternalFiles);

        result.MissingFiles.Count.ShouldBe(1);
    }

    [Fact]
    public void Walk_reports_an_achx_frame_on_a_device_path_as_missing()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }
        string root = CreateProjectRoot(new[]
        {
            ("Components/Hero.gucx", EmptyContent),
            ("Art/run.png", EmptyContent),
        });
        string devicePath = @"\\?\" + Path.Combine(root, "Art", "run.png");
        string achx = "<AnimationChainArraySave><AnimationChain><Name>Run</Name>" +
            "<Frame><TextureName>" + devicePath + "</TextureName></Frame>" +
            "</AnimationChain></AnimationChainArraySave>";
        File.WriteAllText(Path.Combine(root, "Hero.achx"), achx);
        ComponentSave component = TestProjectBuilder.BuildComponent("Hero");
        TestProjectBuilder.AddSpriteInstance(component, "Sprite", "Hero.achx");
        GumProjectSave project = TestProjectBuilder.BuildProject(components: new[] { component });

        WalkResult result = new GumProjectDependencyWalker().Walk(project, root, GumBundleInclusion.Core | GumBundleInclusion.ExternalFiles);

        result.MissingFiles.Count.ShouldBe(1);
    }

    [Fact]
    public void Walk_reports_a_fnt_page_on_a_device_path_as_missing()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }
        string root = CreateProjectRoot(new[]
        {
            ("Components/Label.gucx", EmptyContent),
            ("Fonts/Pixel_0.png", EmptyContent),
        });
        string devicePath = @"\\?\" + Path.Combine(root, "Fonts", "Pixel_0.png");
        string fnt = "info face=\"Pixel\" size=12\ncommon lineHeight=12 base=10 pages=1\n" +
            "page id=0 file=\"" + devicePath + "\"\n";
        File.WriteAllText(Path.Combine(root, "Fonts", "Pixel.fnt"), fnt);
        ComponentSave component = TestProjectBuilder.BuildComponent("Label");
        TestProjectBuilder.AddTextInstanceWithCustomFont(component, "Text", "Fonts/Pixel.fnt");
        GumProjectSave project = TestProjectBuilder.BuildProject(components: new[] { component });

        WalkResult result = new GumProjectDependencyWalker().Walk(project, root, GumBundleInclusion.ExternalFiles);

        result.MissingFiles.Count.ShouldBe(1);
    }

    // The provider asks the stream hook before the disk, so a hook that is never asked shows the path
    // was refused before any read.
    [Fact]
    public void LooseFileProvider_refuses_a_network_path_before_reading_it()
    {
        string root = CreateProjectRoot(new[] { ("Art/hero.png", EmptyContent) });
        LooseFileGumFileProvider provider = new LooseFileGumFileProvider(root);
        List<string> hookRequests = new List<string>();
        Func<string, Stream>? previousHook = ToolsUtilities.FileManager.CustomGetStreamFromFile;
        ToolsUtilities.FileManager.CustomGetStreamFromFile = path =>
        {
            hookRequests.Add(path);
            return new MemoryStream(EmptyContent);
        };
        try
        {
            provider.Exists(@"\\gum-8909.invalid\share\x.png").ShouldBeFalse();
            Should.Throw<FileNotFoundException>(() => provider.OpenRead(@"\\gum-8909.invalid\share\x.png"));
            hookRequests.ShouldBeEmpty();
        }
        finally
        {
            ToolsUtilities.FileManager.CustomGetStreamFromFile = previousHook;
        }
    }

    private string CreateProjectRoot(IEnumerable<(string, byte[])> files)
    {
        List<(string, byte[])> withProjectFile = new List<(string, byte[])>(files)
        {
            (TestProjectBuilder.DefaultProjectName + "." + GumProjectSave.ProjectExtension, EmptyContent)
        };
        string dir = TestProjectBuilder.CreateTempProjectDirectory(withProjectFile);
        _tempDirectories.Add(dir);
        return dir;
    }

    public void Dispose()
    {
        foreach (string dir in _tempDirectories)
        {
            try
            {
                if (Directory.Exists(dir))
                {
                    Directory.Delete(dir, recursive: true);
                }
            }
            catch (IOException) { }
        }
    }
}
