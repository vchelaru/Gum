using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Dialogs;
using Gum.ProjectServices.Editing;
using Gum.Services.Dialogs;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// #9588: an instance in a base component does not get a name that a component deriving from it, at any depth, uses for
/// its own instance. A name Gum picks gets the next number, and a name the user chooses is refused.
/// </summary>
[Trait("Category", "EndToEnd")]
public class InstanceNamesUsedInDerivedScenarioTests
{
    // Card <- Derived <- Deep. Derived has its own Box, holding the inherited Leaf, and SpriteInstance. Deep has its own
    // SpriteInstance1, Leaf1 and OtherInstance. Sibling derives from Card too and has its own Mark, as Derived does.
    private static ProjectTreeHarness CreateProject()
    {
        ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave card = tree.Project.AddComponent("Card");
        tree.Project.AddInstance(card, "Leaf", "Container");
        ComponentSave derived = AddDerived(tree, "Derived", "Card");
        tree.Project.AddInstance(derived, "Box", "Container");
        tree.Project.AddInstance(derived, "SpriteInstance", "Sprite");
        tree.Project.AddInstance(derived, "Mark", "Sprite");
        derived.GetDefaultStateOrThrow().SetValue("Leaf.Parent", "Box", "string");
        ComponentSave deep = AddDerived(tree, "Deep", "Derived");
        tree.Project.AddInstance(deep, "SpriteInstance1", "Sprite");
        tree.Project.AddInstance(deep, "Leaf1", "Sprite");
        tree.Project.AddInstance(deep, "OtherInstance", "Sprite");
        ComponentSave sibling = AddDerived(tree, "Sibling", "Card");
        tree.Project.AddInstance(sibling, "Mark", "Sprite");
        ComponentSave other = tree.Project.AddComponent("Other");
        tree.Project.AddInstance(other, "Box", "Sprite");
        tree.SaveAll();
        tree.TreeManager.RefreshUi();
        tree.Click(tree.NodeFor(card));
        return tree;
    }

    private static ComponentSave AddDerived(ProjectTreeHarness tree, string name, string baseType)
    {
        ComponentSave derived = tree.Project.AddComponent(name, baseType);
        TestAppBuilder.Services.GetRequiredService<IInheritanceSync>().ReplaceInheritedInstances(derived);
        return derived;
    }

    private static ComponentSave Component(ProjectTreeHarness tree, string name) =>
        tree.Project.Project.Components.Single(item => item.Name == name);

    private static void Select(ProjectTreeHarness tree, string element, string instance) =>
        tree.Click(tree.NodeFor(Component(tree, element).GetInstance(instance)!));

    private static void Control(ProjectTreeHarness tree, Key key, PhysicalKey physicalKey) =>
        tree.Press(key, physicalKey, RawInputModifiers.Control);

    private static void PasteOn(ProjectTreeHarness tree, string element, string instance)
    {
        Select(tree, element, instance);
        Control(tree, Key.V, PhysicalKey.V);
    }

