using Avalonia.Headless.XUnit;
using Gum.Avalonia.Tests.VariableGrid;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Logic;
using Gum.Managers;
using Gum.Plugins.ImportPlugin.Manager;
using Gum.ProjectServices.Editing;
using Gum.Services;
using Gum.Services.Dialogs;
using Gum.Tests.Shared;
using ImportFromGumxPlugin.Services;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using ToolsUtilities;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// #9447: setting an exposed variable in a category state copies the exposed name onto the state's variable. No tool
/// operation, nor its undo or redo, may leave a copy whose name the default state does not have.
/// </summary>
[Trait("Category", "EndToEnd")]
public class StrandedExposureScenarioTests
{
    private static T Get<T>() where T : notnull => TestAppBuilder.Services.GetRequiredService<T>();

    private static ComponentSave Component(string name) => ObjectFinder.Self.GumProjectSave!.GetComponentSave(name)!;

    private static InstanceSave Label(string component) => Component(component).GetInstance("Label")!;

    private static VariableSave Exposed(string component = "Button") =>
        Component(component).DefaultState!.Variables.Single(item => item.ExposedAsName == "LabelWidth");

    private static List<string> Copies(string component, string variable = "Label.Width") =>
        Component(component).Categories
            .SelectMany(category => category.States)
            .SelectMany(state => state.Variables)
            .Where(item => item.Name == variable)
            .Select(item => $"{item.ExposedAsName}={item.Value}")
            .ToList();

    // Button exposes Label.Width and sets it in two category states; Fancy inherits that and does the same.
    private static void BuildScene(VariableGridHarness grid)
    {
        ComponentSave button = grid.Project.AddComponent("Button");
        grid.Project.AddInstance(button, "Label", "Text");
        grid.Select(Label("Button"));
        Get<IExposeVariableService>().ExposeVariable(Label("Button"), "Width", "LabelWidth").Succeeded.ShouldBeTrue();
        StateSaveCategory looks = grid.Project.AddCategory(button, "Looks");
        StateSave pressed = grid.Project.AddState(button, looks, "Pressed");
        StateSave hover = grid.Project.AddState(button, looks, "Hover");
        SetWidth(grid, "Button", pressed, "11");
        SetWidth(grid, "Button", hover, "12");

        ComponentSave fancy = grid.Project.AddComponent("Fancy", "Button");
        Get<IInheritanceSync>().ReplaceInheritedInstances(fancy);
        StateSaveCategory moods = grid.Project.AddCategory(fancy, "Moods");
        StateSave happy = grid.Project.AddState(fancy, moods, "Happy");
        StateSave sad = grid.Project.AddState(fancy, moods, "Sad");
        SetWidth(grid, "Fancy", happy, "13");
        SetWidth(grid, "Fancy", sad, "14");

        ComponentSave other = grid.Project.AddComponent("Other");
        grid.Project.AddInstance(other, "Label", "Text");
        grid.Project.AddCategory(other, "Looks");

        Copies("Button").ShouldBe(new[] { "LabelWidth=11", "LabelWidth=12" });
        Copies("Fancy").ShouldBe(new[] { "LabelWidth=13", "LabelWidth=14" });
        grid.Select(button);
    }

    private static void SetWidth(VariableGridHarness grid, string component, StateSave state, string value)
    {
        grid.Select(Label(component));
        grid.Select(state);
        grid.TypeAndEnter("Width", value);
    }

    private static StateSave State(string component, int index) => Component(component).Categories[0].States[index];

    private static void CopyState(VariableGridHarness grid, string component)
    {
        grid.Select(Component(component));
        grid.Select(State(component, 0));
        Get<ICopyPasteLogic>().OnCopy(CopyType.State);
    }

    private static void PasteStateIntoOther(VariableGridHarness grid)
    {
        grid.Select(Component("Other"));
        grid.SelectedState.SelectedStateCategorySave = Component("Other").Categories.Single();
        Get<ICopyPasteLogic>().OnPaste(CopyType.State);
    }

    private static void Rename(VariableGridHarness grid, string newName)
    {
        grid.Dialogs.AnswerNextUserString(newName);
        Get<IEditVariableService>().ShowEditVariableWindow(Exposed(), Component("Button"));
    }

    private static void Unexpose(VariableGridHarness grid, string? answer)
    {
        if (answer != null)
        {
            grid.Dialogs.AnswerNext<ChoiceDialogViewModel>(dialog => { dialog.SelectedValue = answer; return true; });
        }
        Get<IExposeVariableService>().HandleUnexposeVariableClick(Exposed(), Component("Button"));
    }

