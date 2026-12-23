using Avalonia.Headless.XUnit;
using Gum.Avalonia.Tests.VariableGrid;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Plugins.ImportPlugin.Manager;
using Gum.Services;
using ImportFromGumxPlugin.Services;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using ToolsUtilities;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// #9529: an import that cannot read or write one file names it, brings in the rest, and is finished by importing again.
/// </summary>
[Trait("Category", "EndToEnd")]
public class ImportFileFailureScenarioTests
{
    private static T Get<T>() where T : notnull => TestAppBuilder.Services.GetRequiredService<T>();

    private static GumProjectSave Project => ObjectFinder.Self.GumProjectSave!;

    private static object? Width(ElementSave element) => VariableGridHarness.StoredValue(element, "Width");

    private static ComponentSave Component(string name) => Project.GetComponentSave(name)!;

    private static void SetWidth(ElementSave element, float width) => element.DefaultState!.SetValue("Width", width, "float");

    private static T NewElement<T>(string name) where T : ElementSave, new()
    {
        T element = new T { Name = name };
        element.States.Add(new StateSave { Name = "Default", ParentContainer = element });
        return element;
    }

    // Read-only files of the project, writable again before the project folder is deleted.
    private sealed class ReadOnlyFiles : IDisposable
    {
        private readonly string[] _files;

        public ReadOnlyFiles(params string[] files)
        {
            _files = files;
            foreach (string file in files)
            {
                File.SetAttributes(file, File.GetAttributes(file) | FileAttributes.ReadOnly);
            }
        }

        public void Dispose()
        {
            foreach (string file in _files)
            {
                File.SetAttributes(file, File.GetAttributes(file) & ~FileAttributes.ReadOnly);
            }
        }
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FilesThatCouldNotBeCopied_AreNamed_AndTheNextImportCopiesThem(bool isAutoSaveOn)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        string outsideFolder = Path.Combine(Path.GetTempPath(), "GumImportOutside_" + Guid.NewGuid().ToString("N"));
        string outsideFile = Path.Combine(outsideFolder, "outside.png");
        ComponentSave original = grid.Project.AddComponent("Card");
        original.DefaultState!.SetValue("SourceShaderFile", "art/glow.fx", "string");
        AddInstance("Picture", "Sprite", "SourceFile", "art/picture.png");
        AddInstance("Icon", "Sprite", "SourceFile", "art/icon.svg");
        AddInstance("Walker", "Sprite", "SourceFile", "art/walk.achx");
        AddInstance("Outside", "Sprite", "SourceFile", outsideFile);
        AddInstance("Label", "Text", "Font", "art/font.ttf");
        AddInstance("BitmapLabel", "Text", "CustomFontFile", "art/bitmap.fnt");
        using SourceCopy source = await SourceCopy.Create(grid.Project);
        using AutoSaveScope autoSave = new AutoSaveScope(isAutoSaveOn);
        string[] insideFiles = { "art/picture.png", "art/icon.svg", "art/font.ttf", "art/bitmap.fnt", "art/glow.fx", "art/walk.achx", "art/frames.png", "art/pages/bitmap_0.png", "art/bitmap_1.png" };
        foreach (string file in insideFiles)
        {
            source.WriteFile(file, "content of " + file);
        }
        source.WriteFile("art/walk.achx", "<?xml version=\"1.0\"?><AnimationChainArraySave><FileRelativeTextures>true</FileRelativeTextures>" +
            "<AnimationChain><Name>Walk</Name><Frame><TextureName>frames.png</TextureName><FrameLength>0.1</FrameLength></Frame></AnimationChain></AnimationChainArraySave>");
        source.WriteFile("art/bitmap.fnt", "info face=\"Arial\" size=18\ncommon lineHeight=18 base=14 pages=2\n" +
            "page id=0 file=\"pages/bitmap_0.png\"\npage id=1 file=\"bitmap_1.png\"\n");
        Directory.CreateDirectory(outsideFolder);
        File.WriteAllText(outsideFile, "outside picture");
        try
        {
            ComponentSave card = source.Project.GetComponentSave("Card")!;
            ImportSelections selections = new ImportSelections { DirectComponents = { card } };
            string InProject(string relativePath) => Path.Combine(grid.Project.ProjectFolder, relativePath);
            // A folder with a file's name, or a file with a folder's name, is in the way.
            foreach (string file in insideFiles)
            {
                Directory.CreateDirectory(InProject(file));
            }
            File.WriteAllText(InProject("external"), "in the way");

            ImportResult first = await source.Import(selections, ConflictResolution.Cancel, "Theme");

            first.SkippedElements.ShouldBe(insideFiles.Append(outsideFile), ignoreOrder: true);
            foreach (string file in first.SkippedElements)
            {
                first.SkippedReasons[file].ShouldStartWith($"\"{Path.GetFileName(file)}\" could not be written (");
            }
            Component("Theme/Card").ShouldNotBeNull();

            foreach (string file in insideFiles)
            {
                Directory.Delete(InProject(file));
            }
            File.Delete(InProject("external"));
            ImportResult second = await source.Import(selections, ConflictResolution.Cancel, "Theme");

            second.ConflictingElements.ShouldBeEmpty();
            second.SkippedElements.ShouldBeEmpty();
            foreach (string file in insideFiles)
            {
                File.ReadAllText(InProject(file)).ShouldBe(File.ReadAllText(source.PathOf(file)));
            }
            File.ReadAllText(InProject("external/outside.png")).ShouldBe("outside picture");
            Directory.GetFiles(grid.Project.ProjectFolder, "*.tmp.*", SearchOption.AllDirectories).ShouldBeEmpty();
            grid.Dialogs.Messages.ShouldBeEmpty();
        }
        finally
        {
            Directory.Delete(outsideFolder, recursive: true);
        }

