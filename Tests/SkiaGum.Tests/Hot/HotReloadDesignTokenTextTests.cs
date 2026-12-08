using System;
using System.IO;
using System.Linq;
using Gum;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary.Content;
using Shouldly;
using SkiaSharp;
using Xunit;

namespace SkiaGum.Tests.Hot;

/// <summary>
/// #6672: a token file edit reaches Skia text whose BBCode tag reads a token, although the Text variable is the
/// same string before and after (MonoGameGum.Tests RuntimeDesignTokenTests covers the shared renderer).
/// </summary>
public class HotReloadDesignTokenTextTests : BaseTestClass
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "SkiaHotReloadTokenText_" + Path.GetRandomFileName());

    private string TokenFile => Path.Combine(_directory, "Brand.tokens.json");

    public override void Dispose()
    {
        RuntimeDesignTokens.Uninstall();
        ObjectFinder.Self.GumProjectSave = null;
        try { Directory.Delete(_directory, recursive: true); } catch (IOException) { }
        base.Dispose();
    }

    private void WriteTokens(string color) => File.WriteAllText(TokenFile,
        "{ \"colors\": { \"level\": { \"$type\": \"color\", \"$value\": \"" + color + "\" } } }");

    private string SaveProject()
    {
        GumProjectSave project = new GumProjectSave { Version = (int)GumProjectSave.GumxVersions.DesignTokens };
        StandardElementSave text = new StandardElementSave { Name = "Text" };
        text.States.Add(new StateSave { Name = "Default" });
        text.DefaultState!.ParentContainer = text;
        project.StandardElements.Add(text);
        project.StandardElementReferences.Add(new ElementReference { Name = "Text", ElementType = ElementType.Standard });
        project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Brand", Path = "Brand.tokens.json" });

        ScreenSave screen = new ScreenSave { Name = "MainScreen" };
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
        screen.Instances.Add(new InstanceSave { Name = "Label", BaseType = "Text", ParentContainer = screen });
        // A system family: the standard default font is a file this test's folder does not have.
        screen.DefaultState!.Variables.Add(new VariableSave { Name = "Label.Font", Type = "string", Value = "Arial", SetsValue = true });
        screen.DefaultState!.Variables.Add(new VariableSave
        {
            Name = "Label.Text", Type = "string", Value = "a[Color={Brand:colors.level}]b[/Color]", SetsValue = true
        });
        project.Screens.Add(screen);
        project.ScreenReferences.Add(new ElementReference { Name = screen.Name, ElementType = ElementType.Screen });

        string gumx = Path.Combine(_directory, "Proj.gumx");
        project.Save(gumx, saveElements: true);
        return gumx;
    }

    private static SKColor ColorOfB(Text text) => text.GetStyledRuns().Single(run => run.Text == "b").Style.TextColor;

    [Fact]
    public void PerformReload_TokenFileEdited_ReparsesBbCodeThatUsesAToken()
    {
        Directory.CreateDirectory(_directory);
        string gumx = SaveProject();
        WriteTokens("#336699");
        GumProjectSave loaded = GumProjectSave.Load(gumx);
        ObjectFinder.Self.GumProjectSave = loaded;
        RuntimeDesignTokens.Install(_directory);
        loaded.Initialize();
        GraphicalUiElement screen = loaded.Screens.Single().ToGraphicalUiElement(RenderingLibrary.SystemManagers.Default, addToManagers: false);
        Text label = (Text)screen.GetGraphicalUiElementByName("Label")!.RenderableComponent!;
        ColorOfB(label).ShouldBe(new SKColor(0x33, 0x66, 0x99, 255));
        GumHotReloadManager manager = new GumHotReloadManager(
            applyProjectTextureFilter: _ => { },
            loadAnimationsFromProvider: GumAnimationLoader.LoadAnimationsFromProvider,
            disposeCachedAsset: path => LoaderManager.Self.Dispose(path))
        {
            // As GumServiceSkiaBase.StartHotReload wires it.
            ReparseTextMarkup = CustomSetPropertyOnRenderable.ReparseTextMarkup
        };
        manager.Start(gumx);
        manager.Stop();

        WriteTokens("#112233");
        manager.PerformReload(new[] { screen }, new[] { TokenFile });

        ColorOfB(label).ShouldBe(new SKColor(0x11, 0x22, 0x33, 255));
    }
}
