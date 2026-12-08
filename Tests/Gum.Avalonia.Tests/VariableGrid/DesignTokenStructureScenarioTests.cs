using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Logic;
using Gum.Managers;
using Avalonia.Headless.XUnit;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using ToolsUtilities;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>
/// Design token bindings (#8975) across states and structural edits (rename, paste, delete, re-bake), driven through the
/// real Variables tab.
/// </summary>
public class DesignTokenStructureScenarioTests
{
    private static string TokenJson(int md = 16, string primary = "#3366ff", int fontSize = 20) => $$"""
        {
          "spacing": { "md": { "$type": "dimension", "$value": "{{md}}px" } },
          "color": { "primary": { "$type": "color", "$value": "{{primary}}" } },
          "type": { "body": { "$type": "typography", "$value": { "fontFamily": "Arial", "fontSize": "{{fontSize}}px", "fontWeight": 700, "letterSpacing": "0px", "lineHeight": 1.5 } } }
        }
        """;

    private static VariableGridHarness CreateGrid()
    {
        VariableGridHarness grid = new VariableGridHarness();
        File.WriteAllText(TokenPath(grid), TokenJson());
        grid.Project.Project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Brand", Path = "Brand.tokens.json" });
        return grid;
    }

    private static string TokenPath(VariableGridHarness grid) => Path.Combine(grid.Project.ProjectFolder, "Brand.tokens.json");

    private static void ChangeTokens(VariableGridHarness grid, int md, string primary = "#3366ff", int fontSize = 20)
    {
        File.WriteAllText(TokenPath(grid), TokenJson(md, primary, fontSize));
        TestAppBuilder.Services.GetRequiredService<FileChangeReactionLogic>().ReactToFileChanged(new FilePath(TokenPath(grid)));
        grid.Settle();
    }

    private static List<string> Lines(ElementSave element, string listName, StateSave? state = null) =>
        (state ?? element.DefaultState).GetVariableListSave(listName)?.ValueAsIList?.Cast<string>().ToList() ?? new List<string>();

    private static object? Value(ElementSave element, string name, StateSave? state = null) =>
        (state ?? element.DefaultState).GetVariableSave(name)?.Value;

    private static List<string> Errors(VariableGridHarness grid, ElementSave element) =>
        new Gum.ProjectServices.HeadlessErrorChecker(new Gum.ProjectServices.DefaultTypeResolver())
            .GetErrorsFor(element, grid.Project.Project).Where(error => error.Code == "GUM0051").Select(error => error.Message).ToList();

    // ---- C. state flow ----

    [AvaloniaFact]
    public void CategoryStateBinding_OnInstance_BakesIntoThatStateOnly_AndRebakesOnTokenChange()
    {
        using VariableGridHarness grid = CreateGrid();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        StateSaveCategory category = grid.Project.AddCategory(button, "Look");
        StateSave big = grid.Project.AddState(button, category, "Big");
        grid.Select(button);
        grid.Select(big);
        grid.Select(label);

        grid.TypeLinesAndApply("VariableReferences", "X = {Brand:spacing.md}");

        Value(button, "Label.X", big).ShouldBe(16f);
        Value(button, "Label.X").ShouldNotBe(16f);

        ChangeTokens(grid, 24);
        Value(button, "Label.X", big).ShouldBe(24f);
    }

    [AvaloniaFact]
    public void DefaultBinding_FlowsToCategoryStateWithoutOverride_AndCategoryBindingOverrides()
    {
        using VariableGridHarness grid = CreateGrid();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        StateSaveCategory category = grid.Project.AddCategory(button, "Look");
        StateSave big = grid.Project.AddState(button, category, "Big");
        StateSave small = grid.Project.AddState(button, category, "Small");
        grid.Select(button);
        grid.Select(label);
        grid.TypeLinesAndApply("VariableReferences", "X = {Brand:spacing.md}", "Y = {Brand:spacing.md} * 2");

        grid.Select(big);
        grid.Select(label);
        grid.TypeLinesAndApply("VariableReferences", "X = {Brand:spacing.md} + 1");

        Value(button, "Label.X").ShouldBe(16f);
        Value(button, "Label.Y").ShouldBe(32f);
        Value(button, "Label.X", big).ShouldBe(17f);

        // Small has no override: the grid shows the default's value.
        grid.Select(small);
        grid.Select(label);
        grid.Member("X").Value.ShouldBe(16f);

        ChangeTokens(grid, 10);
        Value(button, "Label.X").ShouldBe(10f);
        Value(button, "Label.Y").ShouldBe(20f);
        Value(button, "Label.X", big).ShouldBe(11f);
    }

