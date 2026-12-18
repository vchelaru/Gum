using Gum.DataTypes;
using Shouldly;
using System.Linq;

namespace Gum.Presentation.Tests.Undo;

/// <summary>
/// Undo and redo restore an element's events and a base type that was unset, which the element diff must cover
/// like every other saved field.
/// </summary>
public class ElementEventsAndBaseTypeUndoTests : RealUndoManagerTestBase
{
    [Fact]
    public void RemovingAnInstanceAndItsEvent_UndoRestoresBoth()
    {
        ComponentSave card = AddComponent("Card");
        InstanceSave button = new InstanceSave { Name = "Button", BaseType = "Container", ParentContainer = card };
        card.Instances.Add(button);
        card.Events.Add(new EventSave { Name = "Button.Click", ExposedAsName = "ButtonClick" });
        Select(card);

        // What InstanceRemovalLogic.RemoveInstance does.
        Edit(() =>
        {
            card.Instances.Remove(button);
            card.Events.RemoveAll(item => item.GetSourceObject() == "Button");
        });

        UndoManager.PerformUndo();
        card.Instances.Select(instance => instance.Name).ShouldBe(new[] { "Button" });
        card.Events.Select(item => item.Name).ShouldBe(new[] { "Button.Click" });
    }

    [Fact]
    public void RenamingAnEventWithItsInstance_UndoRestoresTheEventName()
    {
        ComponentSave card = AddComponent("Card");
        card.Instances.Add(new InstanceSave { Name = "Button", BaseType = "Container", ParentContainer = card });
        card.Events.Add(new EventSave { Name = "Button.Click" });
        Select(card);

        // What renaming the instance does (RenameInstanceEventsAndChildContainer).
        Edit(() =>
        {
            card.Instances[0].Name = "OkButton";
            card.Events[0].Name = "OkButton.Click";
        });

        UndoManager.PerformUndo();
        card.Instances[0].Name.ShouldBe("Button");
        card.Events.Select(item => item.Name).ShouldBe(new[] { "Button.Click" });
    }

    [Fact]
    public void SettingABaseTypeOnAScreenWithNone_UndoClearsItAgain()
    {
        ScreenSave main = AddScreen("Main");
        AddScreen("BaseScreen");
        main.BaseType.ShouldBeNull();
        Select(main);

        Edit(() => main.BaseType = "BaseScreen");

        UndoManager.PerformUndo();
        main.BaseType.ShouldBeNullOrEmpty();
    }

    [Fact]
    public void RenamingAnEventWithItsInstance_RedoRenamesTheEventAgain()
    {
        ComponentSave card = AddComponent("Card");
        card.Instances.Add(new InstanceSave { Name = "Button", BaseType = "Container", ParentContainer = card });
        card.Events.Add(new EventSave { Name = "Button.Click" });
        Select(card);
        Edit(() =>
        {
            card.Instances[0].Name = "OkButton";
            card.Events[0].Name = "OkButton.Click";
        });
        UndoManager.PerformUndo();
        card.Events.Select(item => item.Name).ShouldBe(new[] { "Button.Click" });

        UndoManager.PerformRedo();

        card.Events.Select(item => item.Name).ShouldBe(new[] { "OkButton.Click" });
    }

    [Fact]
    public void SettingABaseTypeOnAScreenWithNone_HistoryDescribesIt()
    {
        ScreenSave main = AddScreen("Main");
        AddScreen("BaseScreen");
        Select(main);

        Edit(() => main.BaseType = "BaseScreen");

        UndoManager.CurrentElementHistory!.Actions.Single().Description.ShouldBe("Modify element variables: BaseType=BaseScreen");
    }

    [Fact]
    public void ClearingAScreensBaseType_RedoClearsItAgain()
    {
        ScreenSave main = AddScreen("Main");
        AddScreen("BaseScreen");
        main.BaseType = "BaseScreen";
        Select(main);

        Edit(() => main.BaseType = null);
        main.BaseType.ShouldBeNull();
        UndoManager.PerformUndo();
        main.BaseType.ShouldBe("BaseScreen");

        UndoManager.PerformRedo();
        main.BaseType.ShouldBeNullOrEmpty();
    }
}
