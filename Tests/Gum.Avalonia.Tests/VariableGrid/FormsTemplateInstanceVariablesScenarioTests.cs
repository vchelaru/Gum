using Avalonia.Headless.XUnit;
using AvaloniaDataUi.Controls;
using Gum.Avalonia.Tests.Harness;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Forms;
using Gum.Forms.Controls;
using Gum.Managers;
using Gum.Startup;
using Gum.ToolStates;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using ToolsUtilities;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>
/// The Variables tab for an instance of a shipped Forms control. Loads the real Standard template,
/// so what the tab shows is what a user who just ran Add Forms sees.
/// </summary>
public class FormsTemplateInstanceVariablesScenarioTests
{
    [AvaloniaFact]
    public void ScrollBarInstance_ShowsOrientation_NotTheOrientationCategoryState()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        InstanceSave scrollBar = AddStandardInstance(grid, "ScrollBarInstance", "Controls/ScrollBar");

        grid.Select(scrollBar);

        grid.ShownMemberNames().ShouldContain("ScrollBarInstance.Orientation");
        grid.ShownMemberNames().ShouldNotContain("ScrollBarInstance.OrientationCategoryState");
        grid.ShownMemberNames().ShouldNotContain("ScrollBarInstance.ScrollBarCategoryState");
    }

    [AvaloniaFact]
    public void ScrollBarInstance_PickingHorizontalOrientation_DrivesTheHiddenState_AndVerticalClearsIt()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        InstanceSave scrollBar = AddStandardInstance(grid, "ScrollBarInstance", "Controls/ScrollBar");
        ElementSave owner = grid.SelectedState.SelectedElement!;
        grid.Select(scrollBar);

        grid.PickComboItem("Orientation", "Horizontal");

        VariableGridHarness.StoredValue(owner, "ScrollBarInstance.OrientationCategoryState").ShouldBe("Horizontal");

        grid.PickComboItem("Orientation", "Vertical");

        VariableGridHarness.StoredValue(owner, "ScrollBarInstance.OrientationCategoryState").ShouldBeNull();
    }

    [AvaloniaFact]
    public void SliderInstance_PickingVerticalOrientation_DrivesTheHiddenState_AndHorizontalClearsIt()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        InstanceSave slider = AddStandardInstance(grid, "Volume", "Controls/Slider");
        ElementSave owner = grid.SelectedState.SelectedElement!;
        grid.Select(slider);
        grid.ShownMemberNames().ShouldContain("Volume.Orientation");
        grid.ShownMemberNames().ShouldNotContain("Volume.OrientationCategoryState");
        grid.ComboText("Orientation").ShouldBe("Horizontal");

        grid.PickComboItem("Orientation", "Vertical");

        VariableGridHarness.StoredValue(owner, "Volume.OrientationCategoryState").ShouldBe("Vertical");
        VariableGridHarness.StoredValue(owner, "Volume.ThumbInstance.Y").ShouldBe(100f);

        grid.PickComboItem("Orientation", "Horizontal");

        VariableGridHarness.StoredValue(owner, "Volume.OrientationCategoryState").ShouldBeNull();
        VariableGridHarness.StoredValue(owner, "Volume.ThumbInstance.Y").ShouldBeNull();
    }

    [AvaloniaFact]
    public void HorizontalScrollBarInstance_SizeRowsAreEditable_AndTheSavedOrderPutsHeightBeforeOrientation()
    {
        using EnumFixups fixups = new EnumFixups();
        using VariableGridHarness grid = new VariableGridHarness();
        InstanceSave scrollBar = AddStandardInstance(grid, "Bar", "Controls/ScrollBar");
        ElementSave owner = grid.SelectedState.SelectedElement!;
        grid.Select(scrollBar);
        grid.PickComboItem("Orientation", "Horizontal");

        foreach (string row in new[] { "Height", "HeightUnits", "Width", "WidthUnits" })
        {
            grid.Member(row).IsReadOnly.ShouldBeFalse(row);
        }
        grid.TypeAndEnter("Height", "40");
        grid.TypeAndEnter("Width", "200");
        VariableGridHarness.StoredValue(owner, "Bar.Height").ShouldBe(40f);

        grid.Project.SaveAndReload();
        ElementSave screen = grid.Project.Project.Screens.Single(item => item.Name == "TemplateScreen");
        string.Join(", ", screen.DefaultState!.Variables.Select(item => item.Name))
            .ShouldBe("Bar.Height, Bar.Orientation, Bar.OrientationCategoryState, Bar.Width");
    }

    [AvaloniaFact]
    public void ScrollViewerInstance_UncheckingIsEnabled_StoresNoStateItsCategoryLacks()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        InstanceSave scrollViewer = AddStandardInstance(grid, "Sv", "Controls/ScrollViewer");
        ElementSave owner = grid.SelectedState.SelectedElement!;
        grid.Select(scrollViewer);

        grid.Editor<CheckBoxDisplay>("IsEnabled").CheckBox.IsChecked = false;
        grid.Settle();

        VariableGridHarness.StoredValue(owner, "Sv.IsEnabled").ShouldBe(false);
        VariableGridHarness.StoredValue(owner, "Sv.ScrollViewerCategoryState").ShouldBeNull();
        TestAppBuilder.Services.GetRequiredService<IErrorChecker>()
            .GetErrorsFor(owner, grid.Project.Project).ShouldBeEmpty();
    }

    [AvaloniaFact]
    public void ScrollBarInstance_HorizontalOrientation_SurvivesSaveAndReload()
    {
        using EnumFixups fixups = new EnumFixups();
        using VariableGridHarness grid = new VariableGridHarness();
        InstanceSave scrollBar = AddStandardInstance(grid, "ScrollBarInstance", "Controls/ScrollBar");
        grid.Select(scrollBar);
        grid.PickComboItem("Orientation", "Horizontal");

        grid.Project.SaveAndReload();
        ElementSave screen = grid.Project.Project.Screens.Single(item => item.Name == "TemplateScreen");
        grid.Select(screen);
        grid.Select(screen.Instances.Single(item => item.Name == "ScrollBarInstance"));

        grid.ComboText("Orientation").ShouldBe("Horizontal");
        VariableGridHarness.StoredValue(screen, "ScrollBarInstance.OrientationCategoryState").ShouldBe("Horizontal");
    }

    [AvaloniaFact]
    public void ScrollBarInstance_AuthoredWithOnlyTheHorizontalState_ReloadsAsHorizontalOrientation()
    {
        using EnumFixups fixups = new EnumFixups();
        using VariableGridHarness grid = new VariableGridHarness();
        InstanceSave scrollBar = AddStandardInstance(grid, "ScrollBarInstance", "Controls/ScrollBar");
        grid.SelectedState.SelectedElement!.DefaultState!.SetValue(
            "ScrollBarInstance.OrientationCategoryState", "Horizontal", "OrientationCategory");

        grid.Project.SaveAndReload();
        ElementSave screen = grid.Project.Project.Screens.Single(item => item.Name == "TemplateScreen");
        grid.Select(screen);
        grid.Select(screen.Instances.Single(item => item.Name == "ScrollBarInstance"));

        grid.ComboText("Orientation").ShouldBe("Horizontal");
        VariableGridHarness.StoredValue(screen, "ScrollBarInstance.OrientationCategoryState").ShouldBe("Horizontal");
    }

    [AvaloniaFact]
    public void ScrollViewerComponent_KeepsItsHorizontalScrollBarHorizontal_WhenSelected()
    {
        using EnumFixups fixups = new EnumFixups();
        using VariableGridHarness grid = new VariableGridHarness();
        AddStandardInstance(grid, "ScrollViewerInstance", "Controls/ScrollViewer");
        ComponentSave scrollViewer = grid.Project.Project.Components.Single(item => item.Name == "Controls/ScrollViewer");

        grid.Select(scrollViewer);
        grid.Select(scrollViewer.Instances.Single(item => item.Name == "HorizontalScrollBarInstance"));

        VariableGridHarness.StoredValue(scrollViewer, "HorizontalScrollBarInstance.OrientationCategoryState").ShouldBe("Horizontal");
        VariableGridHarness.StoredValue(scrollViewer, "HorizontalScrollBarInstance.Orientation").ShouldBe(Gum.Forms.Controls.Orientation.Horizontal);
    }

    [AvaloniaFact]
    public void ScrollViewerInstance_AlreadyAuthoringTheCategoryState_KeepsShowingIt()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        InstanceSave scrollViewer = AddStandardInstance(grid, "ScrollViewerInstance", "Controls/ScrollViewer");
        ElementSave owner = grid.SelectedState.SelectedElement!;
        owner.DefaultState!.SetValue("ScrollViewerInstance.ScrollViewerCategoryState", "Focused", "ScrollViewerCategory");

        grid.Select(owner);
        grid.Select(scrollViewer);

        grid.ShownMemberNames().ShouldContain("ScrollViewerInstance.ScrollViewerCategoryState");
    }

    [AvaloniaFact]
    public void ScrollViewerInstance_DoesNotShowTheScrollViewerCategoryState()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        InstanceSave scrollViewer = AddStandardInstance(grid, "ScrollViewerInstance", "Controls/ScrollViewer");

        grid.Select(scrollViewer);

        grid.ShownMemberNames().ShouldNotContain("ScrollViewerInstance.ScrollViewerCategoryState");
    }

    [AvaloniaTheory]
    [InlineData("Controls/ItemsControl")]
    [InlineData("Controls/ListBox")]
    [InlineData("Controls/ScrollViewer")]
    [InlineData("Controls/Window")]
    [InlineData("Controls/DialogBox")]
    [InlineData("Controls/SettingsView")]
    public void ControlWithInternals_DoesNotShowContainerStructureVariables(string type)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        InstanceSave instance = AddStandardInstance(grid, "ControlInstance", type);

        grid.Select(instance);

        string[] shown = grid.ShownMemberNames().ToArray();
        foreach (string variable in new[] { "ContainedType", "ChildrenLayout", "ClipsChildren", "IsRenderTarget", "ExposeChildrenEvents" })
        {
            shown.ShouldNotContain("ControlInstance." + variable);
        }
    }

    [AvaloniaFact]
    public void PanelInstance_ShowsAllContainerStructureVariables()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        InstanceSave instance = AddStandardInstance(grid, "PanelInstance", "Controls/Panel");

        grid.Select(instance);

        string[] shown = grid.ShownMemberNames().ToArray();
        foreach (string variable in new[] { "ContainedType", "ChildrenLayout", "ClipsChildren", "IsRenderTarget", "ExposeChildrenEvents" })
        {
            shown.ShouldContain("PanelInstance." + variable);
        }
    }

    [AvaloniaFact]
    public void StackPanelInstance_ShowsStructureVariables_ExceptTheOrientationDrivenChildrenLayout()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        InstanceSave instance = AddStandardInstance(grid, "StackPanelInstance", "Controls/StackPanel");

        grid.Select(instance);

        string[] shown = grid.ShownMemberNames().ToArray();
        shown.ShouldContain("StackPanelInstance.Orientation");
        shown.ShouldNotContain("StackPanelInstance.ChildrenLayout");
        shown.ShouldContain("StackPanelInstance.ClipsChildren");
        shown.ShouldContain("StackPanelInstance.IsRenderTarget");
    }

    [AvaloniaTheory]
    [InlineData("Controls/ItemsControl")]
    [InlineData("Controls/ScrollViewer")]
    [InlineData("Controls/Window")]
    public void ControlWithInternals_AlreadyAuthoringClipsChildren_KeepsShowingIt(string type)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        InstanceSave instance = AddStandardInstance(grid, "ControlInstance", type);
        ElementSave owner = grid.SelectedState.SelectedElement!;
        owner.DefaultState!.SetValue("ControlInstance.ClipsChildren", true, "bool");

        grid.Select(owner);
        grid.Select(instance);

        grid.ShownMemberNames().ShouldContain("ControlInstance.ClipsChildren");
        grid.ShownMemberNames().ShouldNotContain("ControlInstance.IsRenderTarget");
    }

    // One screen for all of them, because loading the template is most of the time.
    [AvaloniaFact]
    public void FormsPropertyOnAnInstance_ShowsTheStoredValue_AndSettingItStoresTheNewOne()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        LoadStandardTemplate(grid.Project);
        ScreenSave screen = grid.Project.AddScreen("TemplateScreen");
        (string Control, string Property, string Type, object Stored, object Set)[] cases =
        {
            ("ScrollViewer", "HorizontalScrollBarVisibility", "ScrollBarVisibility", ScrollBarVisibility.Hidden, ScrollBarVisibility.Auto),
            ("CheckBox", "IsChecked", "bool", true, false),
            ("Slider", "Value", "double", 2.0, 3.0),
            ("Slider", "IsSnapToTickEnabled", "bool", true, false),
            ("TextBox", "AcceptsReturn", "bool", true, false),
            ("TextBox", "TextWrapping", "TextWrapping", TextWrapping.Wrap, TextWrapping.NoWrap),
            ("TextBox", "Placeholder", "string", "Find", "Search"),
        };
        foreach (string control in cases.Select(item => item.Control).Distinct())
        {
            grid.Project.AddInstance(screen, control, "Controls/" + control);
        }
        foreach ((string control, string property, string type, object stored, _) in cases)
        {
            screen.DefaultState!.SetValue($"{control}.{property}", stored, type);
        }

        foreach ((string control, string property, _, object stored, object set) in cases)
        {
            string name = $"{control}.{property}";
            grid.Select(screen.Instances.Single(item => item.Name == control));
            Shown(name, stored).ShouldBe(stored.ToString(), name);

            Set(name, set);

            Shown(name, set).ShouldBe(set.ToString(), name);
            ShouldHold(VariableGridHarness.StoredValue(screen, name), set, name);
            ShouldHold(VariableGridHarness.StoredValue(grid.ReadSaved(screen), name), set is Enum ? (int)set : set, name);
        }

        // The type too, because ShouldBe on an object takes 3f for 3.0.
        static void ShouldHold(object? actual, object expected, string name)
        {
            actual.ShouldBe(expected, name);
            actual!.GetType().ShouldBe(expected.GetType(), name);
        }

        string? Shown(string name, object value) => value switch
        {
            Enum => grid.ComboText(name),
            bool => grid.Editor<CheckBoxDisplay>(name).CheckBox.IsChecked.ToString(),
            _ => grid.FieldText(name),
        };

        void Set(string name, object value)
        {
            switch (value)
            {
                case Enum:
                    grid.PickComboItem(name, value.ToString()!);
                    break;
                case bool:
                    grid.Input.Click(grid.Editor<CheckBoxDisplay>(name).CheckBox);
                    grid.Settle();
                    break;
                default:
                    grid.TypeAndLeave(name, value.ToString()!);
                    break;
            }
        }
    }

    // A project file can name the type "double" or "System.Double".
    [AvaloniaFact]
    public void SliderInstance_MaximumStoredAsDouble_Shows_AndTypingKeepsOneVariable()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        InstanceSave slider = AddStandardInstance(grid, "Slider", "Controls/Slider");
        ElementSave screen = grid.SelectedState.SelectedElement!;
        screen.DefaultState!.SetValue("Slider.Maximum", 1.0, "double");
        grid.Select(slider);
        grid.FieldText("Maximum").ShouldBe("1");

        grid.TypeAndEnter("Maximum", "4");

        screen.DefaultState.Variables.Where(item => item.Name == "Slider.Maximum").ShouldHaveSingleItem().Value.ShouldBeOfType<double>().ShouldBe(4.0);
        grid.Project.SaveAndReload();
        screen = grid.Project.Project.Screens.Single(item => item.Name == "TemplateScreen");
        screen.DefaultState!.Variables.Where(item => item.Name == "Slider.Maximum").ShouldHaveSingleItem().Value.ShouldBeOfType<double>().ShouldBe(4.0);
        grid.Select(screen.Instances.Single());
        grid.FieldText("Maximum").ShouldBe("4");
    }

    /// <summary>Loads the Standard template into the harness's project and adds an instance of <paramref name="type"/> to a new screen.</summary>
    internal static InstanceSave AddStandardInstance(VariableGridHarness grid, string instanceName, string type)
    {
        LoadStandardTemplate(grid.Project);
        ScreenSave screen = grid.Project.AddScreen("TemplateScreen");
        return grid.Project.AddInstance(screen, instanceName, type);
    }

    /// <summary>
    /// Copies the Standard Forms template (and the behaviors it points at) into the fixture's folder
    /// and opens it through the tool's own load path.
    /// </summary>
    internal static void LoadStandardTemplate(ToolProjectFixture fixture)
    {
        string templates = FindTemplatesDirectory();
        string target = Path.Combine(fixture.ProjectFolder, "Templates");
        CopyDirectory(Path.Combine(templates, "FormsTemplate"), Path.Combine(target, "FormsTemplate"));
        CopyDirectory(Path.Combine(templates, "FormsBehaviors"), Path.Combine(target, "FormsBehaviors"));

        string projectFile = Path.Combine(target, "FormsTemplate", "GumProject.gumx");
        fixture.OpenProject(projectFile);
    }

    private static void CopyDirectory(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (string file in Directory.GetFiles(source))
        {
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)), overwrite: true);
        }
        foreach (string directory in Directory.GetDirectories(source))
        {
            CopyDirectory(directory, Path.Combine(target, Path.GetFileName(directory)));
        }
    }

    /// <summary>
    /// The repo's templates folder. <c>GUM_TEMPLATES_DIR</c> points it at another copy, such as a
    /// checkout of <c>origin/main</c>, for the "before" half of a screenshot.
    /// </summary>
    internal static string FindTemplatesDirectory()
    {
        string? overridePath = Environment.GetEnvironmentVariable("GUM_TEMPLATES_DIR");
        if (!string.IsNullOrEmpty(overridePath))
        {
            return overridePath;
        }
        string current = AppContext.BaseDirectory;
        for (int i = 0; i < 12; i++)
        {
            string candidate = Path.Combine(current, "Tools", "Gum.ProjectServices", "Templates");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }
            string? parent = Path.GetDirectoryName(current);
            if (string.IsNullOrEmpty(parent) || parent == current)
            {
                break;
            }
            current = parent;
        }
        throw new InvalidOperationException("could not locate the templates directory from " + AppContext.BaseDirectory);
    }
}
