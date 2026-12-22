using Avalonia.Headless.XUnit;
using Gum.Avalonia.Tests.Harness;
using Gum.Avalonia.Tests.VariableGrid;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Plugins.ImportPlugin.Manager;
using Gum.Plugins.ImportPlugin.Services;
using Gum.ProjectServices.Editing;
using Gum.Services;
using Gum.Services.Dialogs;
using Gum.Tests.Shared;
using GumFormsPlugin.Services;
using ImportFromGumxPlugin.Services;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using ToolsUtilities;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// #9508: with Auto Save off, what an import writes over the project's files is also what the open project holds, so
/// no later save writes the old version back.
/// </summary>
[Trait("Category", "EndToEnd")]
public class AutoSaveOffImportScenarioTests
{
    private static T Get<T>() where T : notnull => TestAppBuilder.Services.GetRequiredService<T>();

    private static IProjectManager ProjectManager => Get<IProjectManager>();

    private static GumProjectSave Project => ObjectFinder.Self.GumProjectSave!;

    private static object? Width(ElementSave element) => VariableGridHarness.StoredValue(element, "Width");

    private static ComponentSave Component(string name) => Project.GetComponentSave(name)!;

    private static bool HasUnsaved() => Get<IUnsavedChangesTracker>().HasAnyUnsavedChanges(Project);

    private static string FileText(VariableGridHarness grid, string relativePath) =>
        File.ReadAllText(Path.Combine(grid.Project.ProjectFolder, relativePath));

    // A scenario's Auto Save setting; the previous one comes back afterwards.
    private sealed class AutoSaveScope : IDisposable
    {
        private readonly bool _was;

        public AutoSaveScope(bool autoSave)
        {
            _was = ProjectManager.AutoSave;
            ProjectManager.AutoSave = autoSave;
        }

        public void Dispose() => ProjectManager.AutoSave = _was;
    }

    // A copy of the open project's files whose elements a test changes and imports back.
    private sealed class SourceCopy : IDisposable
    {
        private readonly string _folder;

        private SourceCopy(string folder, GumProjectSave project)
        {
            _folder = folder;
            Project = project;
        }

        public GumProjectSave Project { get; }

        public static async Task<SourceCopy> Create(ToolProjectFixture openProject)
        {
            Get<IFileCommands>().ForceSaveProject(forceSaveContainedElements: true);
            string folder = Path.Combine(Path.GetTempPath(), "GumImportSource_" + Guid.NewGuid().ToString("N"));
            foreach (string file in Directory.GetFiles(openProject.ProjectFolder, "*", SearchOption.AllDirectories))
            {
                string copy = Path.Combine(folder, Path.GetRelativePath(openProject.ProjectFolder, file));
                Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
                File.Copy(file, copy);
            }
            GumProjectSave? project = await Get<IGumxSourceService>()
                .LoadProjectAsync(Path.Combine(folder, Path.GetFileName(openProject.ProjectFilePath)));
            return new SourceCopy(folder, project.ShouldNotBeNull());
        }

        public Task<ImportResult> Import(ImportSelections selections, ConflictResolution resolution = ConflictResolution.Overwrite)
        {
            foreach (StandardElementSave standard in selections.Standards)
            {
                standard.Save(Path.Combine(_folder, "Standards", standard.Name + ".gutx"), useCompactFormat: true);
            }
            foreach (BehaviorSave behavior in selections.Behaviors)
            {
                behavior.Save(Path.Combine(_folder, "Behaviors", behavior.Name + ".behx"), useCompactFormat: true);
            }
            return Get<IGumxImportService>().ImportAsync(selections, Project, _folder, "", resolution);
        }

        public void WriteFile(string relativePath, string text) => File.WriteAllText(Path.Combine(_folder, relativePath), text);

        public void Dispose() => Directory.Delete(_folder, recursive: true);
    }