    [AvaloniaTheory]
    [InlineData("add", new[] { "SpriteInstance2" })]
    [InlineData("paste", new[] { "Box1", "Leaf2" })]
    [InlineData("duplicate", new[] { "Leaf2" })]
    [InlineData("drag", new[] { "Box1" })]
    [InlineData("drag a component", new[] { "OtherInstance1" })]
    [InlineData("cut and paste", new[] { "Box" })]
    public void ANameGumPicks_IsFreeInEveryDerivedComponent(string route, string[] expected)
    {
        using ProjectTreeHarness tree = CreateProject();
        ComponentSave card = Component(tree, "Card");
        ComponentSave derived = Component(tree, "Derived");
        ProjectFileSnapshot before = tree.SnapshotFiles();
        int steps = 1;

        switch (route)
        {
            case "add":
                tree.DropChipOn(ProjectTreeHarness.StandardChipData("Sprite"), tree.NodeFor(card), 0.5);
                break;
            case "paste":
                Select(tree, "Derived", "Box");
                Control(tree, Key.C, PhysicalKey.C);
                PasteOn(tree, "Card", "Leaf");
                break;
            case "duplicate":
                Select(tree, "Card", "Leaf");
                Control(tree, Key.D, PhysicalKey.D);
                break;
            case "drag":
                Select(tree, "Derived", "Box");
                tree.Drag(tree.NodeFor(derived.GetInstance("Box")!), tree.NodeFor(card.GetInstance("Leaf")!));
                break;
            case "drag a component":
                tree.Drag(tree.NodeFor(Component(tree, "Other")), tree.NodeFor(card));
                break;
            case "cut and paste":
                Select(tree, "Derived", "Box");
                Control(tree, Key.X, PhysicalKey.X);
                tree.Click(tree.NodeFor(card));
                Control(tree, Key.V, PhysicalKey.V);
                steps = 2;
                break;
        }

        void ShouldBeDone()
        {
            card.Instances.Select(item => item.Name).ShouldBe(expected.Append("Leaf"), ignoreOrder: true);
            foreach (string name in new[] { "Derived", "Deep", "Sibling" })
            {
                Component(tree, name).Instances.Where(item => expected.Contains(item.Name))
                    .Select(item => (item.Name, item.DefinedByBase)).ShouldBe(expected.Select(item => (item, true)), ignoreOrder: true, name);
            }
            if (route != "cut and paste")
            {
                derived.GetInstance("Box")!.DefinedByBase.ShouldBeFalse();
                (derived.GetDefaultStateOrThrow().GetValue("Box.Parent") as string).ShouldBeNullOrEmpty("Leaf is in Box");
            }
        }

        ShouldBeDone();
        ProjectFileSnapshot after = tree.SnapshotFiles();
        for (int i = 0; i < steps; i++)
        {
            tree.Undo();
        }
        tree.SnapshotFiles().ShouldMatch(before, "after undo");
        for (int i = 0; i < steps; i++)
        {
            tree.Redo();
        }
        tree.SnapshotFiles().ShouldMatch(after, "after redo");
        ShouldBeDone();
        tree.AssertOracles();
    }

    [AvaloniaTheory]
    [InlineData("rename in the grid", "Derived", "Box")]
    [InlineData("rename in the grid", "Deep", "Leaf1")]
    [InlineData("add to base", "Sibling", "Mark")]
    [InlineData("base type", "Derived", "Box")]
    public void ANameTheUserChooses_IsRefused(string route, string owner, string name)
    {
        using ProjectTreeHarness tree = CreateProject();
        ProjectFileSnapshot before = tree.SnapshotFiles();
        int steps = tree.UndoManager.History.UndoIndex;
        tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);

        switch (route)
        {
            case "rename in the grid":
                Select(tree, "Card", "Leaf");
                tree.Grid.TypeAndEnter("Name", name);
                break;
            case "add to base":
                Select(tree, "Derived", name);
                tree.RightClick(tree.NodeFor(Component(tree, "Derived").GetInstance(name)!));
                tree.PickMenu($"Add \"{name}\" to base");
                break;
            case "base type":
                tree.Click(tree.NodeFor(Component(tree, "Derived")));
                tree.Grid.PickComboItem("BaseType", "Other");
                break;
        }

