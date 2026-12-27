using System;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Forms;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Gum.Wireframe;
using GumRuntime;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// RefreshStyles keeps the text of a row, the IsChecked of a control made around an existing visual, and the state an
/// instance picks, while a changed project value still shows.
/// </summary>
public class RefreshStylesItemTextAndStateTests : FileThemeInputTestBase
{
    private static void Refresh() => Gum.GumService.Default.RefreshStyles();

    private static ComponentSave Component(GumProjectSave project, string name) =>
        project.Components.Single(component => component.Name == "Controls/" + name);

    private static ListBox ListWithTemplateRow()
    {
        ListBox list = new ListBox
        {
            FrameworkElementTemplate = FormsUtilities.CreateFromFileListBoxItemTemplate("Controls/ListBoxItem")
        };
        list.AddToRoot();
        list.Items.Add("mine");
        return list;
    }

    private static TextRuntime TextOf(FrameworkElement control) =>
        (TextRuntime)control.Visual.GetGraphicalUiElementByName("TextInstance")!;

    private static CheckBox CheckBoxAroundVisual(GumProjectSave project)
    {
        InteractiveGue visual = new InteractiveGue();
        Component(project, "CheckBox").SetGraphicalUiElement(visual, RenderingLibrary.SystemManagers.Default);
        CheckBox checkBox = new CheckBox(visual);
        checkBox.AddToRoot();
        return checkBox;
    }

    private static StateSave AddState(StateSaveCategory category, ComponentSave component, string name, float width, float height)
    {
        StateSave state = new StateSave { Name = name, ParentContainer = component };
        state.SetValue("Width", width, "float");
        state.SetValue("Height", height, "float");
        category.States.Add(state);
        return state;
    }

    // The ScrollBar's component gets a Sizes category while the test runs; the project is shared by other tests.
    private static void WithSizes(Action<GumProjectSave, StateSave> test)
    {
        GumProjectSave project = LoadTheme("");
        ComponentSave bar = Component(project, "ScrollBar");
        StateSaveCategory category = new StateSaveCategory { Name = "Sizes" };
        StateSave big = AddState(category, bar, "Big", 60, 70);
        bar.Categories.Add(category);
        try
        {
            test(project, big);
        }
        finally
        {
            bar.Categories.Remove(category);
        }
    }

    private ScrollBar PlaceBigScrollBar(GumProjectSave project, float? ownWidth = null, bool isHorizontal = false) =>
        Place<ScrollBar>(project, "ScrollBar", (screen, _) =>
        {
            screen.DefaultState.Variables.Add(
                new VariableSave { Name = "Box.SizesState", Type = "Sizes", Value = "Big", SetsValue = true });
            if (isHorizontal)
            {
                screen.DefaultState.SetValue("Box.Orientation", Orientation.Horizontal, "Orientation");
            }
            if (ownWidth != null)
            {
                screen.DefaultState.SetValue("Box.Width", ownWidth.Value, "float");
            }
        });

    [Fact]
    public void RefreshStyles_RowFromTemplate_KeepsItsText()
    {
        LoadTheme("");
        ListBox list = ListWithTemplateRow();

        Refresh();

        TextOf(list.ListBoxItems[0]).Text.ShouldBe("mine");
    }

    [Fact]
    public void RefreshStyles_RowFromTemplate_ShowsAChangedStyle()
    {
        GumProjectSave project = LoadTheme("");
        ListBox list = ListWithTemplateRow();
        StateSave state = Component(project, "ListBoxItem").DefaultState!;
        VariableSave? before = state.GetVariableSave("TextInstance.X");
        object? oldValue = before?.Value;
        try
        {
            state.SetValue("TextInstance.X", 17f, "float");

            Refresh();

            TextOf(list.ListBoxItems[0]).X.ShouldBe(17);
            TextOf(list.ListBoxItems[0]).Text.ShouldBe("mine");
        }
        finally
        {
            if (before == null)
            {
                state.Variables.RemoveAll(variable => variable.Name == "TextInstance.X");
            }
            else
            {
                before.Value = oldValue;
            }
        }
    }

    [Fact]
    public void RefreshStyles_MenuItemShowingAnObject_KeepsItsText()
    {
        GumProjectSave project = LoadTheme("");
        InteractiveGue visual = (InteractiveGue)Component(project, "MenuItem").ToGraphicalUiElement();
        visual.AddToRoot();
        MenuItem item = (MenuItem)visual.FormsControlAsObject!;
        item.UpdateToObject("mine");

        Refresh();

        item.Header.ShouldBe("mine");
    }

    [Fact]
    public void RefreshStyles_ControlAroundAVisual_KeepsIsChecked()
    {
        CheckBox checkBox = CheckBoxAroundVisual(LoadTheme(""));
        checkBox.IsChecked = true;

        Refresh();

        checkBox.IsChecked.ShouldBe(true);
    }

    [Fact]
    public void RefreshStyles_ControlAroundAVisual_ShowsAChangedIsChecked()
    {
        GumProjectSave project = LoadTheme("");
        CheckBox checkBox = CheckBoxAroundVisual(project);
        VariableSave isChecked = Component(project, "CheckBox").DefaultState!.GetVariableSave("IsChecked")!;
        object? oldValue = isChecked.Value;
        try
        {
            isChecked.Value = true;

            Refresh();

            checkBox.IsChecked.ShouldBe(true);
        }
        finally
        {
            isChecked.Value = oldValue;
        }
    }

    [Fact]
    public void RefreshStyles_StatePickedOnAnInstance_Stays() => WithSizes((project, _) =>
    {
        ScrollBar bar = PlaceBigScrollBar(project);
        (bar.Visual.Width, bar.Visual.Height).ShouldBe((60, 70));

        Refresh();

        (bar.Visual.Width, bar.Visual.Height).ShouldBe((60, 70));
    });

    [Fact]
    public void RefreshStyles_StatePickedOnAnInstance_ShowsAChangedState() => WithSizes((project, big) =>
    {
        ScrollBar bar = PlaceBigScrollBar(project);
        big.SetValue("Width", 90f, "float");

        Refresh();

        (bar.Visual.Width, bar.Visual.Height).ShouldBe((90, 70));
    });

    [Fact]
    public void RefreshStyles_StatePickedOnAnInstance_StaysUnderTheInstancesOwnValue() => WithSizes((project, _) =>
    {
        ScrollBar bar = PlaceBigScrollBar(project, ownWidth: 33);
        (bar.Visual.Width, bar.Visual.Height).ShouldBe((33, 70));

        Refresh();

        (bar.Visual.Width, bar.Visual.Height).ShouldBe((33, 70));
    });

    [Fact]
    public void RefreshStyles_StatePickedOnAHorizontalInstance_Stays() => WithSizes((project, _) =>
    {
        ScrollBar bar = PlaceBigScrollBar(project, isHorizontal: true);
        bar.Orientation.ShouldBe(Orientation.Horizontal);
        (bar.Visual.Width, bar.Visual.Height).ShouldBe((60, 70));

        Refresh();

        (bar.Visual.Width, bar.Visual.Height).ShouldBe((60, 70));
    });

    [Fact]
    public void RefreshStyles_OrientationSetInCode_StaysOverThePickedState() => WithSizes((project, _) =>
    {
        ScrollBar bar = PlaceBigScrollBar(project);
        bar.Orientation = Orientation.Horizontal;
        (float, float) before = (bar.Visual.Width, bar.Visual.Height);

        Refresh();

        (bar.Visual.Width, bar.Visual.Height).ShouldBe(before);
    });
}