        void AddInstance(string name, string type, string variable, string value)
        {
            grid.Project.AddInstance(original, name, type);
            original.DefaultState!.SetValue(name + "." + variable, value, "string");
        }
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReadOnlyFiles_AreLeftAloneAndNamed_WhileTheRestArrives(bool isAutoSaveOn)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        SetWidth(grid.Project.AddComponent("Alpha"), 100);
        SetWidth(grid.Project.AddComponent("Button"), 100);
        SetWidth(grid.Project.AddComponent("Other"), 50);
        SetWidth(grid.Project.AddScreen("Menu"), 100);
        string InProject(string relativePath) => Path.Combine(grid.Project.ProjectFolder, relativePath);
        Directory.CreateDirectory(InProject("Behaviors"));
        new BehaviorSave { Name = "Clicky" }.Save(InProject("Behaviors/Clicky.behx"), useCompactFormat: true);
        Get<IImportLogic>().ImportBehavior(new FilePath(InProject("Behaviors/Clicky.behx")), saveProject: true).ShouldNotBeNull();
        using SourceCopy source = await SourceCopy.Create(grid.Project);
        grid.Select(Component("Other"));
        grid.TypeAndEnter("Width", "175");
        Get<IFileCommands>().SaveAll();
        using AutoSaveScope autoSave = new AutoSaveScope(isAutoSaveOn);

        ComponentSave button = source.Project.GetComponentSave("Button")!;
        ComponentSave alpha = source.Project.GetComponentSave("Alpha")!;
        ScreenSave menu = source.Project.Screens.Single();
        StandardElementSave sprite = source.Project.StandardElements.Single(standard => standard.Name == "Sprite");
        foreach (ElementSave element in new ElementSave[] { button, alpha, menu, sprite })
        {
            SetWidth(element, 300);
        }
        BehaviorSave clicky = source.Project.Behaviors.Single();
        clicky.Categories.Add(new StateSaveCategory { Name = "Imported" });
        ComponentSave fresh = NewElement<ComponentSave>("Fresh");
        fresh.BaseType = "Container";
        fresh.Instances.Add(new InstanceSave { Name = "Picture", BaseType = "Sprite", ParentContainer = fresh });
        fresh.DefaultState!.SetValue("Picture.SourceFile", "fresh.png", "string");
        source.WriteFile("fresh.png", "picture");
        ImportSelections selections = new ImportSelections
        {
            Standards = { sprite },
            Behaviors = { clicky },
            DirectComponents = { button, alpha, fresh },
            DirectScreens = { menu },
        };

