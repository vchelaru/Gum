using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Gum.DataTypes;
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
    // SpriteInstance1 and Leaf1. Sibling derives from Card too and has its own Mark, as Derived does.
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
