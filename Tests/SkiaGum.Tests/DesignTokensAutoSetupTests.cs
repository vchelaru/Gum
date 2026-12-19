using System;
using System.IO;
using System.Linq;
using Gum;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary;
using Shouldly;
using SkiaSharp;

namespace SkiaGum.Tests;

/// <summary>
/// Gum.DesignTokens sets itself up on Skia with no call in game code (#9372): the Skia GumService raises the
/// ProjectLoading and Uninitializing hooks. This project imports no package targets, so a test registers the package the
/// way its module initializer does and unregisters it after.
/// </summary>
public class DesignTokensAutoSetupTests : BaseTestClass
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "SkiaTokens9372_" + Path.GetRandomFileName());

    private string Gumx => Path.Combine(_directory, "Proj.gumx");

    public DesignTokensAutoSetupTests()
    {
        Directory.CreateDirectory(Path.Combine(_directory, "Tokens"));
        WriteProject();
    }

    public override void Dispose()
    {
        if (GumService.Default.IsInitialized)
        {
            GumService.Default.Uninitialize();
        }
        RuntimeDesignTokens.UnregisterForTests();
        RuntimeDesignTokens.Uninstall();
        try { Directory.Delete(_directory, recursive: true); } catch { /* best-effort */ }
        base.Dispose();
    }

    [Fact]
    public void Initialize_AfterRegister_ResolvesTokenRows_AndUninitializeRemovesTheResolver()
    {
        RuntimeDesignTokens.Register();
        using SKSurface surface = SKSurface.Create(new SKImageInfo(200, 100));

        GumService.Default.Initialize(surface.Canvas, 200, 100, Gumx);
        ScreenSave screen = Gum.Managers.ObjectFinder.Self.GumProjectSave!.Screens.Single();
        float width = screen.ToGraphicalUiElement(SystemManagers.Default, addToManagers: false).GetGraphicalUiElementByName("Box")!.Width;
        GumService.Default.Uninitialize();

        width.ShouldBe(24f);
        ElementSaveExtensions.CustomResolveDesignTokens.ShouldBeNull();
    }

    [Fact]
    public void Initialize_TokenProject_WithoutThePackage_ThrowsNamingThePackage()
    {
        using SKSurface surface = SKSurface.Create(new SKImageInfo(200, 100));

        InvalidOperationException exception = Should.Throw<InvalidOperationException>(
            () => GumService.Default.Initialize(surface.Canvas, 200, 100, Gumx));

        exception.Message.ShouldContain("<PackageReference Include=\"Gum.DesignTokens\"");
    }

    private void WriteProject()
    {
        GumProjectSave project = new GumProjectSave { Version = (int)GumProjectSave.GumxVersions.DesignTokens };
        StandardElementSave container = new StandardElementSave { Name = "Container" };
        container.States.Add(new StateSave { Name = "Default", ParentContainer = container });
        project.StandardElements.Add(container);
        project.StandardElementReferences.Add(new ElementReference { Name = "Container", ElementType = ElementType.Standard });
        project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Brand", Path = "Tokens/Brand.tokens.json" });

        ScreenSave screen = new ScreenSave { Name = "TestScreen" };
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
        screen.Instances.Add(new InstanceSave { Name = "Box", BaseType = "Container", ParentContainer = screen });
        screen.DefaultState!.Variables.Add(new VariableSave { Name = "Box.Width", Type = "float", Value = 33f, SetsValue = true });
        VariableListSave<string> rows = new VariableListSave<string> { Type = "string", Name = "Box.VariableReferences" };
        rows.Value.Add("Width = {Brand:spacing.md}");
        screen.DefaultState.VariableLists.Add(rows);
        project.Screens.Add(screen);
        project.ScreenReferences.Add(new ElementReference { Name = screen.Name, ElementType = ElementType.Screen });

        project.Save(Gumx, saveElements: true);
        File.WriteAllText(Path.Combine(_directory, "Tokens", "Brand.tokens.json"),
            "{ \"spacing\": { \"md\": { \"$type\": \"dimension\", \"$value\": { \"value\": 24, \"unit\": \"px\" } } } }");
    }
}