        tree.Dialogs.Messages.ShouldContain($"\"{owner}\" already has an instance named \"{name}\"");
        Component(tree, "Card").Instances.Select(item => item.Name).ShouldBe(new[] { "Leaf" });
        Component(tree, "Derived").BaseType.ShouldBe("Card");
        Component(tree, "Derived").GetInstance(name)?.DefinedByBase.ShouldBeFalse();
        tree.SnapshotFiles().ShouldMatch(before, "a refused name writes nothing");
        tree.UndoManager.History.UndoIndex.ShouldBe(steps);
        tree.AssertOracles();
    }

    // A project saved before the check: Card has a Box too, hidden by Derived's own in Derived and Deep.
    [AvaloniaTheory]
    [InlineData("delete")]
    [InlineData("delete several")]
    [InlineData("cut")]
    [InlineData("rename")]
    [InlineData("create component")]
    public void ClearingTheClashInTheDerivedComponent_InheritsTheBasesInstanceAtOnce(string route)
    {
        using ProjectTreeHarness tree = CreateProject();
        ComponentSave card = Component(tree, "Card");
        card.Instances.Insert(0, new InstanceSave { Name = "Box", BaseType = "Sprite", ParentContainer = card });
        ComponentSave derived = Component(tree, "Derived");
        // More than one state, because a rename is announced once per state.
        StateSaveCategory category = new StateSaveCategory { Name = "Look" };
        category.States.Add(new StateSave { Name = "Wide", ParentContainer = derived });
        category.States[0].SetValue("Box.Width", 77f, "float");
        derived.Categories.Add(category);
        derived.GetDefaultStateOrThrow().SetValue("Box.X", 12f, "float");
        Component(tree, "Deep").GetDefaultStateOrThrow().SetValue("Box.X", 34f, "float");
        tree.SaveAll();
        tree.Project.SaveAndReload();
        tree.TreeManager.RefreshUi();
        tree.Input.Layout();
        Component(tree, "Deep").GetInstance("Box")!.BaseType.ShouldBe("Container", "Deep inherits Derived's Box");
        Select(tree, "Derived", "Box");
        ProjectFileSnapshot before = tree.SnapshotFiles();
        int undoIndex = tree.UndoManager.History.UndoIndex;

        switch (route)
        {
            case "delete several":
                tree.Click(tree.NodeFor(Component(tree, "Derived").GetInstance("Mark")!), RawInputModifiers.Control);
                goto case "delete";
            case "delete":
                tree.Dialogs.AnswerNext<DeleteOptionsDialogViewModel>(_ => true);
                tree.Press(Key.Delete, PhysicalKey.Delete);
                break;
            case "cut":
                Control(tree, Key.X, PhysicalKey.X);
                break;
            case "rename":
                tree.Grid.TypeAndEnter("Name", "Mine");
                break;
            case "create component":
                tree.Dialogs.AnswerNext<CreateComponentDialogViewModel>(dialog => { dialog.IsCheckboxChecked = true; return true; });
                tree.RightClick(tree.NodeFor(Component(tree, "Derived").GetInstance("Box")!));
                tree.PickMenu("Create Component");
                break;
        }

        void ShouldBeDone()
        {
            foreach (string name in new[] { "Derived", "Deep" })
            {
                ComponentSave component = Component(tree, name);
                InstanceSave box = component.Instances.Where(item => item.Name == "Box").ShouldHaveSingleItem(name);
                if (route == "create component")
                {
                    box.DefinedByBase.ShouldBe(name == "Deep");
                    box.BaseType.ShouldNotBe("Sprite");
                    continue;
                }
                (box.BaseType, box.DefinedByBase).ShouldBe(("Sprite", true), name);
                component.AllStates.SelectMany(state => state.Variables).ShouldNotContain(item => item.SourceObject == "Box", name);
                if (route == "rename")
                {
                    InstanceSave mine = component.Instances.Where(item => item.Name == "Mine").ShouldHaveSingleItem(name);
                    (mine.BaseType, mine.DefinedByBase).ShouldBe(("Container", name == "Deep"), name);
                    component.GetDefaultStateOrThrow().GetValue("Mine.X").ShouldBe(name == "Deep" ? 34f : 12f);
                }
            }
        }

        ShouldBeDone();
        tree.UndoManager.History.UndoIndex.ShouldBe(undoIndex + 1);
        ProjectFileSnapshot after = tree.SnapshotFiles();
        tree.Undo();
        tree.SnapshotFiles().ShouldMatch(before, "after undo");
        foreach (string name in new[] { "Derived", "Deep" })
        {
            Component(tree, name).GetInstance("Box")!.BaseType.ShouldBe("Container", name);
        }
        tree.Redo();
        tree.SnapshotFiles().ShouldMatch(after, "after redo");
        ShouldBeDone();
        tree.Project.SaveAndReload();
        tree.SnapshotFiles().ShouldMatch(after, "a reload changes nothing");
        ShouldBeDone();
        tree.AssertOracles();
    }

    [AvaloniaFact]
    public void TheAddInstanceDialog_ShowsWhyATypedNameIsRefused()
    {
        using ProjectTreeHarness tree = CreateProject();
        string? error = null;
        tree.Dialogs.AnswerNext<AddInstanceDialogViewModel>(dialog =>
        {
            dialog.TypeToCreate = "Sprite";
            dialog.Value = "Box";
            error = dialog.Error;
            return false;
        });

        tree.PickMainMenu("Edit", "Add", "Instance");

        error.ShouldBe("\"Derived\" already has an instance named \"Box\"");
    }
}
