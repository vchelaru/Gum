using System.Text.Json;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Dialogs;
using Gum.Managers;
using Gum.ProjectServices;
using Gum.ProjectServices.Editing;
using Gum.Services;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// #9598: Create Component with Replace on a container that derived components and screens use keeps what they have for
/// it, shows in their trees at once, and writes the files <c>gumcli edit extractToComponent</c> writes.
/// </summary>
[Trait("Category", "EndToEnd")]
public class CreateComponentReplaceScenarioTests
{
    private static T Get<T>() where T : notnull => TestAppBuilder.Services.GetRequiredService<T>();

    private static ComponentSave AddDerived(ProjectTreeHarness tree, string name, string baseType)
    {
        ComponentSave derived = tree.Project.AddComponent(name, baseType);
        Get<IInheritanceSync>().ReplaceInheritedInstances(derived);
        return derived;
    }

    private static void AddIn(ProjectTreeHarness tree, ComponentSave element, string name, string type, string? parent)
    {
        tree.Project.AddInstance(element, name, type);
        if (parent != null)
        {
            element.GetDefaultStateOrThrow().SetValue(name + ".Parent", parent, "string");
        }
    }

    private static void AddReference(StateSave state, string instance, string line)
    {
        VariableListSave<string> references = new VariableListSave<string> { Name = instance + ".VariableReferences", Type = "string" };
        references.Value.Add(line);
        state.VariableLists.Add(references);
    }

    // Card <- Derived <- Deep. Card's Box, a Frame, holds Kid in its Slot and Side. Game sets values through its instances.
    private static ComponentSave BuildProject(ProjectTreeHarness tree)
    {
        ComponentSave frame = tree.Project.AddComponent("Frame");
        AddIn(tree, frame, "Slot", "Container", null);
        ComponentSave card = tree.Project.AddComponent("Card");
        AddIn(tree, card, "Outer", "Container", null);
        AddIn(tree, card, "Box", "Frame", "Outer");
        AddIn(tree, card, "Kid", "Container", "Box.Slot");
        AddIn(tree, card, "Side", "Sprite", "Box");
        AddIn(tree, card, "Last", "Sprite", "Outer");
        StateSave cardState = card.GetDefaultStateOrThrow();
        cardState.SetValue("Box.X", 3f, "float");
        cardState.SetValue("Kid.X", 4f, "float");
        cardState.SetValue("Kid.Height", 41f, "float");
        cardState.SetValue("Side.X", 6f, "float");
        cardState.SetValue("Last.X", 6f, "float");
        AddReference(cardState, "Last", "X = Side.X");
        cardState.SetValue("Box.Height", 42f, "float");
        Get<IExposeVariableService>().ExposeVariable(card.GetInstance("Box")!, "Height", "BoxHeight").Succeeded.ShouldBeTrue();
        Get<IExposeVariableService>().ExposeVariable(card.GetInstance("Kid")!, "Height", "KidHeight").Succeeded.ShouldBeTrue();
        StateSaveCategory looks = tree.Project.AddCategory(card, "Looks");
        tree.Project.AddState(card, looks, "Wide").SetValue("Box.Width", 80f, "float");

        ComponentSave derived = AddDerived(tree, "Derived", "Card");
        AddIn(tree, derived, "Icon", "Sprite", "Box");
        AddIn(tree, derived, "Pinned", "Sprite", "Box.Slot");
        AddIn(tree, derived, "InKid", "Sprite", "Kid");
        derived.GetDefaultStateOrThrow().SetValue("Box.X", 12f, "float");
        derived.GetDefaultStateOrThrow().SetValue("Icon.X", 4f, "float");
        AddReference(derived.GetDefaultStateOrThrow(), "Icon", "X = Kid.X");
        ComponentSave deep = AddDerived(tree, "Deep", "Derived");
        AddIn(tree, deep, "Leaf", "Sprite", "Box");

        ScreenSave game = tree.Project.AddScreen("Game");
        foreach (string type in new[] { "Card", "Derived", "Deep" })
        {
            tree.Project.AddInstance(game, type + "Inst", type);
            StateSave state = game.GetDefaultStateOrThrow();
            state.SetValue(type + "Inst.Box.Y", 44f, "float");
            state.SetValue(type + "Inst.Kid.X", 45f, "float");
            state.SetValue(type + "Inst.BoxHeight", 46f, "float");
            state.SetValue(type + "Inst.KidHeight", 47f, "float");
        }
        tree.SaveAll();
        tree.TreeManager.RefreshUi();
        tree.Input.Layout();
        return card;
    }