    [AvaloniaFact]
    public void TokenFileChange_RebakesEveryElement_IncludingAScreenInstanceAndADerivedComponent()
    {
        using VariableGridHarness grid = CreateGrid();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        ComponentSave derived = grid.Project.AddComponent("FancyButton", "Button");
        ScreenSave screen = grid.Project.AddScreen("Main");
        InstanceSave screenButton = grid.Project.AddInstance(screen, "Button1", "Button");

        grid.Select(button);
        grid.Select(label);
        grid.TypeLinesAndApply("VariableReferences", "Color = {Brand:color.primary}");

        grid.Select(screen);
        grid.Select(screenButton);
        grid.TypeLinesAndApply("VariableReferences", "Width = {Brand:spacing.md} * 3");

        grid.Select(derived);
        grid.TypeLinesAndApply("VariableReferences", "Height = {Brand:spacing.md}");

        Value(screen, "Button1.Width").ShouldBe(48f);
        Value(derived, "Height").ShouldBe(16f);
        Value(button, "Label.Blue").ShouldBe(255);

        ChangeTokens(grid, 20, "#ff0000");

        Value(screen, "Button1.Width").ShouldBe(60f);
        Value(derived, "Height").ShouldBe(20f);
        Value(button, "Label.Red").ShouldBe(255);
        Value(button, "Label.Blue").ShouldBe(0);
    }

    [AvaloniaFact]
    public void TypographyBinding_InCategoryState_SetsTextVariablesInThatState()
    {
        using VariableGridHarness grid = CreateGrid();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        StateSaveCategory category = grid.Project.AddCategory(button, "Look");
        StateSave big = grid.Project.AddState(button, category, "Big");
        grid.Select(button);
        grid.Select(big);
        grid.Select(label);

        grid.TypeLinesAndApply("VariableReferences", "Typography = {Brand:type.body}");

        Value(button, "Label.FontSize", big).ShouldBe(20);
        Value(button, "Label.IsBold", big).ShouldBe(true);
        Value(button, "Label.Font", big).ShouldBe("Arial");
        Value(button, "Label.FontSize").ShouldNotBe(20);
    }

    // ---- B. operations ----

    [AvaloniaFact]
    public void SaveAndReload_KeepsBindingsInEveryState_AndRebakesFromTheFile()
    {
        using VariableGridHarness grid = CreateGrid();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        StateSaveCategory category = grid.Project.AddCategory(button, "Look");
        StateSave big = grid.Project.AddState(button, category, "Big");
        grid.Select(button);
        grid.Select(big);
        grid.Select(label);
        grid.TypeLinesAndApply("VariableReferences", "X = {Brand:spacing.md}");

        File.WriteAllText(TokenPath(grid), TokenJson(30));
        grid.Project.SaveAndReload();
        // Saving the project rewrote the json? It must not.
        File.WriteAllText(TokenPath(grid), TokenJson(30));
        grid.Project.SaveAndReload();

        ComponentSave reloaded = grid.Project.Project.Components.Single(component => component.Name == "Button");
        StateSave reloadedBig = reloaded.Categories.Single().States.Single();
        Lines(reloaded, "Label.VariableReferences", reloadedBig).ShouldBe(new[] { "X = {Brand:spacing.md}" });
        Value(reloaded, "Label.X", reloadedBig).ShouldBe(30f);
    }

    [AvaloniaFact]
    public void DeletingTheLine_InTheReferencesBox_LeavesTheBakedValue_AndStopsRebaking()
    {
        using VariableGridHarness grid = CreateGrid();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        grid.Select(button);
        grid.Select(label);
        grid.TypeLinesAndApply("VariableReferences", "X = {Brand:spacing.md}");
        grid.TypeLines("VariableReferences", "x");
        grid.Input.Press(global::Avalonia.Input.Key.Back, global::Avalonia.Input.PhysicalKey.Backspace);
        grid.Input.Press(global::Avalonia.Input.Key.Enter, global::Avalonia.Input.PhysicalKey.Enter, global::Avalonia.Input.RawInputModifiers.Control);
        grid.Settle();

        Lines(button, "Label.VariableReferences").Where(line => line.Length > 0).ShouldBeEmpty();
        ChangeTokens(grid, 40);
        Value(button, "Label.X").ShouldBe(16f);
    }

    [AvaloniaFact]
    public void SwitchingStates_ShowsEachStatesBakedValue()
    {
        using VariableGridHarness grid = CreateGrid();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        StateSaveCategory category = grid.Project.AddCategory(button, "Look");
        StateSave big = grid.Project.AddState(button, category, "Big");
        grid.Select(button);
        grid.Select(big);
        grid.Select(label);
        grid.TypeLinesAndApply("VariableReferences", "X = {Brand:spacing.md} * 2");

        grid.Select(button.DefaultState);
        grid.Select(label);
        grid.Member("X").Value.ShouldNotBe(32f);
        grid.Select(big);
        grid.Select(label);
        grid.Member("X").Value.ShouldBe(32f);
        grid.Member("X").DetailText.ShouldNotBeNull();
        grid.Member("X").DetailText!.ShouldContain("{Brand:spacing.md}");
    }

