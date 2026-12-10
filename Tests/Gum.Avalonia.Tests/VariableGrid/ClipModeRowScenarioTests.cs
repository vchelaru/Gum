using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Gum.Avalonia.Plugins.VariableGrid;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using RenderingLibrary;
using Shouldly;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>
/// #8797: ClipMode is a Scissor/Bounds toggle strip right after Clips Children, Scissor by default, so a ListBox
/// component made in the tool can set Bounds on its clip container. It does nothing without clipping, so it shows
/// only while Clips Children resolves to true.
/// </summary>
public class ClipModeRowScenarioTests
{
    [AvaloniaFact]
    public void ContainerInstance_ClipModeRow_FollowsClipsChildrenAndStoresThePressedMode()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave list = grid.Project.AddComponent("List");
        InstanceSave clipContainer = grid.Project.AddInstance(list, "ClipContainerInstance", "Container");
        list.GetDefaultStateOrThrow().SetValue("ClipContainerInstance.ClipsChildren", true, "bool");
        grid.Select(list);
        grid.Select(clipContainer);

        List<string> shown = grid.ShownMemberNames();
        shown.IndexOf("ClipContainerInstance.ClipMode").ShouldBe(shown.IndexOf("ClipContainerInstance.ClipsChildren") + 1);
        grid.Editor<ClipModeDisplay>("ClipMode").ShouldNotBeNull();
        List<ToggleButton> toggles = grid.Toggles("ClipMode");
        toggles.Count.ShouldBe(2);
        toggles[0].IsChecked.ShouldBe(true);

        grid.PressToggle("ClipMode", ClipMode.Bounds);

        VariableGridHarness.StoredValue(list, "ClipContainerInstance.ClipMode").ShouldBe(ClipMode.Bounds);
    }

    [AvaloniaFact]
    public void ContainerInstance_ClipModeRow_IsHiddenWhileClipsChildrenIsFalse()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave list = grid.Project.AddComponent("List");
        InstanceSave clipContainer = grid.Project.AddInstance(list, "ClipContainerInstance", "Container");
        grid.Select(clipContainer);

        grid.ShownMemberNames().ShouldContain("ClipContainerInstance.ClipsChildren");
        grid.ShownMemberNames().ShouldNotContain("ClipContainerInstance.ClipMode");
    }

    [AvaloniaFact]
    public void TickingClipsChildren_ShowsClipModeAtOnce_AndUndoHidesItAgain()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave list = grid.Project.AddComponent("List");
        InstanceSave clipContainer = grid.Project.AddInstance(list, "ClipContainerInstance", "Container");
        grid.Select(clipContainer);

        grid.Row("ClipsChildren").GetVisualDescendants().OfType<CheckBox>().First().IsChecked = true;
        grid.Settle();

        grid.ShownMemberNames().ShouldContain("ClipContainerInstance.ClipMode");

        grid.Undo();

        grid.ShownMemberNames().ShouldNotContain("ClipContainerInstance.ClipMode");
    }

    [AvaloniaFact]
    public void UntickingClipsChildren_HidesClipMode_AndKeepsItsSavedValue()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave list = grid.Project.AddComponent("List");
        InstanceSave clipContainer = grid.Project.AddInstance(list, "ClipContainerInstance", "Container");
        list.GetDefaultStateOrThrow().SetValue("ClipContainerInstance.ClipsChildren", true, "bool");
        list.GetDefaultStateOrThrow().SetValue("ClipContainerInstance.ClipMode", ClipMode.Bounds, "ClipMode");
        grid.Select(list);
        grid.Select(clipContainer);
        grid.ShownMemberNames().ShouldContain("ClipContainerInstance.ClipMode");

        grid.Row("ClipsChildren").GetVisualDescendants().OfType<CheckBox>().First().IsChecked = false;
        grid.Settle();

        grid.ShownMemberNames().ShouldNotContain("ClipContainerInstance.ClipMode");
        VariableGridHarness.StoredValue(list, "ClipContainerInstance.ClipMode").ShouldBe(ClipMode.Bounds);
    }

    [AvaloniaFact]
    public void InstanceOfAClippingComponent_ShowsClipModeFromTheInheritedValue()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave panel = grid.Project.AddComponent("Panel");
        panel.GetDefaultStateOrThrow().SetValue("ClipsChildren", true, "bool");
        ComponentSave screenLike = grid.Project.AddComponent("Holder");
        InstanceSave panelInstance = grid.Project.AddInstance(screenLike, "PanelInstance", "Panel");
        grid.Select(panelInstance);

        grid.ShownMemberNames().ShouldContain("PanelInstance.ClipMode");
    }

    [AvaloniaFact]
    public void CategoryStateOfAClippingInstance_ShowsClipMode()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave list = grid.Project.AddComponent("List");
        InstanceSave clipContainer = grid.Project.AddInstance(list, "ClipContainerInstance", "Container");
        list.GetDefaultStateOrThrow().SetValue("ClipContainerInstance.ClipsChildren", true, "bool");
        StateSaveCategory category = grid.Project.AddCategory(list, "Looks");
        StateSave state = grid.Project.AddState(list, category, "Wide");
        grid.Select(list);
        grid.Select(clipContainer);
        grid.Select(state);

        grid.ShownMemberNames().ShouldContain("ClipContainerInstance.ClipMode");
    }

    [AvaloniaFact]
    public void CategoryStateThatTurnsClippingOff_HidesClipMode()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave list = grid.Project.AddComponent("List");
        InstanceSave clipContainer = grid.Project.AddInstance(list, "ClipContainerInstance", "Container");
        list.GetDefaultStateOrThrow().SetValue("ClipContainerInstance.ClipsChildren", true, "bool");
        StateSaveCategory category = grid.Project.AddCategory(list, "Looks");
        StateSave state = grid.Project.AddState(list, category, "Open");
        state.SetValue("ClipContainerInstance.ClipsChildren", false, "bool");
        grid.Select(list);
        grid.Select(clipContainer);
        grid.Select(state);

        grid.ShownMemberNames().ShouldNotContain("ClipContainerInstance.ClipMode");
    }
}