    private static void CreateComponent(ProjectTreeHarness tree, InstanceSave instance, bool replace)
    {
        tree.Dialogs.AnswerNext<CreateComponentDialogViewModel>(dialog =>
        {
            dialog.Value = "BoxPart";
            dialog.IsCheckboxChecked = replace;
            return true;
        });
        tree.RightClick(tree.NodeFor(instance));
        tree.PickMenu("Create Component");
    }

    private static ElementSave Saved(ProjectTreeHarness tree, string name)
    {
        GumProjectSave saved = GumProjectSave.Load(tree.Project.ProjectFilePath, out GumLoadResult _)!;
        return saved.AllElements.Single(item => item.Name == name);
    }

    private static void TreeShouldShowTheFiles(ProjectTreeHarness tree) =>
        ProjectOracles.AssertTreeMatchesSavedProject(tree.TreeManager, tree.Project.ProjectFilePath);

    [AvaloniaFact]
    public void Replace_KeepsWhatOthersHaveForTheContainer_AndUndoesAndRedoesAsOneStep()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave card = BuildProject(tree);
        ProjectFileSnapshot before = tree.SnapshotFiles();
        int steps = tree.UndoManager.History.UndoIndex;

        CreateComponent(tree, card.GetInstance("Box")!, replace: true);

        StateSave game = Saved(tree, "Game").GetDefaultStateOrThrow();
        foreach (string instance in new[] { "CardInst", "DerivedInst", "DeepInst" })
        {
            game.GetValue(instance + ".Box.Y").ShouldBe(44f);
            game.GetValue(instance + ".BoxHeight").ShouldBe(46f);
            game.GetValue(instance + ".KidHeight").ShouldBe(47f);
            game.GetVariableSave(instance + ".Kid.X").ShouldBeNull("Kid is no longer in Card");
        }
        Saved(tree, "BoxPart").Instances.Select(item => (item.Name, item.DefinedByBase))
            .ShouldBe(new[] { ("Slot", true), ("Kid", false), ("Side", false) });
        Saved(tree, "BoxPart").GetDefaultStateOrThrow().GetValue("Kid.Parent").ShouldBe("Slot");
        StateSave derived = Saved(tree, "Derived").GetDefaultStateOrThrow();
        derived.GetValue("Box.X").ShouldBe(12f);
        derived.GetValue("Icon.Parent").ShouldBe("Box");
        derived.GetValue("Pinned.Parent").ShouldBe("Box.Slot");
        derived.GetValue("InKid.Parent").ShouldBe("Box.Slot");
        Saved(tree, "Deep").GetDefaultStateOrThrow().GetValue("Leaf.Parent").ShouldBe("Box");
        TreeShouldShowTheFiles(tree);