        ImportResult partial;
        using (new ReadOnlyFiles(InProject("Standards/Sprite.gutx"), InProject("Behaviors/Clicky.behx"),
            InProject("Components/Button.gucx"), InProject("Screens/Menu.gusx")))
        {
            partial = await source.Import(selections);
        }

        partial.DescribeSkipped().ShouldBe(new[]
        {
            "Standards/Sprite: \"Sprite.gutx\" is read-only, so it was left as it is",
            "Behaviors/Clicky: \"Clicky.behx\" is read-only, so it was left as it is",
            "Button: \"Button.gucx\" is read-only, so it was left as it is",
            "Menu: \"Menu.gusx\" is read-only, so it was left as it is",
        }, ignoreOrder: true);
        Width(Component("Button")).ShouldBe(100f);
        Width(grid.ReadSaved(Component("Button"))).ShouldBe(100f);
        Width(Project.Screens.Single()).ShouldBe(100f);
        Width(Project.StandardElements.Single(standard => standard.Name == "Sprite")).ShouldNotBe(300f);
        Project.Behaviors.Single().Categories.ShouldBeEmpty();
        Width(grid.ReadSaved(Component("Alpha"))).ShouldBe(300f);
        Component("Fresh").ShouldNotBeNull();
        File.Exists(InProject("fresh.png")).ShouldBeTrue();
        Get<IUnsavedChangesTracker>().HasAnyUnsavedChanges(Project).ShouldBeFalse();

        // The edit made before the import is the newest step left, and undoing it touches nothing imported.
        grid.Undo();
        Width(Component("Other")).ShouldBe(50f);
        Width(Component("Alpha")).ShouldBe(300f);
        Width(Component("Button")).ShouldBe(100f);
        Component("Fresh").ShouldNotBeNull();
        Get<IFileCommands>().SaveAll();

        ImportResult finished = await source.Import(selections);

        finished.SkippedElements.ShouldBeEmpty();
        Width(Component("Button")).ShouldBe(300f);
        Width(Project.Screens.Single()).ShouldBe(300f);
        Width(Project.StandardElements.Single(standard => standard.Name == "Sprite")).ShouldBe(300f);
        Project.Behaviors.Single().Categories.ShouldHaveSingleItem().Name.ShouldBe("Imported");
        grid.Dialogs.Messages.ShouldBeEmpty();
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task NewItemsThatCouldNotBeWritten_AreNotListed_AndTheNextImportAddsThem(bool isAutoSaveOn)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        using SourceCopy source = await SourceCopy.Create(grid.Project);
        using AutoSaveScope autoSave = new AutoSaveScope(isAutoSaveOn);
        ImportSelections selections = new ImportSelections
        {
            DirectComponents = { NewElement<ComponentSave>("Card") },
            DirectScreens = { NewElement<ScreenSave>("Menu") },
            Behaviors = { new BehaviorSave { Name = "Clicky" } },
        };
        string[] blocked = new[] { "Components/Card.gucx", "Screens/Menu.gusx", "Behaviors/Clicky.behx" }
            .Select(file => Path.Combine(grid.Project.ProjectFolder, file)).ToArray();
        foreach (string file in blocked)
        {
            Directory.CreateDirectory(file);
        }

        ImportResult first = await source.Import(selections, ConflictResolution.Cancel);