    private static void AddComponent(VariableGridHarness grid, string name, float width) =>
        grid.Project.AddComponent(name).DefaultState!.SetValue("Width", width, "float");

    private static ComponentSave NewComponent(string name)
    {
        ComponentSave component = new ComponentSave { Name = name, BaseType = "Container" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        return component;
    }

    private static async Task<ImportResult> ImportButtonWithWidth300(SourceCopy source)
    {
        ComponentSave button = source.Project.GetComponentSave("Button")!;
        button.DefaultState!.SetValue("Width", 300f, "float");
        return await source.Import(new ImportSelections { DirectComponents = { button } });
    }

    [AvaloniaTheory]
    [InlineData("save")]
    [InlineData("edit it, save")]
    [InlineData("edit another component, save")]
    [InlineData("turn Auto Save on, edit it")]
    [InlineData("Auto Save on all along")]
    public async Task OverwrittenComponent_IsTheImportedOne_AndEveryLaterSaveKeepsIt(string later)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        AddComponent(grid, "Button", 100);
        AddComponent(grid, "Other", 50);
        using SourceCopy source = await SourceCopy.Create(grid.Project);
        using AutoSaveScope autoSave = new AutoSaveScope(later == "Auto Save on all along");
        bool autoSaveBefore = ProjectManager.AutoSave;
        grid.Select(Component("Button"));

        await ImportButtonWithWidth300(source);

        ProjectManager.AutoSave.ShouldBe(autoSaveBefore, "the import leaves the setting alone");
        bool isUnsavedAfterImport = HasUnsaved();
        grid.Select(Component("Button"));
        string shownAfterImport = grid.FieldText("Width");
        switch (later)
        {
            case "edit it, save":
                grid.TypeAndEnter("Height", "77");
                break;
            case "edit another component, save":
                grid.Select(Component("Other"));
                grid.TypeAndEnter("Height", "77");
                break;
            case "turn Auto Save on, edit it":
                ProjectManager.AutoSave = true;
                grid.TypeAndEnter("Height", "77");
                break;
        }
        if (!ProjectManager.AutoSave)
        {
            Get<IFileCommands>().SaveAll();
        }

        Width(Component("Button")).ShouldBe(300f);
        Width(grid.ReadSaved(Component("Button"))).ShouldBe(300f);
        shownAfterImport.ShouldBe("300");
        isUnsavedAfterImport.ShouldBeFalse();
        grid.Dialogs.Messages.ShouldBeEmpty("nothing was unsaved, so nothing is asked");
    }

    [Fact]
    public void OverwrittenComponent_IsDrawnAsTheImportedOne()
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            canvas.Project.AddComponent("Button").DefaultState!.SetValue("Width", 100f, "float");
            canvas.Project.SelectedState.SelectedElement = Component("Button");
            using SourceCopy source = Wait(SourceCopy.Create(canvas.Project));
            using AutoSaveScope autoSave = new AutoSaveScope(false);

            Wait(ImportButtonWithWidth300(source));
            canvas.Project.SelectedState.SelectedElement = Component("Button");

