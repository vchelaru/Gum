using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Forms;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Gum.Wireframe;
using GumRuntime;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// What an instance sets itself shows in a loaded game over the category state that one of its Forms properties applies
/// (a ScrollBar's Orientation, a TextBox's TextWrapping and AcceptsReturn), whatever order the values are stored in.
/// The canvas runs some of the same in <c>StoredCategoryStateCanvasTests</c>.
/// </summary>
public class OwnValueBesideSetterStateTests : FileThemeInputTestBase
{
    public enum Order { AsSaved, PropertyFirst, PropertyLast }

    private readonly List<Action> _undo = new List<Action>();

    public override void Dispose()
    {
        foreach (Action undo in _undo)
        {
            undo();
        }
        base.Dispose();
    }

    [Theory]
    [InlineData("Orientation", Orientation.Horizontal, Order.AsSaved)]
    [InlineData("Orientation", Orientation.Horizontal, Order.PropertyFirst)]
    [InlineData("Orientation", Orientation.Horizontal, Order.PropertyLast)]
    [InlineData("Orientation", Orientation.Vertical, Order.AsSaved)]
    [InlineData("TextWrapping", TextWrapping.Wrap, Order.AsSaved)]
    [InlineData("TextWrapping", TextWrapping.Wrap, Order.PropertyLast)]
    [InlineData("AcceptsReturn", true, Order.AsSaved)]
    [InlineData("AcceptsReturn", true, Order.PropertyLast)]
    public void OwnSize_ShowsOverTheStateAPropertyApplies(string property, object value, Order order)
    {
        ComponentSave control = GetControl(property == "Orientation" ? "ScrollBar" : "TextBox");
        List<VariableSave> values = new List<VariableSave>
        {
            Set("Bar.Height", 40f),
            Set("Bar.HeightUnits", DimensionUnitType.PercentageOfParent),
            Set("Bar.Width", 77f),
            Set("Bar.WidthUnits", DimensionUnitType.PercentageOfParent),
        };
        // The tool stores the state beside a value that is not the default.
        if (property != "Orientation")
        {
            values.Add(Set("Bar.LineModeCategoryState", "Multi"));
        }
        else if (Equals(value, Orientation.Horizontal))
        {
            values.Add(Set("Bar.OrientationCategoryState", "Horizontal"));
        }
        values.Insert(order == Order.PropertyFirst ? 0 : values.Count, Set("Bar." + property, value));

        GraphicalUiElement bar = Build(AddScreen(control.Name, order == Order.AsSaved, values.ToArray()));

        $"{bar.Height} {bar.HeightUnits}, {bar.Width} {bar.WidthUnits}".ShouldBe("40 Percentage, 77 Percentage");
    }

    [Theory]
    [InlineData(null, false, "60 x 70")]
    [InlineData(Orientation.Vertical, false, "60 x 70")]
    [InlineData(Orientation.Horizontal, false, "60 x 70")]
    [InlineData(Orientation.Horizontal, true, "40 x 70")]
    public void PickedSizeState_ShowsOverOrientationsState_AndUnderOwnValues(Orientation? orientation, bool isHeightSet, string expected)
    {
        ComponentSave scrollBar = GetControl("ScrollBar");
        AddSizeCategory(scrollBar);
        List<VariableSave> values = new List<VariableSave> { Set("Bar.SizeCategoryState", "Big") };
        if (orientation != null)
        {
            values.Add(Set("Bar.Orientation", orientation));
        }
        if (orientation == Orientation.Horizontal)
        {
            values.Add(Set("Bar.OrientationCategoryState", "Horizontal"));
        }
        if (isHeightSet)
        {
            values.Add(Set("Bar.Height", 40f));
        }

        GraphicalUiElement bar = Build(AddScreen(scrollBar.Name, isSorted: true, values.ToArray()));

        Size(bar).ShouldBe(expected);
        bar.GetAppliedState("OrientationCategory").ShouldBe(orientation == Orientation.Horizontal ? "Horizontal" : "Vertical");
    }