    // ---- D. structural edits ----

    [AvaloniaFact]
    public void RenamingAnInstanceNamedLikeTheAlias_DoesNotRewriteTokenReferences()
    {
        using VariableGridHarness grid = CreateGrid();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave brand = grid.Project.AddInstance(button, "Brand", "Text");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        grid.Select(button);
        grid.Select(label);
        grid.TypeLinesAndApply("VariableReferences", "X = {Brand:spacing.md}", "Y = Brand.Y");

        grid.Select(brand);
        grid.Dialogs.AnswerNextMessage(Gum.Services.Dialogs.MessageDialogResult.Affirmative);
        grid.TypeAndEnter("Name", "Logo");
        grid.Settle();

        Lines(button, "Label.VariableReferences").ShouldBe(new[] { "X = {Brand:spacing.md}", "Y = Logo.Y" });
    }

    [AvaloniaFact]
    public void RenamingAnInstanceNamedLikeATokenPathSegment_DoesNotRewriteTokenReferences()
    {
        using VariableGridHarness grid = CreateGrid();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave spacing = grid.Project.AddInstance(button, "spacing", "Text");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        grid.Select(button);
        grid.Select(label);
        grid.TypeLinesAndApply("VariableReferences", "X = {Brand:spacing.md}");

        grid.Select(spacing);
        grid.Dialogs.AnswerNextMessage(Gum.Services.Dialogs.MessageDialogResult.Affirmative);
        grid.TypeAndEnter("Name", "Gap");
        grid.Settle();

        Lines(button, "Label.VariableReferences").ShouldBe(new[] { "X = {Brand:spacing.md}" });
    }

    [AvaloniaFact]
    public void RenamingAComponentNamedLikeTheAlias_DoesNotRewriteTokenReferencesInOtherElements()
    {
        using VariableGridHarness grid = CreateGrid();
        ComponentSave brandComponent = grid.Project.AddComponent("Brand");
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        grid.Select(button);
        grid.Select(label);
        grid.TypeLinesAndApply("VariableReferences", "X = {Brand:spacing.md}");

        grid.Select(brandComponent);
        grid.Dialogs.AnswerNextMessage(Gum.Services.Dialogs.MessageDialogResult.Affirmative);
        grid.TypeAndEnter("Name", "Logo");
        grid.Settle();

        Lines(button, "Label.VariableReferences").ShouldBe(new[] { "X = {Brand:spacing.md}" });
    }

    [AvaloniaFact]
    public void RenamingTheBoundInstance_KeepsItsTokenBinding_AndItStillRebakes()
    {
        using VariableGridHarness grid = CreateGrid();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        grid.Select(button);
        grid.Select(label);
        grid.TypeLinesAndApply("VariableReferences", "X = {Brand:spacing.md}");

        grid.TypeAndEnter("Name", "Caption");
        grid.Settle();

        Lines(button, "Caption.VariableReferences").ShouldBe(new[] { "X = {Brand:spacing.md}" });
        ChangeTokens(grid, 50);
        Value(button, "Caption.X").ShouldBe(50f);
    }

    [AvaloniaFact]
    public void RenamingTheStateAndCategory_KeepsCategoryStateBindings_AndTheyRebake()
    {
        using VariableGridHarness grid = CreateGrid();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        StateSaveCategory category = grid.Project.AddCategory(button, "Look");
        StateSave big = grid.Project.AddState(button, category, "Big");
        grid.Select(button);
        grid.Select(big);
        grid.Select(label);
        grid.TypeLinesAndApply("VariableReferences", "X = {Brand:spacing.md}");

        IRenameLogic rename = TestAppBuilder.Services.GetRequiredService<IRenameLogic>();
        rename.RenameState(big, category, "Huge");
        grid.Settle();

        ChangeTokens(grid, 44);
        Value(button, "Label.X", button.Categories.Single().States.Single()).ShouldBe(44f);
    }