            Get<Gum.Wireframe.IWireframeObjectManager>().RootGue.ShouldNotBeNull().Width.ShouldBe(300f);
        });

        static T Wait<T>(Task<T> task)
        {
            while (!task.IsCompleted)
            {
                Thread.Sleep(10);
                global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            }
            return task.GetAwaiter().GetResult();
        }
    }

    [AvaloniaFact]
    public async Task EveryKindTheImportOverwrites_IsTheImportedOne_AfterSaving()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        AddComponent(grid, "Button", 100);
        grid.Project.AddScreen("Menu").DefaultState!.SetValue("Width", 100f, "float");
        string behaviorFile = Path.Combine(grid.Project.ProjectFolder, "Behaviors", "Clicky.behx");
        Directory.CreateDirectory(Path.GetDirectoryName(behaviorFile)!);
        new BehaviorSave { Name = "Clicky" }.Save(behaviorFile, useCompactFormat: true);
        Get<IImportLogic>().ImportBehavior(new FilePath(behaviorFile), saveProject: true).ShouldNotBeNull();
        using SourceCopy source = await SourceCopy.Create(grid.Project);
        using AutoSaveScope autoSave = new AutoSaveScope(false);
        ComponentSave button = source.Project.GetComponentSave("Button")!;
        ScreenSave menu = source.Project.Screens.Single();
        StandardElementSave sprite = source.Project.StandardElements.Single(standard => standard.Name == "Sprite");
        BehaviorSave clicky = source.Project.Behaviors.Single();
        foreach (ElementSave element in new ElementSave[] { button, menu, sprite })
        {
            element.DefaultState!.SetValue("Width", 300f, "float");
        }
        clicky.Categories.Add(new StateSaveCategory { Name = "Imported" });

        ImportResult result = await source.Import(new ImportSelections
        {
            DirectComponents = { button },
            DirectScreens = { menu },
            Standards = { sprite },
            Behaviors = { clicky },
        });
        result.SkippedElements.ShouldBeEmpty();
        Get<IFileCommands>().SaveAll();

        Width(Component("Button")).ShouldBe(300f);
        Width(grid.ReadSaved(Component("Button"))).ShouldBe(300f);
        Width(Project.Screens.Single()).ShouldBe(300f);
        Width(grid.ReadSaved(Project.Screens.Single())).ShouldBe(300f);
        StandardElementSave spriteInProject = Project.StandardElements.Single(standard => standard.Name == "Sprite");
        Width(spriteInProject).ShouldBe(300f);
        Width(grid.ReadSaved(spriteInProject)).ShouldBe(300f);
        Project.Behaviors.Single().Categories.Select(category => category.Name).ShouldBe(new[] { "Imported" });
        FileText(grid, "Behaviors/Clicky.behx").ShouldContain("Imported");
    }

    [AvaloniaFact]
    public async Task UnsavedEdits_AreSavedFirst_SoTheOtherElementKeepsItsEditAndItsUndo()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        AddComponent(grid, "Button", 100);
        AddComponent(grid, "Other", 50);
        using SourceCopy source = await SourceCopy.Create(grid.Project);
        using AutoSaveScope autoSave = new AutoSaveScope(false);
        grid.Select(Component("Button"));
        grid.TypeAndEnter("Width", "111");
        grid.Select(Component("Other"));
        grid.TypeAndEnter("Width", "175");
        grid.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);

        ImportResult result = await ImportButtonWithWidth300(source);

        result.WasCanceled.ShouldBeFalse();
        grid.Dialogs.Messages.ShouldHaveSingleItem().ShouldStartWith("Import from .gumx works from the saved files");
        Width(Component("Button")).ShouldBe(300f);
        Width(Component("Other")).ShouldBe(175f);
        Width(grid.ReadSaved(Component("Other"))).ShouldBe(175f);
        // Other's edit is the newest step left: the overwritten Button's own steps went with its old version.
        grid.Undo();
        Width(Component("Other")).ShouldBe(50f);
        Width(Component("Button")).ShouldBe(300f);
    }

    [AvaloniaFact]
    public async Task UnsavedEdits_AnsweringCancel_ImportsNothingAndWritesNothing()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        AddComponent(grid, "Button", 100);
        AddComponent(grid, "Other", 50);
        using SourceCopy source = await SourceCopy.Create(grid.Project);
        using AutoSaveScope autoSave = new AutoSaveScope(false);
        grid.Select(Component("Other"));
        grid.TypeAndEnter("Width", "175");
        grid.Dialogs.AnswerNextMessage(MessageDialogResult.Negative);

        ImportResult result = await ImportButtonWithWidth300(source);

        result.WasCanceled.ShouldBeTrue();
        Width(grid.ReadSaved(Component("Button"))).ShouldBe(100f);
        Width(grid.ReadSaved(Component("Other"))).ShouldBe(50f);
        Width(Component("Other")).ShouldBe(175f);
        HasUnsaved().ShouldBeTrue();
    }

    [AvaloniaFact]
    public async Task OverwritingAComponent_GivesTheOneDerivedFromItTheImportedExposedName()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        grid.Select(label);
        Get<IExposeVariableService>().ExposeVariable(label, "Width", "LabelWidth").Succeeded.ShouldBeTrue();
        ComponentSave fancy = grid.Project.AddComponent("Fancy", "Button");
        Get<IInheritanceSync>().ReplaceInheritedInstances(fancy);
        StateSave happy = grid.Project.AddState(fancy, grid.Project.AddCategory(fancy, "Moods"), "Happy");
        grid.Select(fancy.GetInstance("Label")!);
        grid.Select(happy);
        grid.TypeAndEnter("Width", "13");
        using SourceCopy source = await SourceCopy.Create(grid.Project);
        using AutoSaveScope autoSave = new AutoSaveScope(false);
        ComponentSave imported = source.Project.GetComponentSave("Button")!;
        imported.DefaultState!.Variables.Single(variable => variable.ExposedAsName == "LabelWidth").ExposedAsName = "Wide";

        await source.Import(new ImportSelections { DirectComponents = { imported } });

        StrandedExposures.ShouldBeNone("after the import");
        Component("Fancy").Categories.Single().States.Single().Variables
            .Single(variable => variable.Name == "Label.Width").ExposedAsName.ShouldBe("Wide");
        FileText(grid, "Components/Fancy.gucx").ShouldNotContain("LabelWidth");
        HasUnsaved().ShouldBeFalse();
    }

    // The behavior's new category goes to its implementers, saved from memory: not to one this import just overwrote.
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OverwritingABehaviorAndItsImplementer_KeepsTheImportedImplementer(bool isAutoSaveOn)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        string behaviorFile = Path.Combine(grid.Project.ProjectFolder, "Behaviors", "Clicky.behx");
        Directory.CreateDirectory(Path.GetDirectoryName(behaviorFile)!);
        new BehaviorSave { Name = "Clicky" }.Save(behaviorFile, useCompactFormat: true);
        Get<IImportLogic>().ImportBehavior(new FilePath(behaviorFile), saveProject: true).ShouldNotBeNull();
        AddComponent(grid, "Button", 100);
        Component("Button").Behaviors.Add(new ElementBehaviorReference { BehaviorName = "Clicky" });
        using SourceCopy source = await SourceCopy.Create(grid.Project);
        using AutoSaveScope autoSave = new AutoSaveScope(isAutoSaveOn);
        BehaviorSave clicky = source.Project.Behaviors.Single();
        clicky.Categories.Add(new StateSaveCategory { Name = "Imported", States = { new StateSave { Name = "On" } } });
        ComponentSave button = source.Project.GetComponentSave("Button")!;
        button.DefaultState!.SetValue("Width", 300f, "float");
        button.Categories.Add(new StateSaveCategory { Name = "Imported", States = { new StateSave { Name = "On" } } });

        await source.Import(new ImportSelections { TransitiveComponents = { button }, Behaviors = { clicky } });

        Width(Component("Button")).ShouldBe(300f);
        Width(grid.ReadSaved(Component("Button"))).ShouldBe(300f);
    }

    [AvaloniaFact]
    public async Task AddForms_ReplacesTheProjectsStandards_AndALaterSaveKeepsThem()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        grid.Project.Standard("Sprite").DefaultState!.SetValue("Width", 123f, "float");
        Get<IFileCommands>().ForceSaveProject(forceSaveContainedElements: true);
        using AutoSaveScope autoSave = new AutoSaveScope(false);

        (await Get<IFormsThemeImporter>().ImportThemeAsync("Standard", isIncludeDemoScreenGum: false)).ShouldBeTrue();
        Get<IFileCommands>().SaveAll();

        Width(grid.ReadSaved(Project.StandardElements.Single(standard => standard.Name == "Sprite"))).ShouldNotBe(123f);
        Width(Project.StandardElements.Single(standard => standard.Name == "Sprite")).ShouldNotBe(123f);
        grid.Dialogs.Messages.ShouldBeEmpty();
    }

    [AvaloniaFact]
    public async Task AddForms_WithUnsavedEdits_AsksOnce_AndCancelAddsNothing()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        AddComponent(grid, "Card", 50);
        Get<IFileCommands>().ForceSaveProject(forceSaveContainedElements: true);
        using AutoSaveScope autoSave = new AutoSaveScope(false);
        grid.Select(Component("Card"));
        grid.TypeAndEnter("Width", "175");

        grid.Dialogs.AnswerNextMessage(MessageDialogResult.Negative);
        (await Get<IFormsThemeImporter>().ImportThemeAsync("Bubblegum", isIncludeDemoScreenGum: false)).ShouldBeFalse();
        Project.Components.Select(component => component.Name).ShouldBe(new[] { "Card" });
        Width(grid.ReadSaved(Component("Card"))).ShouldBe(50f);

        grid.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
        (await Get<IFormsThemeImporter>().ImportThemeAsync("Bubblegum", isIncludeDemoScreenGum: false)).ShouldBeTrue();
        Width(Component("Card")).ShouldBe(175f);
        Project.Components.Select(component => component.Name).ShouldContain("Bubblegum/Button");
        grid.Dialogs.Messages.Count.ShouldBe(2);
        grid.Dialogs.Messages.ShouldAllBe(message => message.StartsWith("Add Forms works from the saved files"));
    }

    // A save deletes the file and writes it again. Windows refuses that for a read-only file, other systems for a
    // file in a read-only folder.
    private static void SetReplaceable(string file, bool isReplaceable)
    {
        if (OperatingSystem.IsWindows())
        {
            File.SetAttributes(file, isReplaceable ? FileAttributes.Normal : FileAttributes.ReadOnly);
            return;
        }
        UnixFileMode readOnly = UnixFileMode.UserRead | UnixFileMode.UserExecute;
        File.SetUnixFileMode(Path.GetDirectoryName(file)!, isReplaceable ? readOnly | UnixFileMode.UserWrite : readOnly);
    }

    // Alpha is overwritten and Fresh added before the unwritable Button stops the import, which never gets to Last.
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FailedImport_KeepsWhatWasImportedBeforeTheFailure_AndSaysWhatWasNot(bool isAutoSaveOn)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        AddComponent(grid, "Alpha", 100);
        AddComponent(grid, "Locked/Button", 100);
        using SourceCopy source = await SourceCopy.Create(grid.Project);
        using AutoSaveScope autoSave = new AutoSaveScope(isAutoSaveOn);
        ComponentSave alpha = source.Project.GetComponentSave("Alpha")!;
        ComponentSave button = source.Project.GetComponentSave("Locked/Button")!;
        alpha.DefaultState!.SetValue("Width", 300f, "float");
        button.DefaultState!.SetValue("Width", 300f, "float");
        ComponentSave fresh = NewComponent("Fresh");
        fresh.Instances.Add(new InstanceSave { Name = "Picture", BaseType = "Sprite", ParentContainer = fresh });
        fresh.DefaultState!.SetValue("Picture.SourceFile", "fresh.png", "string");
        source.WriteFile("fresh.png", "picture");
        ImportSelections selections = new ImportSelections { DirectComponents = { alpha, fresh, button, NewComponent("Last") } };
        string buttonFile = Path.Combine(grid.Project.ProjectFolder, "Components", "Locked", "Button.gucx");
        ImportFailedException failure;
        SetReplaceable(buttonFile, false);
        try
        {
            failure = await Should.ThrowAsync<ImportFailedException>(() => source.Import(selections));
        }
        finally
        {
            SetReplaceable(buttonFile, true);
        }
        bool isUnsavedAfterFailure = HasUnsaved();
        string savedProject = File.ReadAllText(grid.Project.ProjectFilePath);
        Get<IFileCommands>().SaveAll();
        await Get<IFileCommands>().LoadProjectAsync(grid.Project.ProjectFilePath);

        this.ShouldSatisfyAllConditions(
            () => savedProject.ShouldContain("Fresh"),
            () => isUnsavedAfterFailure.ShouldBeFalse(),
            () => File.Exists(Path.Combine(grid.Project.ProjectFolder, "fresh.png")).ShouldBeTrue(),
            () => Width(Component("Alpha")).ShouldBe(300f),
            () => Width(Component("Locked/Button")).ShouldBe(100f),
            () => failure.Message.ShouldContain("Alpha.gucx"),
            () => failure.Message.ShouldContain("Fresh.gucx"),
            () => failure.Message.ShouldEndWith("\nNot imported:\nLocked/Button\nLast"),
            () => grid.Dialogs.Messages.ShouldBeEmpty());

        // The same import again, now that Button can be written, finishes the job.
        await source.Import(selections);
        Width(Component("Locked/Button")).ShouldBe(300f);
        Project.GetComponentSave("Last").ShouldNotBeNull();
    }

    // What a failed import or a removed element leaves behind: a file in the project folder that the project does not list.
    [AvaloniaTheory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task ImportingWhatTheProjectDoesNotList_ListsIt_EvenWhenItsFileIsThere(bool isAutoSaveOn, bool fileMatches)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        using SourceCopy source = await SourceCopy.Create(grid.Project);
        using AutoSaveScope autoSave = new AutoSaveScope(isAutoSaveOn);
        ComponentSave card = NewComponent("Card");
        ScreenSave menu = new ScreenSave { Name = "Menu" };
        menu.States.Add(new StateSave { Name = "Default", ParentContainer = menu });
        BehaviorSave clicky = new BehaviorSave { Name = "Clicky" };
        SaveInProject("Components", "Card.gucx", path => card.Save(path, useCompactFormat: true));
        SaveInProject("Screens", "Menu.gusx", path => menu.Save(path, useCompactFormat: true));
        SaveInProject("Behaviors", "Clicky.behx", path => clicky.Save(path, useCompactFormat: true));
        if (!fileMatches)
        {
            card.DefaultState!.SetValue("Width", 300f, "float");
            menu.DefaultState!.SetValue("Width", 300f, "float");
            clicky.Categories.Add(new StateSaveCategory { Name = "Imported" });
        }

        ImportResult result = await source.Import(new ImportSelections
        {
            DirectComponents = { card },
            DirectScreens = { menu },
            Behaviors = { clicky },
        });
        await Get<IFileCommands>().LoadProjectAsync(grid.Project.ProjectFilePath);

        result.SkippedElements.ShouldBeEmpty();
        Project.Components.Select(component => component.Name).ShouldBe(new[] { "Card" });
        Project.Screens.Select(screen => screen.Name).ShouldBe(new[] { "Menu" });
        Project.Behaviors.Select(behavior => behavior.Name).ShouldBe(new[] { "Clicky" });
        if (!fileMatches)
        {
            Width(Component("Card")).ShouldBe(300f);
            Width(Project.Screens.Single()).ShouldBe(300f);
            Project.Behaviors.Single().Categories.ShouldHaveSingleItem().Name.ShouldBe("Imported");
        }

        void SaveInProject(string folder, string fileName, Action<string> save)
        {
            Directory.CreateDirectory(Path.Combine(grid.Project.ProjectFolder, folder));
            save(Path.Combine(grid.Project.ProjectFolder, folder, fileName));
        }
    }
}