    [Theory]
    [InlineData("TextWrapping", TextWrapping.Wrap, true)]
    [InlineData("TextWrapping", TextWrapping.Wrap, false)]
    [InlineData("AcceptsReturn", true, true)]
    [InlineData("AcceptsReturn", true, false)]
    public void OwnSelectionColor_ShowsOnEverySelectedLine(string property, object value, bool isPicked)
    {
        ComponentSave textBox = GetControl("TextBox");
        StateSave lit = new StateSave { Name = "Lit", ParentContainer = textBox };
        lit.SetValue("SelectionInstance.Red", 12, "int");
        StateSaveCategory category = new StateSaveCategory { Name = "ColorCategory" };
        category.States.Add(lit);
        textBox.Categories.Add(category);
        VariableSave exposed = new VariableSave { Name = "SelectionInstance.Red", Type = "int", ExposedAsName = "SelectionRed" };
        List<VariableSave> before = textBox.DefaultState!.Variables.ToList();
        textBox.DefaultState.Variables.RemoveAll(item => item.Name == exposed.Name);
        textBox.DefaultState.Variables.Add(exposed);
        _undo.Add(() =>
        {
            textBox.Categories.Remove(category);
            textBox.DefaultState.Variables = before;
        });
        ScreenSave screen = AddScreen(textBox.Name, isSorted: true, Set("Bar." + property, value),
            isPicked ? Set("Bar.ColorCategoryState", "Lit") : Set("Bar.SelectionRed", 12));
        GraphicalUiElement root = screen.ToGraphicalUiElement();
        root.AddToRoot();
        TextBox control = (TextBox)((InteractiveGue)root.GetGraphicalUiElementByName("Bar")!).FormsControlAsObject!;

        control.Text = "one\ntwo\nthree";
        control.SelectionStart = 0;
        control.SelectionLength = control.Text.Length;

        GraphicalUiElement first = control.Visual.GetGraphicalUiElementByName("SelectionInstance")!;
        List<int> reds = first.Parent!.Children.Where(item => item.Name == "SelectionInstance" && item.Visible)
            .Select(item => ((NineSliceRuntime)item).Red).ToList();
        root.RemoveFromRoot();
        reds.ShouldBe(new[] { 12, 12, 12 });
    }

    [Fact]
    public void StoredOrientationState_ThatDisagreesWithOrientation_IsReplaced()
    {
        ComponentSave scrollBar = GetControl("ScrollBar");

        GraphicalUiElement bar = Build(AddScreen(scrollBar.Name, isSorted: true,
            Set("Bar.Orientation", Orientation.Horizontal), Set("Bar.OrientationCategoryState", "Vertical")));

        $"{Size(bar)} {bar.GetAppliedState("OrientationCategory")}".ShouldBe("24 x 0 Horizontal");
    }

    [Fact]
    public void SizeSetOnlyByTheComponent_StaysUnderOrientationsState()
    {
        ComponentSave scrollBar = GetControl("ScrollBar");
        StateSave state = scrollBar.DefaultState!;
        List<VariableSave> before = state.Variables.Select(item => item.Clone()).ToList();
        _undo.Add(() => state.Variables = before);
        state.SetValue("Height", 55f, "float");
        state.SetValue("Width", 66f, "float");

        Size(Build(AddScreen(scrollBar.Name, isSorted: true, Set("Bar.Orientation", Orientation.Horizontal)))).ShouldBe("24 x 0");
        Size(Build(AddScreen(scrollBar.Name, isSorted: true, Set("Bar.Orientation", Orientation.Horizontal), Set("Bar.Width", 200f)))).ShouldBe("24 x 200");
    }

