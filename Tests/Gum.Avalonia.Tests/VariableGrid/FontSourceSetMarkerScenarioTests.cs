using Avalonia.Headless.XUnit;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Shouldly;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>
/// Font Source only shows how Font is set, so its set marker and Make Default follow the Font row (#9209).
/// </summary>
public class FontSourceSetMarkerScenarioTests
{
    [AvaloniaFact]
    public void CategorizedState_FontNotSet_FontSourceShowsNoSetMarker()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        StateSaveCategory category = grid.Project.AddCategory(button, "ButtonCategory");
        StateSave enabled = grid.Project.AddState(button, category, "Enabled");
        grid.Select(label);
        grid.Select(enabled);

        grid.ShowsSetMarker("Font").ShouldBeFalse();
        grid.ShowsSetMarker("Font Source").ShouldBeFalse();
    }

    [AvaloniaFact]
    public void CategorizedState_FontSet_FontSourceShowsSetMarker()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        StateSaveCategory category = grid.Project.AddCategory(button, "ButtonCategory");
        StateSave enabled = grid.Project.AddState(button, category, "Enabled");
        enabled.SetValue("Label.Font", "Verdana", "string");
        grid.Select(label);
        grid.Select(enabled);

        grid.ShowsSetMarker("Font").ShouldBeTrue();
        grid.ShowsSetMarker("Font Source").ShouldBeTrue();
    }

    [AvaloniaFact]
    public void DefaultState_FontSet_MakeDefaultOnFontSource_RemovesFontAndClearsBothMarkers()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        button.DefaultState!.SetValue("Label.Font", "Verdana", "string");
        grid.Select(label);

        grid.PickRowMenuItem("Font Source", "Make Default");

        VariableGridHarness.StoredValue(grid.SelectedState.SelectedElement!, "Label.Font").ShouldBeNull();
        grid.ShowsSetMarker("Font").ShouldBeFalse();
        grid.ShowsSetMarker("Font Source").ShouldBeFalse();
    }
}
