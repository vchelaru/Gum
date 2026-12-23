using System.Globalization;
using Avalonia.Headless.XUnit;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Shouldly;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>Editing values in the Variables tab: typing, toggles, Make Default, and undo/redo of each.</summary>
public class VariableEditScenarioTests
{
    [AvaloniaFact]
    public void TypingAWidth_SetsTheDefaultState_SavesIt_AndMarksTheRow()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        grid.Select(button);

        grid.TypeAndEnter("Width", "175");

        VariableGridHarness.StoredValue(button, "Width").ShouldBe(175f);
        VariableGridHarness.StoredValue(grid.ReadSaved(button), "Width").ShouldBe(175f);
        grid.FieldText("Width").ShouldBe("175");
        grid.ShowsSetMarker("Width").ShouldBeTrue();
    }

    [AvaloniaFact]
    public void TabbingOutOfAField_CommitsTheValue()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        grid.Select(button);

        grid.TypeAndLeave("Height", "33");

        VariableGridHarness.StoredValue(button, "Height").ShouldBe(33f);
    }

    [AvaloniaFact]
    public void UndoAndRedo_OfATypedValue_UpdateTheElementAndTheField()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        grid.Select(button);
        string inheritedWidthText = grid.FieldText("Width");
        grid.TypeAndEnter("Width", "175");

        grid.Undo();

        VariableGridHarness.StoredValue(grid.SelectedState.SelectedElement!, "Width").ShouldBeNull();
        grid.FieldText("Width").ShouldBe(inheritedWidthText);
        grid.ShowsSetMarker("Width").ShouldBeFalse();

        grid.Redo();

        VariableGridHarness.StoredValue(grid.SelectedState.SelectedElement!, "Width").ShouldBe(175f);
        grid.FieldText("Width").ShouldBe("175");
        grid.ShowsSetMarker("Width").ShouldBeTrue();
    }

    [AvaloniaFact]
    public void TwoEdits_UndoOneAtATime()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        grid.Select(button);
        grid.TypeAndEnter("Width", "160");
        grid.TypeAndEnter("Width", "175");

        grid.Undo();

        VariableGridHarness.StoredValue(grid.SelectedState.SelectedElement!, "Width").ShouldBe(160f);
        grid.FieldText("Width").ShouldBe("160");
    }

    [AvaloniaFact]
    public void PressingAUnitsToggle_SetsTheUnits_AndUndoRestoresThem()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        grid.Select(button);

        grid.PressToggle("WidthUnits", DimensionUnitType.RelativeToParent);

        VariableGridHarness.StoredValue(button, "WidthUnits").ShouldBe(DimensionUnitType.RelativeToParent);
        grid.Toggles("WidthUnits").Single(toggle => toggle.IsChecked == true).Tag
            .ShouldBeOfType<WpfDataUi.Controls.ToggleButtonOption>().Value.ShouldBe(DimensionUnitType.RelativeToParent);

        grid.Undo();

        VariableGridHarness.StoredValue(grid.SelectedState.SelectedElement!, "WidthUnits").ShouldNotBe(DimensionUnitType.RelativeToParent);
        grid.Toggles("WidthUnits").Single(toggle => toggle.IsChecked == true).Tag
            .ShouldBeOfType<WpfDataUi.Controls.ToggleButtonOption>().Value.ShouldNotBe(DimensionUnitType.RelativeToParent);
    }

    [AvaloniaFact]
    public void MakeDefault_OnAnInstanceValue_RemovesIt_AndShowsTheInheritedValue()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        grid.Select(label);
        grid.TypeAndEnter("X", "42");
        VariableGridHarness.StoredValue(button, "Label.X").ShouldBe(42f);

        grid.PickRowMenuItem("X", "Make Default");

        VariableGridHarness.StoredValue(button, "Label.X").ShouldBeNull();
        grid.ShowsSetMarker("X").ShouldBeFalse();
        grid.FieldText("X").ShouldBe("0");
    }

    [AvaloniaFact]
    public void TypingInvalidText_LeavesTheValue_AndRestoresTheField()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        grid.Select(button);
        grid.TypeAndEnter("Width", "175");

        grid.TypeAndLeave("Width", "abc");

        VariableGridHarness.StoredValue(button, "Width").ShouldBe(175f);
    }

    [AvaloniaFact]
    public void TypingAnAngle_AndPressingEnter_StoresTheTypedDegrees()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave icon = grid.Project.AddInstance(button, "Icon", "Sprite");
        grid.Select(icon);

        grid.Input.TypeAndEnter(grid.Editor<AvaloniaDataUi.Controls.AngleSelectorDisplay>("Rotation").TextBox, "45");
        grid.Settle();

        VariableGridHarness.StoredValue(button, "Icon.Rotation").ShouldBe(45f);
        grid.Editor<AvaloniaDataUi.Controls.AngleSelectorDisplay>("Rotation").TextBox.Text.ShouldBe("45");
    }

    // A comma-decimal culture shows and reads "0,5".
    [AvaloniaTheory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    public void StoredFractionalAndNegativeFloats_ShowAsStored_AndLeavingWritesNothing(string culture)
    {
        using CultureScope scope = new CultureScope(culture);
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave panel = AddLabelAndStack(grid);
        (string Name, float Value, string Text)[] stored =
        {
            ("Label.FontScale", 0.5f, "0.5"),
            ("Label.LineHeightMultiplier", 0.93333334f, "0.93333334"),
            ("Label.Width", 62.5f, "62.5"),
            ("Label.Height", -105f, "-105"),
            ("Stack.StackSpacing", -2f, "-2"),
        };
        foreach ((string name, float value, _) in stored)
        {
            panel.DefaultState!.SetValue(name, value, "float");
        }
        grid.Project.SaveAndReload();
        panel = grid.Project.Project.Components.Single();
        string file = Path.Combine(grid.Project.ProjectFolder, "Components", "Panel.gucx");
        string savedBefore = File.ReadAllText(file);

        foreach ((string name, float value, string text) in stored)
        {
            grid.Select(panel.GetInstance(name.Split('.')[0])!);
            int historyBefore = grid.UndoManager.History.Actions.Count;
            grid.FieldText(name).ShouldBe(scope.Localize(text));

            grid.ClickAndLeave(name);

            grid.FieldText(name).ShouldBe(scope.Localize(text));
            VariableGridHarness.StoredValue(panel, name).ShouldBe(value);
            grid.UndoManager.History.Actions.Count.ShouldBe(historyBefore, name);
        }
        File.ReadAllText(file).ShouldBe(savedBefore);
    }

    [AvaloniaTheory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    public void TypingFractionalAndNegativeFloats_StoresThem(string culture)
    {
        using CultureScope scope = new CultureScope(culture);
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave panel = AddLabelAndStack(grid);

        foreach ((string name, string text, float expected) in new[]
        {
            ("Label.FontScale", "0.5", 0.5f), ("Stack.StackSpacing", "-3", -3f), ("Label.X", "2.5", 2.5f)
        })
        {
            grid.Select(panel.GetInstance(name.Split('.')[0])!);

            grid.TypeAndEnter(name, scope.Localize(text));

            // ShouldBeOfType because ShouldBe on an object takes 0.5 for 0.5f.
            VariableGridHarness.StoredValue(panel, name).ShouldBeOfType<float>().ShouldBe(expected);
            VariableGridHarness.StoredValue(grid.ReadSaved(panel), name).ShouldBeOfType<float>().ShouldBe(expected);
            grid.FieldText(name).ShouldBe(scope.Localize(text));
        }
    }

    // In a screen the parent is the canvas, 800 wide by default.
    [AvaloniaTheory]
    [InlineData(false, 40f, "40")]
    [InlineData(true, -760f, "-760")]
    public void PressingAUnitsToggle_ConvertsTheValue_OnlyWhenTheProjectConverts(bool converts, float expected, string expectedText)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        grid.Project.Project.ConvertVariablesOnUnitTypeChange = converts;
        grid.Project.Project.DefaultCanvasWidth = 800;
        ScreenSave screen = grid.Project.AddScreen("Main");
        InstanceSave box = grid.Project.AddInstance(screen, "Box", "Container");
        screen.DefaultState!.SetValue("Box.Width", 40f, "float");
        screen.DefaultState.SetValue("Box.WidthUnits", DimensionUnitType.Absolute, nameof(DimensionUnitType));
        grid.Select(box);

        grid.PressToggle("WidthUnits", DimensionUnitType.RelativeToParent);

        VariableGridHarness.StoredValue(screen, "Box.WidthUnits").ShouldBe(DimensionUnitType.RelativeToParent);
        VariableGridHarness.StoredValue(screen, "Box.Width").ShouldBeOfType<float>().ShouldBe(expected);
        VariableGridHarness.StoredValue(grid.ReadSaved(screen), "Box.Width").ShouldBeOfType<float>().ShouldBe(expected);
        grid.FieldText("Width").ShouldBe(expectedText);
    }

    private static ComponentSave AddLabelAndStack(VariableGridHarness grid)
    {
        ComponentSave panel = grid.Project.AddComponent("Panel");
        grid.Project.AddInstance(panel, "Label", "Text");
        grid.Project.AddInstance(panel, "Stack", "Container");
        panel.DefaultState!.SetValue("Stack.ChildrenLayout", ChildrenLayout.TopToBottomStack, nameof(ChildrenLayout));
        return panel;
    }

    private sealed class CultureScope : IDisposable
    {
        private readonly CultureInfo _original = CultureInfo.CurrentCulture;

        public CultureScope(string name) => CultureInfo.CurrentCulture = new CultureInfo(name);

        /// <summary>A number written with a point, as this culture writes it.</summary>
        public string Localize(string number) => number.Replace(".", CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator);

        public void Dispose() => CultureInfo.CurrentCulture = _original;
    }
}