        first.SkippedElements.ShouldBe(new[] { "Behaviors/Clicky", "Card", "Menu" });
        first.SkippedReasons["Card"].ShouldStartWith("\"Card.gucx\" could not be written (");
        Project.Components.ShouldBeEmpty();
        Project.Screens.ShouldBeEmpty();
        Project.Behaviors.ShouldBeEmpty();

        foreach (string file in blocked)
        {
            Directory.Delete(file);
        }
        ImportResult second = await source.Import(selections, ConflictResolution.Cancel);

        second.SkippedElements.ShouldBeEmpty();
        Project.Components.ShouldHaveSingleItem().Name.ShouldBe("Card");
        Project.Screens.ShouldHaveSingleItem().Name.ShouldBe("Menu");
        Project.Behaviors.ShouldHaveSingleItem().Name.ShouldBe("Clicky");
        grid.Dialogs.Messages.ShouldBeEmpty();
    }

    // Another program has the file open for itself.
    [AvaloniaFact]
    public async Task SourceFilesThatCannotBeRead_AreNamed_WhileTheRestArrives()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        using SourceCopy source = await SourceCopy.Create(grid.Project);
        source.WriteFile("locked.png", "picture");
        source.WriteFile("frames.png", "frames");
        source.WriteFile("walk.achx", "<?xml version=\"1.0\"?><AnimationChainArraySave><FileRelativeTextures>true</FileRelativeTextures>" +
            "<AnimationChain><Name>Walk</Name><Frame><TextureName>frames.png</TextureName><FrameLength>0.1</FrameLength></Frame></AnimationChain></AnimationChainArraySave>");
        ComponentSave card = NewElement<ComponentSave>("Card");
        card.DefaultState!.SetValue("SourceFile", "locked.png", "string");
        ComponentSave walker = NewElement<ComponentSave>("Walker");
        walker.DefaultState!.SetValue("SourceFile", "walk.achx", "string");
        ImportSelections selections = new ImportSelections
        {
            Standards = { source.Project.StandardElements.Single(standard => standard.Name == "Sprite") },
            Behaviors = { new BehaviorSave { Name = "Clicky" } },
            DirectComponents = { card, walker, NewElement<ComponentSave>("Fine") },
        };
        source.SaveFiles(selections);

        ImportResult first;
        using (Lock("locked.png"))
        using (Lock("frames.png"))
        using (Lock("Standards/Sprite.gutx"))
        using (Lock("Behaviors/Clicky.behx"))
        {
            first = await source.ImportSavedFiles(selections, ConflictResolution.Cancel);
        }

        first.SkippedElements.ShouldBe(new[] { "Card", "frames.png", "Standards/Sprite", "Behaviors/Clicky" }, ignoreOrder: true);
        first.SkippedReasons["Card"].ShouldBe("file(s) it uses could not be read: locked.png");
        first.SkippedReasons["frames.png"].ShouldStartWith("used by \"walk.achx\": could not be read (");
        first.SkippedReasons["Behaviors/Clicky"].ShouldStartWith("Behaviors/Clicky.behx could not be read (");
        Project.Components.Select(component => component.Name).ShouldBe(new[] { "Fine", "Walker" });

        ImportResult second = await source.ImportSavedFiles(selections, ConflictResolution.Overwrite);

        second.SkippedElements.ShouldBeEmpty();
        Project.Components.Select(component => component.Name).ShouldBe(new[] { "Card", "Fine", "Walker" });
        Project.Behaviors.ShouldHaveSingleItem();
        File.Exists(Path.Combine(grid.Project.ProjectFolder, "locked.png")).ShouldBeTrue();
        File.Exists(Path.Combine(grid.Project.ProjectFolder, "frames.png")).ShouldBeTrue();