    [AvaloniaFact]
    public void CopyPastingABoundInstance_IntoAnotherElement_CarriesTheBinding_AndItRebakes()
    {
        using VariableGridHarness grid = CreateGrid();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        ComponentSave card = grid.Project.AddComponent("Card");
        grid.Select(button);
        grid.Select(label);
        grid.TypeLinesAndApply("VariableReferences", "X = {Brand:spacing.md}", "Color = {Brand:color.primary}");

        ICopyPasteLogic copyPaste = TestAppBuilder.Services.GetRequiredService<ICopyPasteLogic>();
        copyPaste.OnCopy(CopyType.InstanceOrElement);
        grid.Select(card);
        copyPaste.OnPaste(CopyType.InstanceOrElement);
        grid.Settle();

        card.Instances.Select(instance => instance.Name).ShouldContain("Label");
        Lines(card, "Label.VariableReferences").ShouldBe(new[] { "X = {Brand:spacing.md}", "Color = {Brand:color.primary}" });
        Value(card, "Label.X").ShouldBe(16f);

        ChangeTokens(grid, 12, "#00ff00");
        Value(card, "Label.X").ShouldBe(12f);
        Value(card, "Label.Green").ShouldBe(255);
    }

    [AvaloniaFact]
    public void CopyPastingABoundInstance_InTheSameElement_TheCopyKeepsTheBinding()
    {
        using VariableGridHarness grid = CreateGrid();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        grid.Select(button);
        grid.Select(label);
        grid.TypeLinesAndApply("VariableReferences", "X = {Brand:spacing.md}");

        ICopyPasteLogic copyPaste = TestAppBuilder.Services.GetRequiredService<ICopyPasteLogic>();
        copyPaste.OnCopy(CopyType.InstanceOrElement);
        copyPaste.OnPaste(CopyType.InstanceOrElement);
        grid.Settle();

        InstanceSave copy = button.Instances.Single(instance => instance.Name != "Label");
        Lines(button, copy.Name + ".VariableReferences").ShouldBe(new[] { "X = {Brand:spacing.md}" });
        ChangeTokens(grid, 7);
        Value(button, copy.Name + ".X").ShouldBe(7f);
    }

    [AvaloniaFact]
    public void CreatingAComponentFromABoundInstance_KeepsItsTokenBinding()
    {
        using VariableGridHarness grid = CreateGrid();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        grid.Select(button);
        grid.Select(label);
        grid.TypeLinesAndApply("VariableReferences", "X = {Brand:spacing.md}");

        ComponentSave extracted = TestAppBuilder.Services.GetRequiredService<ICopyPasteLogic>()
            .CreateComponentFromInstance(label, "Caption", replaceWithInstance: true);
        grid.Settle();

        List<string> all = grid.Project.Project.AllElements.SelectMany(element => element.AllStates)
            .SelectMany(state => state.VariableLists).Where(list => list.GetRootName() == "VariableReferences")
            .SelectMany(list => list.ValueAsIList.Cast<string>()).ToList();
        all.ShouldContain(line => line.Contains("{Brand:spacing.md}"), "the token binding was dropped as a reference reading outside the moved instances");
    }

    [AvaloniaFact]
    public void RenamingAStateNamedLikeTheAlias_DoesNotRewriteTokenReferences()
    {
        using VariableGridHarness grid = CreateGrid();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        StateSaveCategory category = grid.Project.AddCategory(button, "Look");
        StateSave brandState = grid.Project.AddState(button, category, "Brand");
        grid.Select(button);
        grid.Select(label);
        grid.TypeLinesAndApply("VariableReferences", "X = {Brand:spacing.md}");

        TestAppBuilder.Services.GetRequiredService<IRenameLogic>().RenameState(brandState, category, "Branded");
        grid.Settle();

        Lines(button, "Label.VariableReferences").ShouldBe(new[] { "X = {Brand:spacing.md}" });
    }

    [AvaloniaFact]
    public void RenamingAnInstanceLikeTheTokenSegment_ThenUndo_RestoresTheTokenLine()
    {
        using VariableGridHarness grid = CreateGrid();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave color = grid.Project.AddInstance(button, "color", "Text");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        grid.Select(button);
        grid.Select(label);
        grid.TypeLinesAndApply("VariableReferences", "Color = {Brand:color.primary}");

        grid.Select(color);
        grid.Dialogs.AnswerNextMessage(Gum.Services.Dialogs.MessageDialogResult.Affirmative);
        grid.TypeAndEnter("Name", "Swatch");
        grid.Settle();
        grid.Undo();

        Lines(grid.SelectedState.SelectedElement!, "Label.VariableReferences").ShouldBe(new[] { "Color = {Brand:color.primary}" });
    }

    [AvaloniaFact]
    public void ChangingBoundInstanceBaseType_AndParent_KeepsBindingAndRebakes()
    {
        using VariableGridHarness grid = CreateGrid();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave panel = grid.Project.AddInstance(button, "Panel", "Container");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        grid.Select(button);
        grid.Select(label);
        grid.TypeLinesAndApply("VariableReferences", "X = {Brand:spacing.md}");

        grid.PickComboItem("Parent", "Panel");
        grid.PickComboItem("BaseType", "Sprite");
        grid.Settle();

        Lines(button, "Label.VariableReferences").ShouldBe(new[] { "X = {Brand:spacing.md}" });
        ChangeTokens(grid, 33);
        Value(button, "Label.X").ShouldBe(33f);
    }