    private static readonly Dictionary<string, Action<VariableGridHarness>> Operations = new()
    {
        ["rename"] = grid => Rename(grid, "Wide"),
        ["expose again"] = _ => Get<IExposeVariableService>().ExposeVariable(Label("Button"), "Width", "Wide"),
        ["un-expose, clear values"] = grid => Unexpose(grid, "Un-expose and clear values"),
        ["un-expose, keep values"] = grid => Unexpose(grid, "Un-expose, keep values"),
        ["un-expose, then set in a state"] = grid =>
        {
            Unexpose(grid, "Un-expose, keep values");
            SetWidth(grid, "Button", State("Button", 0), "50");
            SetWidth(grid, "Fancy", State("Fancy", 0), "51");
        },
        ["expose after states set it"] = grid =>
        {
            grid.Select(Label("Button"));
            grid.Select(State("Button", 0));
            grid.TypeAndEnter("Height", "21");
            Get<IExposeVariableService>().ExposeVariable(Label("Button"), "Height", "LabelHeight");
        },


        ["move a state to a category"] = grid =>
        {
            grid.Project.AddCategory(Component("Button"), "Sizes");
            Get<IEditCommands>().MoveToCategory("Sizes", State("Button", 0), Component("Button"));
        },
        ["paste a state in the same element"] = grid =>
        {
            CopyState(grid, "Button");
            Get<ICopyPasteLogic>().OnPaste(CopyType.State);
        },
        ["copy a state, rename, paste"] = grid =>
        {
            CopyState(grid, "Button");
            Rename(grid, "Wide");
            grid.Select(State("Button", 0));
            Get<ICopyPasteLogic>().OnPaste(CopyType.State);
        },
        ["paste a state into another element"] = grid =>
        {
            CopyState(grid, "Button");
            PasteStateIntoOther(grid);
        },
        ["paste a category into another element"] = grid =>
        {
            grid.Select(Component("Button"));
            grid.SelectedState.SelectedStateCategorySave = Component("Button").Categories[0];
            Get<ICopyPasteLogic>().OnCopy(CopyType.Category);
            grid.Select(Component("Other"));
            Get<ICopyPasteLogic>().OnPaste(CopyType.Category);
        },



        ["delete the instance"] = grid =>
        {
            grid.Select(Label("Button"));
            grid.Dialogs.AnswerNext<DeleteOptionsDialogViewModel>(_ => true);
            Get<IEditCommands>().DeleteSelection();
        },
        ["rename the instance"] = grid =>
        {
            grid.Select(Label("Button"));
            grid.TypeAndEnter("Name", "Title");
        },
        ["change the instance's type"] = grid =>
        {
            grid.Select(Label("Button"));
            grid.PickComboItem("BaseType", "Container");
        },
        ["change the instance's type, losing the exposed variable"] = grid =>
        {
            grid.Select(Label("Button"));
            Get<IExposeVariableService>().ExposeVariable(Label("Button"), "FontSize", "LabelSize");
            foreach (string component in new[] { "Button", "Fancy" })
            {
                grid.Select(Label(component));
                grid.Select(State(component, 0));
                grid.TypeAndEnter("FontSize", "30");
                Copies(component, "Label.FontSize")[0].ShouldBe("LabelSize=30");
            }
            grid.Select(Label("Button"));
            grid.PickComboItem("BaseType", "Container");
        },
        ["copy the derived, rename, paste"] = grid =>
        {
            grid.Select(Component("Fancy"));
            Get<ICopyPasteLogic>().OnCopy(CopyType.InstanceOrElement);
            grid.Select(Component("Button"));
            Rename(grid, "Wide");
            grid.Select(Component("Fancy"));
            Get<ICopyPasteLogic>().OnPaste(CopyType.InstanceOrElement);
            ObjectFinder.Self.GumProjectSave!.Components.Count.ShouldBe(4);
        },
        ["derived to Container"] = grid =>
        {
            grid.Select(Component("Fancy"));
            grid.PickComboItem("BaseType", "Container");
        },
        ["derived to another component"] = grid =>
        {
            grid.Select(Component("Fancy"));
            grid.PickComboItem("BaseType", "Other");
        },
        ["create component, replacing"] = _ =>
            Get<ICopyPasteLogic>().CreateComponentFromInstance(Label("Button"), "Extracted", replaceWithInstance: true),
    };

    public static TheoryData<string> OperationNames => new(Operations.Keys);

    [AvaloniaTheory]
    [MemberData(nameof(OperationNames))]
    public void Operation_ItsUndoAndRedo_LeaveNoStrandedExposure(string operation)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        BuildScene(grid);

        Operations[operation](grid);
        grid.Settle();
        List<string> stranded = StrandedExposures.Find().Select(line => "after: " + line).ToList();

        for (int i = 0; i < 2; i++)
        {
            grid.Undo();
            stranded.AddRange(StrandedExposures.Find().Select(line => "undo: " + line));
        }
        for (int i = 0; i < 2; i++)
        {
            grid.Redo();
            stranded.AddRange(StrandedExposures.Find().Select(line => "redo: " + line));
        }