    [Fact]
    public void OrientationSetInCodeAfterLoading_StillReplacesTheSize()
    {
        GraphicalUiElement bar = Build(AddScreen(GetControl("ScrollBar").Name, isSorted: true, Set("Bar.Height", 150f), Set("Bar.Width", 60f)));

        ((ScrollBar)((InteractiveGue)bar).FormsControlAsObject!).Orientation = Orientation.Horizontal;

        Size(bar).ShouldBe("24 x 0");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SizeAndPick_ThroughExposedVariables_ShowOverAnExposedOrientation(bool isPicked)
    {
        ComponentSave scrollBar = GetControl("ScrollBar");
        AddSizeCategory(scrollBar);
        ComponentSave panel = new ComponentSave { Name = "OwnValuePanel", BaseType = "Container" };
        StateSave panelState = new StateSave { Name = "Default", ParentContainer = panel };
        panel.States.Add(panelState);
        panel.Instances.Add(new InstanceSave { Name = "Inner", BaseType = scrollBar.Name, ParentContainer = panel });
        foreach (string name in new[] { "Height", "Orientation", "SizeCategoryState" })
        {
            panelState.Variables.Add(new VariableSave { Name = "Inner." + name, Type = "float", ExposedAsName = "Inner" + name });
        }
        GumProjectSave project = LoadTheme("");
        project.Components.Add(panel);
        _undo.Add(() => project.Components.Remove(panel));

        ScreenSave screen = AddScreen(panel.Name, isSorted: true, Set("Bar.InnerOrientation", Orientation.Horizontal),
            isPicked ? Set("Bar.InnerSizeCategoryState", "Big") : Set("Bar.InnerHeight", 40f));
        GraphicalUiElement inner = Build(screen).GetGraphicalUiElementByName("Inner")!;

        Size(inner).ShouldBe(isPicked ? "60 x 70" : "40 x 0");
    }

    [Theory]
    [InlineData("Height", "50 x 0")]
    [InlineData("Width", "24 x 200")]
    [InlineData("Orientation", "40 x 0")]
    [InlineData("SizeCategoryState", "60 x 70")]
    public void HotReload_ShowsWhatALoadShows(string edited, string expected)
    {
        ComponentSave scrollBar = GetControl("ScrollBar");
        AddSizeCategory(scrollBar);
        GumProjectSave project = LoadTheme("");
        ScreenSave screen = edited switch
        {
            "Height" => AddScreen(scrollBar.Name, isSorted: true, Set("Bar.Height", 40f), Set("Bar.Orientation", Orientation.Horizontal)),
            "Orientation" => AddScreen(scrollBar.Name, isSorted: true, Set("Bar.Height", 40f), Set("Bar.Orientation", Orientation.Vertical)),
            _ => AddScreen(scrollBar.Name, isSorted: true, Set("Bar.Orientation", Orientation.Horizontal)),
        };
        project.Initialize();
        GraphicalUiElement root = screen.ToGraphicalUiElement();
        root.AddToRoot();

        List<VariableSave> variables = screen.DefaultState!.Variables;
        variables.RemoveAll(item => item.Name == "Bar." + edited);
        variables.Add(edited switch
        {
            "Height" => Set("Bar.Height", 50f),
            "Width" => Set("Bar.Width", 200f),
            "Orientation" => Set("Bar.Orientation", Orientation.Horizontal),
            _ => Set("Bar.SizeCategoryState", "Big"),
        });
        if (edited == "Orientation")
        {
            variables.Add(Set("Bar.OrientationCategoryState", "Horizontal"));
        }
        variables.Sort((first, second) => GumProjectSave.CompareNames(first.Name, second.Name));
        project.Initialize();
        Gum.GumHotReloadManager.ApplyDiff(new[] { root }, project, RenderingLibrary.SystemManagers.Default);

        Size(root.GetGraphicalUiElementByName("Bar")!).ShouldBe(expected);
        Size(Build(screen)).ShouldBe(expected);
        root.RemoveFromRoot();
    }

    private ComponentSave GetControl(string name)
    {
        ComponentSave control = LoadTheme("").Components.Single(item => item.Name == "Controls/" + name);
        if (name == "TextBox")
        {
            // The stock LineModeCategory sets only parts of the TextBox, which an instance can't set.
            foreach (StateSave state in control.Categories.Single(item => item.Name == "LineModeCategory").States)
            {
                List<VariableSave> before = state.Variables.ToList();
                _undo.Add(() => state.Variables = before);
                state.SetValue("Height", 111f, "float");
                state.SetValue("HeightUnits", DimensionUnitType.RelativeToParent, "DimensionUnitType");
                state.SetValue("Width", 111f, "float");
                state.SetValue("WidthUnits", DimensionUnitType.RelativeToParent, "DimensionUnitType");
            }
        }
        return control;
    }

    private void AddSizeCategory(ComponentSave component)
    {
        StateSave big = new StateSave { Name = "Big", ParentContainer = component };
        big.SetValue("Height", 60f, "float");
        big.SetValue("Width", 70f, "float");
        StateSaveCategory category = new StateSaveCategory { Name = "SizeCategory" };
        category.States.Add(big);
        component.Categories.Add(category);
        _undo.Add(() => component.Categories.Remove(category));
    }

    /// <summary>A screen with an instance Bar. A save sorts the values by name.</summary>
    private ScreenSave AddScreen(string baseType, bool isSorted, params VariableSave[] values)
    {
        ScreenSave screen = new ScreenSave { Name = "OwnValueScreen" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(state);
        screen.Instances.Add(new InstanceSave { Name = "Bar", BaseType = baseType, ParentContainer = screen });
        state.Variables.AddRange(values);
        if (isSorted)
        {
            state.Variables.Sort((first, second) => GumProjectSave.CompareNames(first.Name, second.Name));
        }
        GumProjectSave project = LoadTheme("");
        project.Screens.Add(screen);
        _undo.Add(() => project.Screens.Remove(screen));
        return screen;
    }

    private static GraphicalUiElement Build(ScreenSave screen) => screen.ToGraphicalUiElement().GetGraphicalUiElementByName("Bar")!;

    private static string Size(GraphicalUiElement visual) => $"{visual.Height} x {visual.Width}";

    private static VariableSave Set(string name, object value) =>
        new VariableSave { Name = name, Type = value.GetType().Name, Value = value, SetsValue = true };
}
