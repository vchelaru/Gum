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

    [AvaloniaFact]
    public void DefaultState_InstanceFontNotSet_FontSourceShowsNoSetMarker()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        grid.Select(label);

        grid.ShowsSetMarker("Font").ShouldBeFalse();
        grid.ShowsSetMarker("Font Source").ShouldBeFalse();
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void TextComponent_DefaultState_FontSourceMarkerFollowsFont(bool isFontSet)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave other = grid.Project.AddComponent("Other");
        ComponentSave label = grid.Project.AddComponent("Label", "Text");
        if (isFontSet)
        {
            label.DefaultState!.SetValue("Font", "Verdana", "string");
        }
        grid.Select(other);
        grid.Select(label);

        grid.ShowsSetMarker("Font").ShouldBe(isFontSet);
        grid.ShowsSetMarker("Font Source").ShouldBe(isFontSet);
    }

    [AvaloniaFact]
    public void FontFromFile_FontSourceShowsSetMarker()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        button.DefaultState!.SetValue("Label.Font", "Fonts/Some.ttf", "string");
        grid.Select(label);

        grid.Member("Font Source").Value.ShouldBe("From File");
        grid.ShowsSetMarker("Font Source").ShouldBeTrue();
    }

    [AvaloniaFact]
    public void CategorizedState_MakeDefaultOnFontSource_SetsFontToTheDefaultStateValueLikeFontsMakeDefault()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        StateSaveCategory category = grid.Project.AddCategory(button, "ButtonCategory");
        StateSave enabled = grid.Project.AddState(button, category, "Enabled");
        button.DefaultState!.SetValue("Label.Font", "Verdana", "string");
        enabled.SetValue("Label.Font", "Courier New", "string");
        grid.Select(label);
        grid.Select(enabled);

        grid.PickRowMenuItem("Font Source", "Make Default");

        ElementSave owner = grid.SelectedState.SelectedElement!;
        // A category state keeps every variable of its category, so Make Default takes the default state's value.
        VariableGridHarness.StoredValue(owner, "Label.Font", owner.Categories.Single().States.Single()).ShouldBe("Verdana");
        VariableGridHarness.StoredValue(owner, "Label.Font").ShouldBe("Verdana");
        grid.ShowsSetMarker("Font Source").ShouldBe(grid.ShowsSetMarker("Font"));
    }

    [AvaloniaTheory]
    [InlineData("Font")]
    [InlineData("Font Source")]
    public void MakeDefault_Undo_RestoresFontAndMarker(string row)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        ComponentSave other = grid.Project.AddComponent("Other");
        button.DefaultState!.SetValue("Label.Font", "Verdana", "string");
        // Undo's snapshot is taken on selection, so select away and back to include the Font set above.
        grid.Select(other);
        grid.Select(label);
        grid.PickRowMenuItem(row, "Make Default");

        grid.Undo();

        VariableGridHarness.StoredValue(grid.SelectedState.SelectedElement!, "Label.Font").ShouldBe("Verdana");
        grid.ShowsSetMarker("Font Source").ShouldBeTrue();
    }

    [AvaloniaFact]
    public void FontSourceFromFileToSystemFont_WritesArialAndShowsSetMarker()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        button.DefaultState!.SetValue("Label.Font", "Fonts/Some.ttf", "string");
        grid.Select(label);

        grid.PickComboItem("Font Source", "System Font");

        VariableGridHarness.StoredValue(grid.SelectedState.SelectedElement!, "Label.Font").ShouldBe("Arial");
        grid.ShowsSetMarker("Font Source").ShouldBeTrue();
    }

    [AvaloniaFact]
    public void StandardText_DefaultState_FontSourceMarkerAndMakeDefaultMatchFont()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        grid.Select(grid.Project.Standard("Text"));

        grid.ShowsSetMarker("Font Source").ShouldBe(grid.ShowsSetMarker("Font"));
        grid.RowMenu("Font Source").Any(header => header.StartsWith("Make Default"))
            .ShouldBe(grid.RowMenu("Font").Any(header => header.StartsWith("Make Default")));
    }
}