    [AvaloniaFact]
    public void DeletingABoundCategoryState_RebakeDoesNotFail()
    {
        using VariableGridHarness grid = CreateGrid();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        StateSaveCategory category = grid.Project.AddCategory(button, "Look");
        StateSave big = grid.Project.AddState(button, category, "Big");
        grid.Select(button);
        grid.Select(big);
        grid.Select(label);
        grid.TypeLinesAndApply("VariableReferences", "X = {Brand:spacing.md}");

        grid.Dialogs.AnswerNextMessage(Gum.Services.Dialogs.MessageDialogResult.Affirmative);
        grid.Dialogs.AnswerNextMessage(Gum.Services.Dialogs.MessageDialogResult.Affirmative);
        TestAppBuilder.Services.GetRequiredService<Gum.Commands.IEditCommands>().AskToDeleteState(big, button);
        grid.Settle();
        ChangeTokens(grid, 5);

        Gum.ProjectServices.DesignTokenReapplier.FindElementsWithTokenRows(grid.Project.Project).ShouldBeEmpty();
        grid.Undo();
        StateSave restored = ((ElementSave)grid.Project.Project.Components.Single(component => component.Name == "Button")).Categories.Single().States.Single();
        restored.GetVariableSave("Label.X")!.Value.ShouldBe(5f, "restored with the current token value");
        Lines(button, "Label.VariableReferences", restored).ShouldBe(new[] { "X = {Brand:spacing.md}" });
        ChangeTokens(grid, 6);
        restored = grid.Project.Project.Components.Single(component => component.Name == "Button").Categories.Single().States.Single();
        restored.GetVariableSave("Label.X")!.Value.ShouldBe(6f);
    }

    [AvaloniaFact]
    public void ChangingTheTokenFilePathInTheGumx_ThenSaveReload_BakesFromTheNewFile()
    {
        using VariableGridHarness grid = CreateGrid();
        File.WriteAllText(Path.Combine(grid.Project.ProjectFolder, "Other.tokens.json"), TokenJson(70));
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        grid.Select(button);
        grid.Select(label);
        grid.TypeLinesAndApply("VariableReferences", "X = {Brand:spacing.md}");

        grid.Project.Project.DesignTokenFiles.Single().Path = "Other.tokens.json";
        grid.Project.SaveAndReload();

        ComponentSave reloaded = grid.Project.Project.Components.Single(component => component.Name == "Button");
        Value(reloaded, "Label.X").ShouldBe(70f);
    }

    [AvaloniaFact]
    public void DuplicatingABoundElement_TheDuplicateRebakes()
    {
        using VariableGridHarness grid = CreateGrid();
        ComponentSave button = grid.Project.AddComponent("Button");
        grid.Select(button);
        grid.TypeLinesAndApply("VariableReferences", "Width = {Brand:spacing.md} * 10");

        TestAppBuilder.Services.GetRequiredService<ICopyPasteLogic>().OnDuplicate(CopyType.InstanceOrElement);
        grid.Settle();

        ComponentSave copy = grid.Project.Project.Components.Single(component => component.Name != "Button");
        Lines(copy, "VariableReferences").ShouldBe(new[] { "Width = {Brand:spacing.md} * 10" });
        ChangeTokens(grid, 2);
        Value(copy, "Width").ShouldBe(20f);
    }

    [AvaloniaFact]
    public void DeletingTheBoundInstance_RemovesItsReferenceLines_AndRebakeDoesNotRecreateThem()
    {
        using VariableGridHarness grid = CreateGrid();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        StateSaveCategory category = grid.Project.AddCategory(button, "Look");
        StateSave big = grid.Project.AddState(button, category, "Big");
        grid.Select(button);
        grid.Select(big);
        grid.Select(label);
        grid.TypeLinesAndApply("VariableReferences", "X = {Brand:spacing.md}");

        TestAppBuilder.Services.GetRequiredService<IDeleteLogic>().RemoveInstance(label, button);
        grid.Settle();
        ChangeTokens(grid, 9);

        big.Variables.Where(variable => variable.Name.StartsWith("Label.")).ShouldBeEmpty();
        big.VariableLists.Where(list => list.Name.StartsWith("Label.")).ShouldBeEmpty();
    }