        FileStream Lock(string relativePath) => new FileStream(source.PathOf(relativePath), FileMode.Open, FileAccess.Read, FileShare.None);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReadOnlyProjectFile_RefusesNewItemsBeforeWritingAnything_ButNotNewContentOfListedOnes(bool isAutoSaveOn)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        SetWidth(grid.Project.AddComponent("Alpha"), 100);
        using SourceCopy source = await SourceCopy.Create(grid.Project);
        using AutoSaveScope autoSave = new AutoSaveScope(isAutoSaveOn);
        ComponentSave alpha = source.Project.GetComponentSave("Alpha")!;
        SetWidth(alpha, 300);
        ImportSelections withNewItem = new ImportSelections { DirectComponents = { alpha, NewElement<ComponentSave>("Fresh") } };
        Dictionary<string, string> before = ReadFiles();

        using (new ReadOnlyFiles(grid.Project.ProjectFilePath))
        {
            ImportFailedException failure = await Should.ThrowAsync<ImportFailedException>(() => source.Import(withNewItem));

            failure.Message.ShouldBe("\"Harness.gumx\" is read-only, so the new items cannot be added to the project; nothing had been written yet.");
            ReadFiles().ShouldBe(before, ignoreOrder: true);
            Project.GetComponentSave("Fresh").ShouldBeNull();

            ImportResult listedOnly = await source.Import(new ImportSelections { DirectComponents = { alpha } });

            listedOnly.SkippedElements.ShouldBeEmpty();
            Width(Component("Alpha")).ShouldBe(300f);
            File.ReadAllText(grid.Project.ProjectFilePath).ShouldBe(before[grid.Project.ProjectFilePath]);
        }

        ImportResult finished = await source.Import(withNewItem);

        finished.SkippedElements.ShouldBeEmpty();
        Project.GetComponentSave("Fresh").ShouldNotBeNull();
        File.ReadAllText(grid.Project.ProjectFilePath).ShouldContain("Fresh");
        grid.Dialogs.Messages.ShouldBeEmpty();

        Dictionary<string, string> ReadFiles() =>
            Directory.GetFiles(grid.Project.ProjectFolder, "*", SearchOption.AllDirectories).ToDictionary(file => file, File.ReadAllText);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ProjectFileThatTurnsReadOnlyMeanwhile_FailsTheImport_AndTheNextOneListsWhatItWrote(bool isAutoSaveOn)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        SetWidth(grid.Project.AddComponent("Alpha"), 100);
        using SourceCopy source = await SourceCopy.Create(grid.Project);
        using AutoSaveScope autoSave = new AutoSaveScope(isAutoSaveOn);
        ComponentSave alpha = source.Project.GetComponentSave("Alpha")!;
        SetWidth(alpha, 300);
        ImportSelections selections = new ImportSelections { DirectComponents = { alpha, NewElement<ComponentSave>("Fresh") } };
        string before = File.ReadAllText(grid.Project.ProjectFilePath);

        ImportFailedException failure;
        ReadOnlyFiles? readOnly = null;
        try
        {
            failure = await Should.ThrowAsync<ImportFailedException>(() =>
                source.Import(selections, beforeImport: () => readOnly = new ReadOnlyFiles(grid.Project.ProjectFilePath)));
        }
        finally
        {
            readOnly?.Dispose();
        }

        failure.Message.ShouldStartWith("\"Harness.gumx\" could not be saved, so the project does not list everything that was imported; ");
        failure.Message.ShouldEndWith("\nNot imported:\nFresh");
        File.ReadAllText(grid.Project.ProjectFilePath).ShouldBe(before);
        Width(Component("Alpha")).ShouldBe(300f);
        Project.GetComponentSave("Fresh").ShouldBeNull();

        ImportResult second = await source.Import(selections);

        second.SkippedElements.ShouldBeEmpty();
        Project.GetComponentSave("Fresh").ShouldNotBeNull();
        File.ReadAllText(grid.Project.ProjectFilePath).ShouldContain("Fresh");
        grid.Dialogs.Messages.ShouldBeEmpty();
    }
}
