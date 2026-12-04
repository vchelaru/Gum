using Avalonia.Headless.XUnit;
using Gum.DataTypes;
using Shouldly;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>
/// #8477: a ListBox instance shows FrameworkElementTemplate as a dropdown of the project's components, and
/// picking one stores the component name.
/// </summary>
public class FrameworkElementTemplateScenarioTests
{
    [AvaloniaFact]
    public void ListBoxInstance_PickingAComponent_StoresItsName()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        InstanceSave listBox = FormsTemplateInstanceVariablesScenarioTests.AddStandardInstance(grid, "ListBoxInstance", "Controls/ListBox");
        ElementSave owner = grid.SelectedState.SelectedElement!;
        grid.Select(listBox);

        grid.Combo("FrameworkElementTemplate").Items.Cast<object>().Select(item => item.ToString())
            .ShouldContain("Controls/ListBoxItem");

        grid.PickComboItem("FrameworkElementTemplate", "Controls/ListBoxItem");

        VariableGridHarness.StoredValue(owner, "ListBoxInstance.FrameworkElementTemplate").ShouldBe("Controls/ListBoxItem");
        grid.ComboText("FrameworkElementTemplate").ShouldBe("Controls/ListBoxItem");
    }
}
