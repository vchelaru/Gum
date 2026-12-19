#pragma warning disable CS0618
using Gum;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using MonoGameGum.GueDeriving;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using System;
using System.IO;
using System.Linq;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// #8984: a game resolves design token rows (<c>Width = {Brand:spacing.md}</c>) from the token files the .gumx lists,
/// keeps the value baked into the save when a file cannot be read, and re-applies a token edit on hot reload.
/// </summary>
public class RuntimeDesignTokenTests : BaseTestClass
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "Gum8984_" + Guid.NewGuid().ToString("N"));
    private DateTime _now = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private string _tokenPath = "Tokens/Brand.tokens.json";
    private GumHotReloadManager? _manager;

    private string Gumx => Path.Combine(_directory, "Project", "Project.gumx");
    private string TokenFile => Path.GetFullPath(Path.Combine(_directory, "Project", _tokenPath));

    public RuntimeDesignTokenTests()
    {
        Directory.CreateDirectory(Path.Combine(_directory, "Project"));
    }

    public override void Dispose()
    {
        _manager?.Stop();
        RuntimeDesignTokens.Uninstall();
        ObjectFinder.Self.GumProjectSave = null;
        try { Directory.Delete(_directory, true); } catch { }
        base.Dispose();
    }

    // colors.level's blue channel is the same number, so a test can tell which edit a color run came from.
    private static string TokenJson(int pixels) =>
        "{ \"spacing\": { \"md\": { \"$type\": \"dimension\", \"$value\": { \"value\": " + pixels + ", \"unit\": \"px\" } } }, " +
        "\"colors\": { \"level\": { \"$type\": \"color\", \"$value\": \"#0000" + pixels.ToString("X2") + "\" } } }";

    private void WriteProject(float bakedWidth, string? labelText = null)
    {
        StandardElementsManager.Self.Initialize();
        GumProjectSave project = new GumProjectSave { Version = (int)GumProjectSave.GumxVersions.DesignTokens };
        foreach (string standard in new[] { "Container", "ColoredRectangle", "Text" })
        {
            StandardElementSave standardElement = new StandardElementSave { Name = standard };
            standardElement.States.Add(StandardElementsManager.Self.GetDefaultStateFor(standard)!.Clone());
            standardElement.DefaultState!.ParentContainer = standardElement;
            project.StandardElements.Add(standardElement);
            project.StandardElementReferences.Add(new ElementReference { Name = standard, ElementType = ElementType.Standard });
        }
        project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Brand", Path = _tokenPath });

        ScreenSave screen = new ScreenSave { Name = "MainScreen" };
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
        screen.Instances.Add(new InstanceSave { Name = "Box", BaseType = "ColoredRectangle", ParentContainer = screen });
        screen.DefaultState!.Variables.Add(new VariableSave { Name = "Box.Width", Type = "float", Value = bakedWidth, SetsValue = true });
        VariableListSave<string> rows = new VariableListSave<string> { Name = "Box.VariableReferences", Type = "string" };
        rows.Value.Add("Width = {Brand:spacing.md}");
        screen.DefaultState!.VariableLists.Add(rows);
        if (labelText != null)
        {
            screen.Instances.Add(new InstanceSave { Name = "Label", BaseType = "Text", ParentContainer = screen });
            screen.DefaultState!.Variables.Add(new VariableSave { Name = "Label.Text", Type = "string", Value = labelText, SetsValue = true });
        }
        project.Screens.Add(screen);
        project.ScreenReferences.Add(new ElementReference { Name = screen.Name, ElementType = ElementType.Screen });

        project.Save(Gumx, saveElements: true);
    }

    // What GumService does when it loads a project from a file.
    private GraphicalUiElement LoadAndBuild()
    {
        GumProjectSave loaded = GumProjectSave.Load(Gumx);
        ObjectFinder.Self.GumProjectSave = loaded;
        RuntimeDesignTokens.Install(Path.GetDirectoryName(Gumx));
        loaded.Initialize();
        loaded.ApplyAllVariableReferencesBeforeFirstBuild();
        ElementSaveExtensions.RegisterGueInstantiation("ColoredRectangle", () => new ColoredRectangleRuntime());
        ElementSaveExtensions.RegisterGueInstantiation("Container", () => new ContainerRuntime());
        ElementSaveExtensions.RegisterGueInstantiation("Text", () => new TextRuntime());
        return loaded.Screens.Single().ToGraphicalUiElement(SystemManagers.Default, addToManagers: false);
    }

    [Fact]
    public void Load_TokenRow_ResolvesFromTheTokenFile()
    {
        WriteProject(bakedWidth: 33);
        Directory.CreateDirectory(Path.GetDirectoryName(TokenFile)!);
        File.WriteAllText(TokenFile, TokenJson(24));

        GraphicalUiElement screen = LoadAndBuild();

        screen.GetGraphicalUiElementByName("Box")!.Width.ShouldBe(24f);
    }

    [Fact]
    public void Install_TokenFiles_GivesTypedLookupUntilUninstalled()
    {
        WriteProject(bakedWidth: 33);
        Directory.CreateDirectory(Path.GetDirectoryName(TokenFile)!);
        File.WriteAllText(TokenFile, TokenJson(24));
        LoadAndBuild();

        DesignTokenFileSet files = (DesignTokenFileSet)DesignTokenValues.CustomGetCurrent!()!;
        files.TryGetNumber("{Brand:spacing.md}", out float pixels, out _).ShouldBeTrue();
        pixels.ShouldBe(24f);

        RuntimeDesignTokens.Uninstall();
        DesignTokenValues.CustomGetCurrent.ShouldBeNull();
    }

    [Fact]
    public void Install_AnotherResolverSet_KeepsItsLookup()
    {
        DesignTokenResolveHandler toolResolver = (string rightSide, out string resolved, out DesignTokenFailure? failure) =>
        {
            resolved = rightSide;
            failure = null;
            return false;
        };
        Func<IDesignTokenValues?> toolFiles = () => null;
        ElementSaveExtensions.CustomResolveDesignTokens = toolResolver;
        DesignTokenValues.CustomGetCurrent = toolFiles;
        try
        {
            RuntimeDesignTokens.Install();

            DesignTokenValues.CustomGetCurrent.ShouldBe(toolFiles);
        }
        finally
        {
            ElementSaveExtensions.CustomResolveDesignTokens = null;
            DesignTokenValues.CustomGetCurrent = null;
        }
    }

    [Fact]
    public void Load_TokenFileMissing_KeepsTheBakedValue()
    {
        WriteProject(bakedWidth: 33);

        GraphicalUiElement screen = LoadAndBuild();

        screen.GetGraphicalUiElementByName("Box")!.Width.ShouldBe(33f);
    }

    [Fact]
    public void Load_TokenFileUnreadable_KeepsTheBakedValue()
    {
        WriteProject(bakedWidth: 33);
        Directory.CreateDirectory(Path.GetDirectoryName(TokenFile)!);
        File.WriteAllText(TokenFile, "{ not json");

        GraphicalUiElement screen = LoadAndBuild();

        screen.GetGraphicalUiElementByName("Box")!.Width.ShouldBe(33f);
    }

    [Fact]
    public void HotReload_TokenFileEditedTwice_AppliesEachValue()
    {
        WriteProject(bakedWidth: 33);
        Directory.CreateDirectory(Path.GetDirectoryName(TokenFile)!);
        File.WriteAllText(TokenFile, TokenJson(24));
        GraphicalUiElement screen = LoadAndBuild();
        GumHotReloadManager manager = new GumHotReloadManager(
            Gum.GumService.ApplyProjectTextureFilter,
            GumAnimationLoader.LoadAnimationsFromProvider,
            _ => { },
            () => _now);
        manager.Start(Gumx);
        manager.Stop();

        EditTokenFile(manager, screen, 33);
        screen.GetGraphicalUiElementByName("Box")!.Width.ShouldBe(33f);

        // The first edit gave the baked value, so the second reload finds every element as the first pass left it;
        // the token edit alone must make it apply the rows again.
        EditTokenFile(manager, screen, 50);
        screen.GetGraphicalUiElementByName("Box")!.Width.ShouldBe(50f);
    }

    [Fact]
    public void HotReload_TokenFileEdited_ReparsesBbCodeThatUsesAToken()
    {
        // The Text variable is the same string before and after, so only a re-parse picks up the new color (#6672).
        WriteProject(bakedWidth: 33, labelText: "[Color={Brand:colors.level}]a[/Color]");
        Directory.CreateDirectory(Path.GetDirectoryName(TokenFile)!);
        File.WriteAllText(TokenFile, TokenJson(24));
        GraphicalUiElement screen = LoadAndBuild();
        GumHotReloadManager manager = new GumHotReloadManager(
            Gum.GumService.ApplyProjectTextureFilter,
            GumAnimationLoader.LoadAnimationsFromProvider,
            _ => { },
            () => _now)
        {
            // As GumService.EnableHotReload wires it.
            ReparseTextMarkup = CustomSetPropertyOnRenderable.ReparseTextMarkup
        };
        manager.Start(Gumx);
        manager.Stop();
        Text label = (Text)screen.GetGraphicalUiElementByName("Label")!.RenderableComponent!;
        ColorRunBlue(label).ShouldBe(24);

        EditTokenFile(manager, screen, 50);

        ColorRunBlue(label).ShouldBe(50);
    }

    private static int ColorRunBlue(Text text) =>
        ((System.Drawing.Color)text.InlineVariables.Single(run => run.VariableName == "Color").Value!).B;

    [Fact]
    public void HotReload_TokenFileOutsideTheProjectFolder_ReappliesFromTheFileWatcher()
    {
        _tokenPath = "../Shared/Brand.tokens.json";
        WriteProject(bakedWidth: 33);
        Directory.CreateDirectory(Path.GetDirectoryName(TokenFile)!);
        File.WriteAllText(TokenFile, TokenJson(24));
        GraphicalUiElement screen = LoadAndBuild();
        // The real clock and the real watcher, as in a game: a fake clock would let a late watcher event restart the
        // debounce after the test advanced it.
        _manager = new GumHotReloadManager(
            Gum.GumService.ApplyProjectTextureFilter,
            GumAnimationLoader.LoadAnimationsFromProvider,
            _ => { },
            () => DateTime.UtcNow);
        _manager.Start(Gumx);

        File.WriteAllText(TokenFile, TokenJson(50));
        GraphicalUiElement box = screen.GetGraphicalUiElementByName("Box")!;
        System.Diagnostics.Stopwatch waited = System.Diagnostics.Stopwatch.StartNew();
        while (box.Width != 50f && waited.ElapsedMilliseconds < 5000)
        {
            System.Threading.Thread.Sleep(20);
            _manager.Update(new[] { screen });
        }

        box.Width.ShouldBe(50f);
    }

    private void EditTokenFile(GumHotReloadManager manager, GraphicalUiElement screen, int pixels)
    {
        File.WriteAllText(TokenFile, TokenJson(pixels));
        manager.NotifyFileChanged(TokenFile);
        _now = _now.AddMilliseconds(300);
        manager.Update(new[] { screen });
    }
}
