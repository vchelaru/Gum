using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Shouldly;
using System.Linq;

namespace Gum.Presentation.Tests.Undo;

/// <summary>
/// A change to any saved field of an element is one undo step, and undo and redo put that field back
/// exactly, order included. The behavior twin is <see cref="BehaviorUndoFieldsTests"/>.
/// </summary>
public class ElementUndoFieldsTests : RealUndoManagerTestBase
{
    [Fact]
    public void ReorderingCategories_UndoAndRedoRestoreTheOrder()
    {
        ComponentSave card = AddComponent("Card");
        AddCategory(card, "Looks");
        AddCategory(card, "Size");
        Select(card);

        Edit(() => card.Categories.Reverse());

        UndoManager.PerformUndo();
        card.Categories.Select(category => category.Name).ShouldBe(new[] { "Looks", "Size" });
        UndoManager.PerformRedo();
        card.Categories.Select(category => category.Name).ShouldBe(new[] { "Size", "Looks" });
    }

    [Fact]
    public void ReorderingStatesInACategory_UndoAndRedoRestoreTheOrder()
    {
        ComponentSave card = AddComponent("Card");
        StateSaveCategory looks = AddCategory(card, "Looks");
        AddState(card, looks, "Pressed");
        AddState(card, looks, "Hover");
        Select(card);

        Edit(() => looks.States.Reverse());

        UndoManager.PerformUndo();
        card.Categories.Single().States.Select(state => state.Name).ShouldBe(new[] { "Pressed", "Hover" });
        UndoManager.PerformRedo();
        card.Categories.Single().States.Select(state => state.Name).ShouldBe(new[] { "Hover", "Pressed" });
    }

    [Fact]
    public void ReorderingInstances_UndoAndRedoRestoreTheOrder()
    {
        ComponentSave card = AddComponent("Card");
        AddInstance(card, "First");
        AddInstance(card, "Second");
        Select(card);

        Edit(() => card.Instances.Reverse());

        UndoManager.PerformUndo();
        card.Instances.Select(instance => instance.Name).ShouldBe(new[] { "First", "Second" });
        UndoManager.PerformRedo();
        card.Instances.Select(instance => instance.Name).ShouldBe(new[] { "Second", "First" });
    }

    [Fact]
    public void RemovingABehaviorReference_UndoAndRedoRestoreTheReferences()
    {
        ComponentSave card = AddComponent("Card");
        card.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "Clickable" });
        card.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "Draggable" });
        Select(card);

        Edit(() => card.Behaviors.RemoveAt(0));

        UndoManager.PerformUndo();
        card.Behaviors.Select(reference => reference.BehaviorName).ShouldBe(new[] { "Clickable", "Draggable" });
        UndoManager.PerformRedo();
        card.Behaviors.Select(reference => reference.BehaviorName).ShouldBe(new[] { "Draggable" });
    }

    [Fact]
    public void ChangingTheBaseType_UndoAndRedoRestoreIt()
    {
        ComponentSave card = AddComponent("Card");
        Select(card);

        Edit(() => card.BaseType = "Sprite");

        UndoManager.PerformUndo();
        card.BaseType.ShouldBe("Container");
        UndoManager.PerformRedo();
        card.BaseType.ShouldBe("Sprite");
    }

    [Fact]
    public void ChangingAnInstancesProperties_UndoAndRedoRestoreThem()
    {
        ComponentSave card = AddComponent("Card");
        AddInstance(card, "Icon");
        Select(card);

        Edit(() =>
        {
            card.Instances[0].Locked = true;
            card.Instances[0].BaseType = "Text";
        });

        UndoManager.PerformUndo();
        card.Instances[0].Locked.ShouldBeFalse();
        card.Instances[0].BaseType.ShouldBe("Sprite");
        UndoManager.PerformRedo();
        card.Instances[0].Locked.ShouldBeTrue();
        card.Instances[0].BaseType.ShouldBe("Text");
    }

    [Fact]
    public void EditingACategorizedStatesVariable_UndoAndRedoRestoreItsValue()
    {
        ComponentSave card = AddComponent("Card");
        StateSaveCategory looks = AddCategory(card, "Looks");
        StateSave pressed = AddState(card, looks, "Pressed");
        Select(card);

        Edit(() => pressed.SetValue("X", 10f, "float"));

        UndoManager.PerformUndo();
        card.Categories[0].States[0].GetVariableSave("X").ShouldBeNull();
        UndoManager.PerformRedo();
        card.Categories[0].States[0].GetValue("X").ShouldBe(10f);
    }

    [Fact]
    public void ChangingVariablesHiddenFromInstances_UndoAndRedoRestoreThem()
    {
        ComponentSave card = AddComponent("Card");
        card.VariablesHiddenFromInstances.Add("X");
        Select(card);

        Edit(() =>
        {
            card.VariablesHiddenFromInstances.Remove("X");
            card.VariablesHiddenFromInstances.Add("Y");
        });

        UndoManager.PerformUndo();
        card.VariablesHiddenFromInstances.ShouldBe(new[] { "X" });
        UndoManager.PerformRedo();
        card.VariablesHiddenFromInstances.ShouldBe(new[] { "Y" });
    }

    private static StateSaveCategory AddCategory(ElementSave element, string name)
    {
        StateSaveCategory category = new StateSaveCategory { Name = name };
        element.Categories.Add(category);
        return category;
    }

    private static StateSave AddState(ElementSave element, StateSaveCategory category, string name)
    {
        StateSave state = new StateSave { Name = name, ParentContainer = element };
        category.States.Add(state);
        return state;
    }

    private static InstanceSave AddInstance(ElementSave element, string name)
    {
        InstanceSave instance = new InstanceSave { Name = name, BaseType = "Sprite", ParentContainer = element };
        element.Instances.Add(instance);
        return instance;
    }
}