        stranded.ShouldBeEmpty(operation);
        grid.ThrowIfPluginFailed();
    }

    [AvaloniaFact]
    public void Rename_UpdatesTheCopies_AndKeepsTheirValues_ThroughUndoAndRedo()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        BuildScene(grid);

        Rename(grid, "Wide");

        Copies("Button").ShouldBe(new[] { "Wide=11", "Wide=12" });
        Copies("Fancy").ShouldBe(new[] { "Wide=13", "Wide=14" });
        grid.Undo();
        Copies("Button").ShouldBe(new[] { "LabelWidth=11", "LabelWidth=12" });
        Copies("Fancy").ShouldBe(new[] { "LabelWidth=13", "LabelWidth=14" });
        grid.Redo();
        Copies("Button").ShouldBe(new[] { "Wide=11", "Wide=12" });
        Copies("Fancy").ShouldBe(new[] { "Wide=13", "Wide=14" });
    }

    [AvaloniaFact]
    public void RenameInstance_UndoAndRedo_KeepWhatTheDerivedComponentSetsOnIt()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        BuildScene(grid);
        grid.Select(Label("Button"));

        grid.TypeAndEnter("Name", "Title");

        Copies("Fancy", "Title.Width").ShouldBe(new[] { "LabelWidth=13", "LabelWidth=14" });
        grid.Undo();
        Component("Fancy").Instances.Select(item => item.Name).ShouldBe(new[] { "Label" });
        Copies("Fancy").ShouldBe(new[] { "LabelWidth=13", "LabelWidth=14" });
        grid.Redo();
        Component("Fancy").Instances.Select(item => item.Name).ShouldBe(new[] { "Title" });
        Copies("Fancy", "Title.Width").ShouldBe(new[] { "LabelWidth=13", "LabelWidth=14" });
    }

    [AvaloniaTheory]
    // Fancy is imported onto the project's own Button.
    [InlineData(ConflictResolution.Skip, "LabelWidth")]
    // The project's Button, which Fancy derives from, is replaced and Fancy is not imported.
    [InlineData(ConflictResolution.Overwrite, "Wide")]
    public async Task Import_GivesTheDerivedComponentTheNameItsBaseHasInTheProject(ConflictResolution resolution, string expected)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        BuildScene(grid);
        Get<IFileCommands>().ForceSaveProject(forceSaveContainedElements: true);
        ComponentSave button = (ComponentSave)FileManager.CloneSaveObject(Component("Button"));
        ComponentSave fancy = (ComponentSave)FileManager.CloneSaveObject(Component("Fancy"));
        foreach (VariableSave variable in button.AllStates.Concat(fancy.AllStates).SelectMany(state => state.Variables)
            .Where(item => item.ExposedAsName == "LabelWidth"))
        {
            variable.ExposedAsName = "Wide";
        }
        fancy.Name = "FancyImported";
        GumProjectSave source = new GumProjectSave { Version = ObjectFinder.Self.GumProjectSave!.Version };
        source.Components.Add(button);
        source.Components.Add(fancy);
        ImportSelections selections = new ImportSelections();
        selections.TransitiveComponents.Add(button);
        if (resolution == ConflictResolution.Skip)
        {
            selections.DirectComponents.Add(fancy);
        }

        ImportResult result = await Get<IGumxImportService>().ImportAsync(selections, source, grid.Project.ProjectFolder, "", resolution);

        result.NeedsManualSave.ShouldBeFalse();
        string derived = resolution == ConflictResolution.Skip ? "FancyImported" : "Fancy";
        Copies(derived).ShouldBe(new[] { expected + "=13", expected + "=14" });
        StrandedExposures.ShouldBeNone(resolution.ToString());
        File.ReadAllText(Path.Combine(grid.Project.ProjectFolder, "Components", derived + ".gucx"))
            .ShouldNotContain(expected == "Wide" ? "LabelWidth" : "Wide");
    }

    [AvaloniaFact]
    public void ImportingAComponentFile_GivesItsStatesTheNameItsBaseHasInTheProject()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        BuildScene(grid);
        ComponentSave fancy = (ComponentSave)FileManager.CloneSaveObject(Component("Fancy"));
        fancy.Name = "FancyImported";
        foreach (VariableSave variable in fancy.AllStates.SelectMany(state => state.Variables).Where(item => item.ExposedAsName == "LabelWidth"))
        {
            variable.ExposedAsName = "Wide";
        }

        Get<IImportLogic>().ImportComponent(fancy);

        Copies("FancyImported").ShouldBe(new[] { "LabelWidth=13", "LabelWidth=14" });
    }

    [AvaloniaFact]
    public void UnexposeKeepingValues_ClearsOnlyTheNamesInTheDerivedComponent_AsOneUndoStep_AndSavesIt()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        BuildScene(grid);

        Unexpose(grid, "Un-expose, keep values");

        Copies("Button").ShouldBe(new[] { "=11", "=12" });
        Copies("Fancy").ShouldBe(new[] { "=13", "=14" });
        string fancyFile = Path.Combine(grid.Project.ProjectFolder, "Components", "Fancy.gucx");
        File.ReadAllText(fancyFile).ShouldNotContain("LabelWidth");
        grid.Undo();
        Copies("Button").ShouldBe(new[] { "LabelWidth=11", "LabelWidth=12" });
        Copies("Fancy").ShouldBe(new[] { "LabelWidth=13", "LabelWidth=14" });
        File.ReadAllText(fancyFile).ShouldContain("LabelWidth");
        grid.Redo();
        Copies("Fancy").ShouldBe(new[] { "=13", "=14" });
    }
}
