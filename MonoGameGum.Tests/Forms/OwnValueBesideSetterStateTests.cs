using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Forms;
using Gum.Forms.Controls;
using Gum.Wireframe;
using GumRuntime;
using Shouldly;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// An instance's own size in a game, when the instance also sets the Forms property whose setter applies a category state
/// that sets the size too: a ScrollBar's Orientation, and a TextBox's TextWrapping or AcceptsReturn.
/// </summary>
public class OwnValueBesideSetterStateTests : FileThemeInputTestBase
{
    public enum Order { AsSaved, PropertyFirst, PropertyLast }

    [Theory]
    [InlineData(Orientation.Horizontal, Order.AsSaved)]
    [InlineData(Orientation.Horizontal, Order.PropertyFirst)]
    [InlineData(Orientation.Horizontal, Order.PropertyLast)]
    [InlineData(Orientation.Vertical, Order.AsSaved)]
    [InlineData(Orientation.Vertical, Order.PropertyFirst)]
    [InlineData(Orientation.Vertical, Order.PropertyLast)]
    public void ScrollBar_OwnSize_ShowsWithOrientationSet(Orientation orientation, Order order)
    {
        // The tool and gumcli store the state beside a Horizontal, and nothing beside a Vertical.
        List<VariableSave> beside = new List<VariableSave>();
        if (orientation == Orientation.Horizontal)
        {
            beside.Add(Set("Bar.OrientationCategoryState", "string", "Horizontal"));
        }

        FindHidden("Controls/ScrollBar", Set("Bar.Orientation", "Orientation", orientation), beside, order).ShouldBe("");
    }

    [Theory]
    [InlineData("TextWrapping", Order.AsSaved)]
    [InlineData("TextWrapping", Order.PropertyFirst)]
    [InlineData("TextWrapping", Order.PropertyLast)]
    [InlineData("AcceptsReturn", Order.AsSaved)]
    [InlineData("AcceptsReturn", Order.PropertyLast)]
    public void TextBox_OwnSize_ShowsWithALineModePropertySet(string property, Order order)
    {
        VariableSave set = property == "TextWrapping"
            ? Set("Bar.TextWrapping", "TextWrapping", TextWrapping.Wrap)
            : Set("Bar.AcceptsReturn", "bool", true);

        FindHidden("Controls/TextBox", set, new List<VariableSave> { Set("Bar.LineModeCategoryState", "string", "Multi") }, order).ShouldBe("");
    }

    private static string FindHidden(string control, VariableSave property, List<VariableSave> beside, Order order)
    {
        GumProjectSave project = LoadTheme("");
        ComponentSave component = project.Components.Single(item => item.Name == control);
        // The stock LineModeCategory sets only parts of the TextBox, which an instance can't set, so the sizes are added to it.
        List<(StateSave State, List<VariableSave> Variables)> stock = new List<(StateSave, List<VariableSave>)>();
        ScreenSave screen = new ScreenSave { Name = "OwnValueScreen" };
        try
        {
            if (control == "Controls/TextBox")
            {
                foreach (StateSave state in component.Categories.Single(item => item.Name == "LineModeCategory").States)
                {
                    stock.Add((state, state.Variables.ToList()));
                    state.SetValue("Height", 111f, "float");
                    state.SetValue("HeightUnits", DimensionUnitType.RelativeToParent, "DimensionUnitType");
                    state.SetValue("Width", 111f, "float");
                    state.SetValue("WidthUnits", DimensionUnitType.RelativeToParent, "DimensionUnitType");
                }
            }

            StateSave defaultState = new StateSave { Name = "Default", ParentContainer = screen };
            screen.States.Add(defaultState);
            screen.Instances.Add(new InstanceSave { Name = "Bar", BaseType = control, ParentContainer = screen });
            List<VariableSave> own = new List<VariableSave>
            {
                Set("Bar.Height", "float", 40f),
                Set("Bar.HeightUnits", "DimensionUnitType", DimensionUnitType.PercentageOfParent),
                Set("Bar.Width", "float", 77f),
                Set("Bar.WidthUnits", "DimensionUnitType", DimensionUnitType.PercentageOfParent),
            };
            own.AddRange(beside);
            own.Insert(order == Order.PropertyFirst ? 0 : own.Count, property);
            defaultState.Variables.AddRange(own);
            if (order == Order.AsSaved)
            {
                // As StateVariableSorter does on every save.
                defaultState.Variables.Sort((first, second) => GumProjectSave.CompareNames(first.Name, second.Name));
            }
            project.Screens.Add(screen);

            GraphicalUiElement visual = screen.ToGraphicalUiElement().GetGraphicalUiElementByName("Bar")!;

            List<string> hidden = new List<string>();
            if (visual.Height != 40f) { hidden.Add($"Height {visual.Height}"); }
            if (visual.HeightUnits != DimensionUnitType.PercentageOfParent) { hidden.Add($"HeightUnits {visual.HeightUnits}"); }
            if (visual.Width != 77f) { hidden.Add($"Width {visual.Width}"); }
            if (visual.WidthUnits != DimensionUnitType.PercentageOfParent) { hidden.Add($"WidthUnits {visual.WidthUnits}"); }
            return string.Join(", ", hidden);
        }
        finally
        {
            project.Screens.Remove(screen);
            foreach ((StateSave state, List<VariableSave> variables) in stock)
            {
                state.Variables = variables;
            }
        }
    }

    private static VariableSave Set(string name, string type, object value) =>
        new VariableSave { Name = name, Type = type, Value = value, SetsValue = true };
}