    // Typing a row that reads the default alias of an unlisted *.tokens.json in the project folder adds the file, as
    // picking a token from it does: the row bakes, and one undo removes both the row and the file.
    [AvaloniaFact]
    public void TypingARowReadingAnUnlistedTokenFile_AddsTheFile_InTheSameUndoStep()
    {
        using VariableGridHarness grid = CreateGrid();
        File.WriteAllText(Path.Combine(grid.Project.ProjectFolder, "Theme.tokens.json"), TokenJson(md: 7));
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        grid.Select(button);
        grid.Select(label);

        grid.TypeLinesAndApply("VariableReferences", "X = {Theme:spacing.md}");

        grid.Project.Project.DesignTokenFiles.ShouldContain(file => file.Alias == "Theme" && file.Path == "Theme.tokens.json");
        Value(button, "Label.X").ShouldBe(7f);
        Errors(grid, button).ShouldBeEmpty();

        grid.Undo();

        grid.Project.Project.DesignTokenFiles.ShouldNotContain(file => file.Alias == "Theme");
        Lines(button, "Label.VariableReferences").ShouldNotContain("X = {Theme:spacing.md}");
    }

    [AvaloniaFact]
    public void TwoListedFilesWithTheSameAlias_IsReportedAsAnError()
    {
        using VariableGridHarness grid = CreateGrid();
        File.WriteAllText(Path.Combine(grid.Project.ProjectFolder, "Other.tokens.json"), TokenJson(99, "#000000"));
        grid.Project.Project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Brand", Path = "Other.tokens.json" });
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        grid.Select(button);
        grid.Select(label);
        grid.TypeLinesAndApply("VariableReferences", "X = {Brand:spacing.md}");

        Errors(grid, button).ShouldNotBeEmpty("a second file listed under the alias Brand is ignored with no error");
    }

    [AvaloniaFact]
    public void RenamingTheAliasInTheGumx_MarksBoundRowsAsErrors()
    {
        using VariableGridHarness grid = CreateGrid();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        grid.Select(button);
        grid.Select(label);
        grid.TypeLinesAndApply("VariableReferences", "X = {Brand:spacing.md}");

        grid.Project.Project.DesignTokenFiles.Single().Alias = "Theme";
        Errors(grid, button).ShouldNotBeEmpty();
    }

    private static global::Avalonia.Controls.MenuFlyout OpenChipMenu(VariableGridHarness grid, string memberName)
    {
        global::Avalonia.Controls.Control row = grid.Row(memberName);
        row.BringIntoView();
        grid.Settle();
        grid.Input.Hover(row.TranslatePoint(new global::Avalonia.Point(row.Bounds.Width / 2, row.Bounds.Height / 2), grid.Input.Window)!.Value);
        global::Avalonia.Controls.Grid frame = global::Avalonia.VisualTree.VisualExtensions.GetVisualAncestors(row).OfType<global::Avalonia.Controls.Grid>().First();
        // A bound row opens the menu from its box (it has no chip), an unbound one from the chip.
        global::Avalonia.Controls.Border host = frame.Children.OfType<global::Avalonia.Controls.Border>()
            .Single(border => border.Classes.Contains(Gum.Avalonia.Plugins.VariableGrid.DesignTokenChip.BoundBoxClass));
        global::Avalonia.Controls.Control anchor = host.IsVisible ? host : frame.Children.OfType<global::Avalonia.Controls.Border>()
            .Single(border => border.Classes.Contains(Gum.Avalonia.Plugins.VariableGrid.DesignTokenChip.ChipClass));
        global::Avalonia.Controls.Control target = host.IsVisible ? (global::Avalonia.Controls.Control)host.Child! : anchor;
        grid.Input.ClickAt(target.TranslatePoint(new global::Avalonia.Point(host.IsVisible ? 8 : target.Bounds.Width / 2, target.Bounds.Height / 2), grid.Input.Window)!.Value);
        return (global::Avalonia.Controls.MenuFlyout)global::Avalonia.Controls.Primitives.FlyoutBase.GetAttachedFlyout(anchor)!;
    }