        ProjectFileSnapshot after = tree.SnapshotFiles();
        (tree.UndoManager.History.UndoIndex - steps).ShouldBe(1);
        for (int round = 1; round <= 2; round++)
        {
            tree.Undo();
            tree.SnapshotFiles().ShouldMatch(before, $"after undo {round}");
            TreeShouldShowTheFiles(tree);
            tree.Redo();
            tree.SnapshotFiles().ShouldMatch(after, $"after redo {round}");
            TreeShouldShowTheFiles(tree);
        }
        tree.AssertOracles();
    }

    [AvaloniaTheory]
    [InlineData("Box", true)]
    [InlineData("Box", false)]
    [InlineData("Outer", true)]
    public void CreateComponent_WritesTheFilesGumcliWrites(string instance, bool replace)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave card = BuildProject(tree);

        CreateComponent(tree, card.GetInstance(instance)!, replace);
        ProjectFileSnapshot byTheTool = tree.SnapshotFiles();
        tree.Undo();
        GumcliExtract(tree, instance, replace);

        tree.SnapshotFiles().ShouldMatch(byTheTool, "gumcli edit extractToComponent against the tool");
    }

    // The order is the draw order: Frame's background stays under Kid. The gumcli result is in EditInheritanceSyncTests.
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheNewComponent_HasInheritedInstancesBeforeTheMovedOnes(bool replace)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave frame = tree.Project.AddComponent("Frame");
        AddIn(tree, frame, "Back", "Rectangle", null);
        AddIn(tree, frame, "Slot", "Container", null);
        ComponentSave card = tree.Project.AddComponent("Card");
        AddIn(tree, card, "Box", "Frame", null);
        AddIn(tree, card, "Kid", "Rectangle", "Box");
        tree.SaveAll();
        tree.TreeManager.RefreshUi();
        ProjectFileSnapshot before = tree.SnapshotFiles();

        CreateComponent(tree, card.GetInstance("Box")!, replace);

        string[] expected = { "Back", "Slot", "Kid" };
        Saved(tree, "BoxPart").Instances.Select(item => item.Name).ShouldBe(expected);
        TreeShouldShowTheFiles(tree);
        ProjectFileSnapshot after = tree.SnapshotFiles();
        tree.Undo();
        tree.SnapshotFiles().ShouldMatch(before, "after undo");
        tree.Redo();
        Saved(tree, "BoxPart").Instances.Select(item => item.Name).ShouldBe(expected);
        tree.SnapshotFiles().ShouldMatch(after, "after redo");
        tree.AssertOracles();
    }

    // The gumcli result is in EditInheritanceSyncTests.
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheNewComponent_HasTheMovedInstancesInTheOrderOfTheSource(bool replace)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave card = tree.Project.AddComponent("Card");
        AddIn(tree, card, "Box", "Container", null);
        AddIn(tree, card, "Panel", "Container", "Box");
        AddIn(tree, card, "Icon", "Rectangle", "Box");
        AddIn(tree, card, "Zed", "Rectangle", "Panel");
        AddIn(tree, card, "Badge", "Rectangle", "Panel");
        tree.SaveAll();
        // A loaded element has its variables sorted by name, the Parent ones included.
        tree.Project.SaveAndReload();
        tree.TreeManager.RefreshUi();
        card = tree.Project.Project.Components.Single(item => item.Name == "Card");

        CreateComponent(tree, card.GetInstance("Box")!, replace);

        Saved(tree, "BoxPart").Instances.Select(item => item.Name).ShouldBe(new[] { "Panel", "Icon", "Zed", "Badge" });
        TreeShouldShowTheFiles(tree);
    }

    [AvaloniaFact]
    public void Replace_DropsAKeyframeThatPlaysAnAnimationOfTheContainer_AndUndoRestoresIt()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave frame = tree.Project.AddComponent("Frame");
        tree.Project.AddState(frame, tree.Project.AddCategory(frame, "Turns"), "One").SetValue("Width", 5f, "float");
        AnimationFixtures.Write(tree.Project, frame, "Spin", "Turns/One");
        ComponentSave card = tree.Project.AddComponent("Card");
        AddIn(tree, card, "Box", "Frame", null);
        AnimationFixtures.WriteSubAnimation(tree.Project, card, "Go", "Box.Spin");
        tree.SaveAll();
        tree.Project.SaveAndReload();
        tree.TreeManager.RefreshUi();
        card = tree.Project.Project.Components.Single(item => item.Name == "Card");
        ProjectFileSnapshot before = tree.SnapshotFiles();
        AnimationKeyframeErrors(tree).ShouldBeEmpty();

        CreateComponent(tree, card.GetInstance("Box")!, replace: true);

        AnimationKeyframeErrors(tree).ShouldBeEmpty();
        tree.Undo();
        tree.SnapshotFiles().ShouldMatch(before, "after undo");
        tree.Redo();
        AnimationKeyframeErrors(tree).ShouldBeEmpty();
    }

    // What gumcli check reports about keyframes in the saved files.
    private static List<string> AnimationKeyframeErrors(ProjectTreeHarness tree)
    {
        GumProjectSave saved = GumProjectSave.Load(tree.Project.ProjectFilePath, out GumLoadResult _)!;
        AnimationKeyframeErrorSource source = new AnimationKeyframeErrorSource(new FileElementAnimationsProvider());
        return saved.AllElements.SelectMany(item => source.GetErrors(item, saved)).Select(item => item.Message).ToList();
    }

    // Clashing is a child of Box, or in its Holder. The gumcli result is in EditInheritanceSyncTests (Gum.Cli.Tests).
    [AvaloniaTheory]
    [InlineData("Slot", "Box", true)]
    [InlineData("Slot", "Box", false)]
    [InlineData("Slot", "Holder", true)]
    [InlineData("slot", "Box", true)]
    public void AMovedInstanceNamedLikeAnInheritedOne_IsRefused_AndChangesNothing(string clashing, string parent, bool replace)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave frame = tree.Project.AddComponent("Frame");
        AddIn(tree, frame, "Slot", "Container", null);
        ComponentSave card = tree.Project.AddComponent("Card");
        AddIn(tree, card, "Box", "Frame", null);
        AddIn(tree, card, "Holder", "Container", "Box");
        AddIn(tree, card, clashing, "Sprite", parent);
        tree.SaveAll();
        tree.TreeManager.RefreshUi();
        ProjectFileSnapshot before = tree.SnapshotFiles();
        int steps = tree.UndoManager.History.Actions.Count;
        string? error = null;

        tree.Dialogs.AnswerNext<CreateComponentDialogViewModel>(dialog =>
        {
            dialog.IsCheckboxChecked = replace;
            dialog.Value = "BoxPart";
            dialog.OnAffirmative();
            error = dialog.Error;
            return false;
        });
        tree.RightClick(tree.NodeFor(card.GetInstance("Box")!));
        tree.PickMenu("Create Component");

        error.ShouldBe($"\"{clashing}\" has the name of an instance the new component inherits from \"Frame\". Rename it first.");
        tree.SnapshotFiles().ShouldMatch(before, "a refused Create Component");
        tree.UndoManager.History.Actions.Count.ShouldBe(steps);
        tree.AssertOracles();
    }

    // The service behind gumcli edit, on the tool's project.
    private static void GumcliExtract(ProjectTreeHarness tree, string instance, bool replace)
    {
        PendingAnimationEdits animations = new PendingAnimationEdits(new FileElementAnimationsProvider());
        ElementNameValidator nameValidator = new ElementNameValidator(animations);
        ProjectEditService service = ActivatorUtilities.CreateInstance<ProjectEditService>(TestAppBuilder.Services,
            nameValidator, new StateVariableWriter(), new DefaultTypeResolver(), new VariableClearLogic(),
            new AnimationEditOperations(new AnimationEditLogic(nameValidator), animations));
        string operation = JsonSerializer.Serialize(new { op = "extractToComponent", element = "Card", instance, name = "BoxPart", replace });
        ProjectEditResult result = service.Apply(tree.Project.Project, $$"""{ "version": 1, "operations": [ {{operation}} ] }""");
        result.Succeeded.ShouldBeTrue(result.Message);
        tree.SaveAll();
        // The operation runs outside the tool, which would reload the project.
        tree.TreeManager.RefreshUi();
    }

    // The tree of an inheriting component follows its base without a full refresh, which only Create Component ends with.
    [AvaloniaFact]
    public void ABaseContainerCutAndPastedBack_ShowsInTheTreeOfInheritingComponents_AsDoUndoAndRedo()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave card = tree.Project.AddComponent("Card");
        AddIn(tree, card, "Box", "Container", null);
        AddIn(tree, card, "Kid", "Container", "Box");
        ComponentSave derived = AddDerived(tree, "Derived", "Card");
        AddIn(tree, derived, "Icon", "Sprite", "Box");
        AddIn(tree, derived, "InKid", "Sprite", "Kid");
        tree.SaveAll();
        tree.TreeManager.RefreshUi();
        int steps = tree.UndoManager.History.UndoIndex;

        tree.Click(tree.NodeFor(card.GetInstance("Box")!));
        tree.Press(Key.X, PhysicalKey.X, RawInputModifiers.Control);
        TreeShouldShowTheFiles(tree);
        tree.Click(tree.NodeFor(card));
        tree.Press(Key.V, PhysicalKey.V, RawInputModifiers.Control);

        derived.Instances.Count.ShouldBe(4);
        TreeShouldShowTheFiles(tree);
        int made = tree.UndoManager.History.UndoIndex - steps;
        for (int i = 0; i < made; i++)
        {
            tree.Undo();
            TreeShouldShowTheFiles(tree);
        }
        for (int i = 0; i < made; i++)
        {
            tree.Redo();
            TreeShouldShowTheFiles(tree);
        }
    }
}
