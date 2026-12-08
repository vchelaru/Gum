using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using Shouldly;
using System;
using System.Collections.Generic;
using System.IO;
using Gum.Bundle;
using ToolsUtilities;

namespace MonoGameGum.IntegrationTests.MonoGameGum;

/// <summary>
/// #8984: a game started on a .gumx that lists a design token file resolves token rows from that file, and
/// Uninitialize removes the resolver it installed.
/// </summary>
[Collection(SharedGame.CollectionName)]
public class GumServiceDesignTokenTests : BaseTestClass, IDisposable
{
    private string? _tempDirectory;

    public override void Dispose()
    {
        base.Dispose();
        if (_tempDirectory != null && Directory.Exists(_tempDirectory))
        {
            try
            {
                Directory.Delete(_tempDirectory, recursive: true);
            }
            catch
            {
                // Best effort - file handles may still be held during test teardown.
            }
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Initialize_TokenRow_ResolvesFromTheTokenFileAndUninitializeRemovesTheResolver(bool fromBundle)
    {
        _tempDirectory = Path.Combine(Path.GetTempPath(), "GumServiceTokens8984_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(_tempDirectory, "Tokens"));
        string gumxPath = Path.Combine(_tempDirectory, "Project.gumx");
        WriteProject(gumxPath, bakedWidth: 33);
        File.WriteAllText(Path.Combine(_tempDirectory, "Tokens", "Brand.tokens.json"),
            "{ \"spacing\": { \"md\": { \"$type\": \"dimension\", \"$value\": { \"value\": 24, \"unit\": \"px\" } } } }");

        string loadPath = fromBundle ? Pack(_tempDirectory) : gumxPath;
        Func<string, Stream>? previousHook = FileManager.CustomGetStreamFromFile;

        float width;
        try
        {
            using (GameForTokens game = new GameForTokens(loadPath))
            {
                game.RunOneFrame();
                GraphicalUiElement visual = game.Project!.Screens[0].ToGraphicalUiElement(game.GumService.SystemManagers!, addToManagers: false);
                width = visual.GetGraphicalUiElementByName("Box")!.Width;
            }
        }
        finally
        {
            FileManager.CustomGetStreamFromFile = previousHook;
        }

        width.ShouldBe(24f);
        ElementSaveExtensions.CustomResolveDesignTokens.ShouldBeNull();
    }

    // Packs every file of the project folder into a .gumpkg in a folder of its own, so no loose token file sits beside it.
    private static string Pack(string sourceDirectory)
    {
        List<(string path, byte[] content)> entries = new List<(string path, byte[] content)>();
        foreach (string file in Directory.GetFiles(sourceDirectory, "*", SearchOption.AllDirectories))
        {
            entries.Add((Path.GetRelativePath(sourceDirectory, file).Replace('\\', '/'), File.ReadAllBytes(file)));
        }
        string bundleDirectory = Path.Combine(sourceDirectory, "Packed");
        Directory.CreateDirectory(bundleDirectory);
        string bundlePath = Path.Combine(bundleDirectory, "Project.gumpkg");
        using (FileStream stream = File.Create(bundlePath))
        {
            GumBundleWriter.Write(stream, entries);
        }
        return bundlePath;
    }

    private static void WriteProject(string gumxPath, float bakedWidth)
    {
        StandardElementsManager.Self.Initialize();
        GumProjectSave project = new GumProjectSave { Version = (int)GumProjectSave.GumxVersions.DesignTokens };
        foreach (string standard in new[] { "Container", "ColoredRectangle" })
        {
            StandardElementSave standardElement = new StandardElementSave { Name = standard };
            standardElement.States.Add(StandardElementsManager.Self.GetDefaultStateFor(standard)!.Clone());
            standardElement.DefaultState!.ParentContainer = standardElement;
            project.StandardElements.Add(standardElement);
            project.StandardElementReferences.Add(new ElementReference { Name = standard, ElementType = ElementType.Standard });
        }
        project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Brand", Path = "Tokens/Brand.tokens.json" });

        ScreenSave screen = new ScreenSave { Name = "MainScreen" };
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
        screen.Instances.Add(new InstanceSave { Name = "Box", BaseType = "ColoredRectangle", ParentContainer = screen });
        screen.DefaultState!.Variables.Add(new VariableSave { Name = "Box.Width", Type = "float", Value = bakedWidth, SetsValue = true });
        VariableListSave<string> rows = new VariableListSave<string> { Name = "Box.VariableReferences", Type = "string" };
        rows.Value.Add("Width = {Brand:spacing.md}");
        screen.DefaultState!.VariableLists.Add(rows);
        project.Screens.Add(screen);
        project.ScreenReferences.Add(new ElementReference { Name = screen.Name, ElementType = ElementType.Screen });

        project.Save(gumxPath, saveElements: true);
    }

    private sealed class GameForTokens : SharedGameLease
    {
        private readonly string _gumProjectFile;
        public Gum.GumService GumService { get; } = new Gum.GumService();
        public GumProjectSave? Project { get; private set; }

        public GameForTokens(string gumProjectFile)
        {
            _gumProjectFile = gumProjectFile;
        }

        protected override void OnInitialize() => Project = GumService.Initialize(Game, _gumProjectFile);

        protected override void OnDispose()
        {
            if (GumService.IsInitialized)
            {
                GumService.Uninitialize();
            }
        }
    }
}