    private static void PickChip(VariableGridHarness grid, string memberName, string header)
    {
        global::Avalonia.Controls.MenuFlyout menu = OpenChipMenu(grid, memberName);
        global::Avalonia.Controls.MenuItem item = menu.Items.OfType<global::Avalonia.Controls.MenuItem>()
            .SelectMany(i => new[] { i }.Concat(i.ItemsSource?.OfType<global::Avalonia.Controls.MenuItem>() ?? Enumerable.Empty<global::Avalonia.Controls.MenuItem>()))
            .First(i => i.Header is global::Avalonia.Controls.Control control && Equals(control.Tag, header)
                || Equals(i.Header, header));
        item.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(global::Avalonia.Controls.MenuItem.ClickEvent));
        menu.Hide();
        grid.Settle();
    }

    [AvaloniaFact]
    public void ChipBindAndUnbind_InACategoryState_TouchOnlyThatState_AndUndoRedoRoundTrips()
    {
        using VariableGridHarness grid = CreateGrid();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        StateSaveCategory category = grid.Project.AddCategory(button, "Look");
        StateSave big = grid.Project.AddState(button, category, "Big");
        grid.Select(button);
        grid.Select(label);
        grid.TypeLinesAndApply("VariableReferences", "X = {Brand:spacing.md}");
        grid.Select(big);
        grid.Select(label);

        PickChip(grid, "Color", "primary");
        ElementSave element = grid.SelectedState.SelectedElement!;
        StateSave bigNow = element.Categories.Single().States.Single();
        Lines(element, "Label.VariableReferences", bigNow).ShouldBe(new[] { "Color = {Brand:color.primary}" });
        Lines(element, "Label.VariableReferences").ShouldBe(new[] { "X = {Brand:spacing.md}" });

        // The bound box's detach icon removes the token (#8996).
        global::Avalonia.Controls.Border boundBox = global::Avalonia.VisualTree.VisualExtensions.GetVisualAncestors(grid.Row("Color"))
            .OfType<global::Avalonia.Controls.Grid>().First().Children.OfType<global::Avalonia.Controls.Border>()
            .Single(border => border.Classes.Contains(Gum.Avalonia.Plugins.VariableGrid.DesignTokenChip.BoundBoxClass));
        global::Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(boundBox).OfType<global::Avalonia.Controls.Button>()
            .Single(button => button.Classes.Contains(Gum.Avalonia.Plugins.VariableGrid.DesignTokenChip.DetachClass))
            .RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(global::Avalonia.Controls.Button.ClickEvent));
        grid.Settle();
        element = grid.SelectedState.SelectedElement!;
        bigNow = element.Categories.Single().States.Single();
        Lines(element, "Label.VariableReferences", bigNow).ShouldBeEmpty();
        Lines(element, "Label.VariableReferences").ShouldBe(new[] { "X = {Brand:spacing.md}" });

        grid.Undo();
        element = grid.SelectedState.SelectedElement!;
        Lines(element, "Label.VariableReferences", element.Categories.Single().States.Single()).ShouldBe(new[] { "Color = {Brand:color.primary}" });
        grid.Redo();
        element = grid.SelectedState.SelectedElement!;
        Lines(element, "Label.VariableReferences", element.Categories.Single().States.Single()).ShouldBeEmpty();
        Lines(element, "Label.VariableReferences").ShouldBe(new[] { "X = {Brand:spacing.md}" });
    }

    // ---- A. full kind x location: all four kinds on one list, bound, re-baked, saved and reloaded ----

    private static readonly string[] AllKinds =
    {
        "X = {Brand:spacing.md}",
        "Color = {Brand:color.primary}",
        "Typography = {Brand:type.body}",
        "Y = {Brand:spacing.md} * 2",
    };

    private static void CheckKinds(ElementSave element, string prefix, StateSave state, float md, int red, int blue, int fontSize)
    {
        List<string> wrong = new List<string>();
        void Expect(string name, object expected)
        {
            object? actual = state.GetVariableSave(prefix + name)?.Value;
            if (!Equals(actual, expected)) wrong.Add($"{prefix}{name}: expected {expected}, was {actual ?? "null"}");
        }
        Expect("X", md);
        Expect("Y", md * 2);
        Expect("Red", red);
        Expect("Blue", blue);
        Expect("FontSize", fontSize);
        Expect("IsBold", true);
        Expect("Font", "Arial");
        wrong.ShouldBeEmpty($"{element.Name} state {state.Name}");
    }

    private static void BindAllKinds_RebakeAndReload(VariableGridHarness grid, Func<ElementSave> owner, string prefix, Func<ElementSave, StateSave> state)
    {
        grid.TypeLinesAndApply("VariableReferences", AllKinds);
        CheckKinds(owner(), prefix, state(owner()), 16f, 0x33, 0xff, 20);

        ChangeTokens(grid, 10, "#ff0000", 30);
        CheckKinds(owner(), prefix, state(owner()), 10f, 0xff, 0, 30);

        File.WriteAllText(TokenPath(grid), TokenJson(12, "#0000ff", 40));
        grid.Project.SaveAndReload();
        CheckKinds(owner(), prefix, state(owner()), 12f, 0, 0xff, 40);
    }

    private static ElementSave Named(VariableGridHarness grid, string name) => grid.Project.Project.AllElements.Single(element => element.Name == name);

    private static StateSave Big(ElementSave element) => element.Categories.Single().States.Single();

    [AvaloniaFact]
    public void AllKinds_OnElementDefaultState()
    {
        using VariableGridHarness grid = CreateGrid();
        ComponentSave label = grid.Project.AddComponent("Label", "Text");
        grid.Select(label);
        BindAllKinds_RebakeAndReload(grid, () => Named(grid, "Label"), "", element => element.DefaultState);
    }

    [AvaloniaFact]
    public void AllKinds_OnElementCategoryState()
    {
        using VariableGridHarness grid = CreateGrid();
        ComponentSave label = grid.Project.AddComponent("Label", "Text");
        StateSave big = grid.Project.AddState(label, grid.Project.AddCategory(label, "Look"), "Big");
        grid.Select(label);
        grid.Select(big);
        BindAllKinds_RebakeAndReload(grid, () => Named(grid, "Label"), "", Big);
        Named(grid, "Label").DefaultState.GetVariableSave("FontSize")?.Value.ShouldNotBe(40);
    }

    [AvaloniaFact]
    public void AllKinds_OnInstanceDefaultState()
    {
        using VariableGridHarness grid = CreateGrid();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave text = grid.Project.AddInstance(button, "Caption", "Text");
        grid.Select(button);
        grid.Select(text);
        BindAllKinds_RebakeAndReload(grid, () => Named(grid, "Button"), "Caption.", element => element.DefaultState);
    }

    [AvaloniaFact]
    public void AllKinds_OnInstanceCategoryState()
    {
        using VariableGridHarness grid = CreateGrid();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave text = grid.Project.AddInstance(button, "Caption", "Text");
        StateSave big = grid.Project.AddState(button, grid.Project.AddCategory(button, "Look"), "Big");
        grid.Select(button);
        grid.Select(big);
        grid.Select(text);
        BindAllKinds_RebakeAndReload(grid, () => Named(grid, "Button"), "Caption.", Big);
    }

    [AvaloniaFact]
    public void AllKinds_OnAScreensComponentInstance()
    {
        using VariableGridHarness grid = CreateGrid();
        grid.Project.AddComponent("Label", "Text");
        ScreenSave screen = grid.Project.AddScreen("Main");
        InstanceSave title = grid.Project.AddInstance(screen, "Title", "Label");
        grid.Select(screen);
        grid.Select(title);
        BindAllKinds_RebakeAndReload(grid, () => Named(grid, "Main"), "Title.", element => element.DefaultState);
    }

    [AvaloniaFact]
    public void AllKinds_OnADerivedComponent()
    {
        using VariableGridHarness grid = CreateGrid();
        grid.Project.AddComponent("Label", "Text");
        ComponentSave fancy = grid.Project.AddComponent("FancyLabel", "Label");
        grid.Select(fancy);
        BindAllKinds_RebakeAndReload(grid, () => Named(grid, "FancyLabel"), "", element => element.DefaultState);
    }

    [AvaloniaFact]
    public void BaseComponentBinding_ReachesTheDerivedComponent_AfterRebake()
    {
        using VariableGridHarness grid = CreateGrid();
        ComponentSave label = grid.Project.AddComponent("Label", "Text");
        grid.Project.AddComponent("FancyLabel", "Label");
        grid.Select(label);
        grid.TypeLinesAndApply("VariableReferences", "Width = {Brand:spacing.md}");
        ChangeTokens(grid, 21);

        grid.Select(Named(grid, "FancyLabel"));
        grid.Member("Width").Value.ShouldBe(21f);
    }

    [AvaloniaFact]
    public void TypedEditOnABoundCategoryStateRow_LeavesTheDefaultStateAlone_AndTheNextRebakeRestoresTheToken()
    {
        using VariableGridHarness grid = CreateGrid();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        StateSave big = grid.Project.AddState(button, grid.Project.AddCategory(button, "Look"), "Big");
        grid.Select(button);
        grid.Select(label);
        grid.TypeLinesAndApply("VariableReferences", "X = {Brand:spacing.md}");
        grid.Select(big);
        grid.Select(label);
        grid.TypeLinesAndApply("VariableReferences", "X = {Brand:spacing.md} * 3");

        grid.TypeAndEnter("X", "99");
        ElementSave element = Named(grid, "Button");
        object? typed = Value(element, "Label.X", Big(element));
        Value(element, "Label.X").ShouldBe(16f);
        Lines(element, "Label.VariableReferences").ShouldBe(new[] { "X = {Brand:spacing.md}" });

        ChangeTokens(grid, 5);
        element = Named(grid, "Button");
        Value(element, "Label.X", Big(element)).ShouldBe(15f, $"typed value was {typed}");
        Value(element, "Label.X").ShouldBe(5f);
    }
}
