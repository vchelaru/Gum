using Gum.ProjectServices.Editing;
using System;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Expressions;
using Gum.Managers;
using Gum.ProjectServices;
using Gum.Tests.Shared;
using Gum.Wireframe;
using GumRuntime;
using MonoGameGum.Tests;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;

namespace Gum.Presentation.Tests;

/// <summary>
/// The canvas shows the state a game does for a Forms property and a stored category state that disagree (#9747). A game
/// runs the same cases in <c>StoredCategoryStateOnInstanceTests</c>.
/// </summary>
public class StoredCategoryStateCanvasTests : BaseTestClass
{
    private readonly Func<string, ISystemManagers, IRenderable?>? _previousRenderableFunc;
    private readonly GumProjectSave _project;

    public StoredCategoryStateCanvasTests()
    {
        GumExpressionService.Initialize();
        _previousRenderableFunc = ElementSaveExtensions.CustomCreateGraphicalComponentFunc;
        ElementSaveExtensions.CustomCreateGraphicalComponentFunc = (name, _) =>
            ObjectFinder.Self.GumProjectSave?.StandardElements.Any(standard => standard.Name == name) == true
                ? new StateSelectionCanvasHarness.RecordingRenderable()
                : null;
        StandardElementsManager.Self.Initialize();
        ProjectLoadResult result = new ProjectLoader().Load(Path.Combine(TemplatesDirectory.Find(), "FormsTemplate", "GumProject.gumx"));
        _project = result.Project.ShouldNotBeNull(result.ErrorMessage);
        ObjectFinder.Self.GumProjectSave = _project;
    }

    public override void Dispose()
    {
        ElementSaveExtensions.CustomCreateGraphicalComponentFunc = _previousRenderableFunc;
        base.Dispose();
    }

    [Theory]
    [MemberData(nameof(StoredCategoryStateCase.Indexes), MemberType = typeof(StoredCategoryStateCase))]
    public void Canvas_ShowsTheStateAGameShows(int caseIndex)
    {
        StoredCategoryStateCase stateCase = StoredCategoryStateCase.All[caseIndex];

        ShowOnCanvas(stateCase).ShouldBe(stateCase.Expected, stateCase.ToString());
    }

    /// <summary>The state the canvas shows for <paramref name="stateCase"/>. The project is put back afterwards.</summary>
    private string? ShowOnCanvas(StoredCategoryStateCase stateCase)
    {
        string controlName = stateCase.Control == "Button" ? "Controls/ButtonStandard" : "Controls/" + stateCase.Control;
        ComponentSave control = _project.Components.Single(item => item.Name == controlName);
        List<VariableSave> controlVariables = control.DefaultState!.Variables.ToList();
        List<ComponentSave> components = _project.Components.ToList();
        List<ScreenSave> screens = _project.Screens.ToList();
        try
        {
            ScreenSave screen = stateCase.AddTo(_project, control);
            GraphicalUiElement root = StateSelectionCanvasHarness.Show(screen, stateCase.GetShownState(screen));
            return stateCase.GetBox(root).GetAppliedState(stateCase.Category);
        }
        finally
        {
            control.DefaultState.Variables.Clear();
            control.DefaultState.Variables.AddRange(controlVariables);
            _project.Components.Clear();
            _project.Components.AddRange(components);
            _project.Screens.Clear();
            _project.Screens.AddRange(screens);
        }
    }

    /// <summary>A game runs the same cases in <c>ValueUnderCategoryStateInGameTests</c>.</summary>
    [Theory]
    [MemberData(nameof(ValueUnderCategoryStateCase.Indexes), MemberType = typeof(ValueUnderCategoryStateCase))]
    public void Canvas_ShowsAValueUnderACategoryState_WhereAGameDoes(int caseIndex)
    {
        ValueUnderCategoryStateCase stateCase = ValueUnderCategoryStateCase.All[caseIndex];
        List<string> wrong = new List<string>();
        foreach ((string place, ElementSave element, InstanceSave? instance, string row, ScreenSave screen, bool shows) in stateCase.AddTo(_project))
        {
            // Each edit is alone in the project, so one value can't stand in for another.
            List<VariableSave> before = element.DefaultState!.Variables.Select(item => item.Clone()).ToList();
            ValueUnderCategoryStateCase.SetOwn(element, instance, row);

            float width = ValueUnderCategoryStateCase.GetControl(StateSelectionCanvasHarness.Show(screen, screen.DefaultState!)).Width;

            element.DefaultState.Variables = before;
            if (width != (shows || stateCase.IsPickUnknown ? ValueUnderCategoryStateCase.Own : ValueUnderCategoryStateCase.InStates))
            {
                wrong.Add($"{place}: {width}");
            }
        }

        string.Join(", ", wrong).ShouldBe("", stateCase.ToString());
    }

    /// <summary>The edited element itself on the canvas, right after the build and when an edit applies the states again.</summary>
    [Theory]
    [InlineData("ScrollBar", null, null)]
    [InlineData("ScrollBar", "Orientation", "Horizontal")]
    [InlineData("TextBox", null, null)]
    [InlineData("TextBox", "TextWrapping", "Wrap")]
    public void Canvas_ControlInTheShownElement_ShowsItsOwnWidth(string control, string? property, string? value)
    {
        ValueUnderCategoryStateCase stateCase = ValueUnderCategoryStateCase.All.Single(item => item.Control == control &&
            item.ShowsInPanel && item.PanelSets?.Name == property && item.PanelSets?.Value as string == value);
        (_, ElementSave panel, InstanceSave? instance, string row, _, _) = stateCase.AddTo(_project).Single(item => item.Place == "in Panel");
        ValueUnderCategoryStateCase.SetOwn(panel, instance, row);

        StateSelectionCanvasHarness.CanvasSession session = new StateSelectionCanvasHarness.CanvasSession(panel, panel.DefaultState!);
        float afterBuild = session.Root!.GetGraphicalUiElementByName("Inner")!.Width;
        session.ReapplyStateLayers().ShouldBeFalse();

        afterBuild.ShouldBe(ValueUnderCategoryStateCase.Own);
        session.Root!.GetGraphicalUiElementByName("Inner")!.Width.ShouldBe(ValueUnderCategoryStateCase.Own);
    }

    /// <summary>A game runs the same in <c>OwnValueBesideSetterStateTests</c>.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Canvas_HorizontalScrollBar_ShowsItsOwnHeight(bool isHeightLast)
    {
        ScreenSave screen = new ScreenSave { Name = "Bars" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(state);
        InstanceSave bar = new InstanceSave { Name = "Bar", BaseType = "Controls/ScrollBar", ParentContainer = screen };
        screen.Instances.Add(bar);
        _project.Screens.Add(screen);
        VariableSave height = new VariableSave { Name = "Bar.Height", Type = "float", Value = 40f, SetsValue = true };
        state.SetValue("Bar.Orientation", Gum.Forms.Controls.Orientation.Horizontal, "Orientation");
        state.SetValue("Bar.OrientationCategoryState", "Horizontal", "string");
        // A save sorts by name, which puts the Height first.
        state.Variables.Insert(isHeightLast ? state.Variables.Count : 0, height);

        new VariableLocks(screen, bar, state).IsLocked("Height").ShouldBeFalse();
        StateSelectionCanvasHarness.Show(screen, state).GetGraphicalUiElementByName("Bar")!.Height.ShouldBe(40f);
    }

    /// <summary>A game runs the same in <c>OwnValueBesideSetterStateTests</c>.</summary>
    [Theory]
    [InlineData("Vertical", false, "60 x 70")]
    [InlineData("Horizontal", false, "60 x 70")]
    [InlineData("Horizontal", true, "40 x 70")]
    public void Canvas_PickedSizeState_ShowsOverOrientationsState_AndUnderOwnValues(string orientation, bool isHeightSet, string expected)
    {
        ComponentSave scrollBar = _project.Components.Single(item => item.Name == "Controls/ScrollBar");
        StateSave big = new StateSave { Name = "Big", ParentContainer = scrollBar };
        big.SetValue("Height", 60f, "float");
        big.SetValue("Width", 70f, "float");
        StateSaveCategory category = new StateSaveCategory { Name = "SizeCategory" };
        category.States.Add(big);
        scrollBar.Categories.Add(category);
        ScreenSave screen = new ScreenSave { Name = "Bars" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(state);
        screen.Instances.Add(new InstanceSave { Name = "Bar", BaseType = scrollBar.Name, ParentContainer = screen });
        _project.Screens.Add(screen);
        if (isHeightSet)
        {
            state.SetValue("Bar.Height", 40f, "float");
        }
        state.SetValue("Bar.Orientation", Enum.Parse<Gum.Forms.Controls.Orientation>(orientation), "Orientation");
        if (orientation == "Horizontal")
        {
            state.SetValue("Bar.OrientationCategoryState", "Horizontal", "string");
        }
        state.SetValue("Bar.SizeCategoryState", "Big", "SizeCategory");

        StateSelectionCanvasHarness.CanvasSession session = new StateSelectionCanvasHarness.CanvasSession(screen, state);
        GraphicalUiElement bar = session.Root!.GetGraphicalUiElementByName("Bar")!;
        string afterBuild = $"{bar.Height} x {bar.Width}";
        session.ReapplyStateLayers();

        afterBuild.ShouldBe(expected);
        $"{bar.Height} x {bar.Width}".ShouldBe(expected);
    }

    [Fact]
    public void Canvas_TreeViewItself_ShowsItsOwnWidth()
    {
        // No Forms control applies its category.
        (_, ElementSave treeView, _, string row, _, _) = ValueUnderCategoryStateCase.All.Single(item => item.Control == "TreeView")
            .AddTo(_project).Single(item => item.Place == "itself");
        ValueUnderCategoryStateCase.SetOwn(treeView, instance: null, row);

        StateSelectionCanvasHarness.Show(treeView, treeView.DefaultState!).Width.ShouldBe(ValueUnderCategoryStateCase.Own);
    }

    [Fact]
    public void Canvas_SelectedStateStoresAnotherOrientationState_KeepsTheInstancesOrientation()
    {
        ElementSave panel = ValueUnderCategoryStateCase.All.Single(item => item.Control == "ScrollBar" && item.PanelSets != null)
            .AddTo(_project).Single(item => item.Place == "in Panel").Element;
        StateSave lit = new StateSave { Name = "Lit", ParentContainer = panel };
        lit.SetValue("Inner.OrientationCategoryState", "Vertical", "OrientationCategory");
        StateSaveCategory mode = new StateSaveCategory { Name = "ModeCategory" };
        mode.States.Add(lit);
        panel.Categories.Add(mode);

        GraphicalUiElement root = StateSelectionCanvasHarness.Show(panel, lit);

        root.GetGraphicalUiElementByName("Inner")!.GetAppliedState("OrientationCategory").ShouldBe("Horizontal");
    }

    /// <summary>A game runs the same in <c>ValueUnderCategoryStateInGameTests</c>.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Canvas_OrientationSetThroughAnExposedVariable_ShowsTheWidthInAnyOrder(bool isWidthLast)
    {
        ScreenSave screen = ValueUnderCategoryStateCase.AddExposedOrientationTo(_project, isWidthLast);

        GraphicalUiElement root = StateSelectionCanvasHarness.Show(screen, screen.DefaultState!);

        ValueUnderCategoryStateCase.GetControl(root).Width.ShouldBe(ValueUnderCategoryStateCase.Own);
    }

    [Theory]
    // A text box that does not wrap shows Multi as MultiNoWrap, as in a game.
    [InlineData("TextBox", "LineModeCategory", "(N1) > 10 && (N1) < 99 ? \"Multi\" : \"Single\"", "MultiNoWrap")]
    [InlineData("TextBox", "LineModeCategory", "N1 * N1 > 100 ? \"Multi\" : \"Single\"", "MultiNoWrap")]
    [InlineData("ScrollBar", "OrientationCategory", "(N1) > 10 && (N1) < 99 ? \"Horizontal\" : \"Vertical\"", "Horizontal")]
    [InlineData("ScrollBar", "OrientationCategory", "N1 * N1 > 100 ? \"Horizontal\" : \"Vertical\"", "Horizontal")]
    public void Canvas_LineReadsANameTwice_ShowsTheStateItPicks(string control, string category, string right, string expected)
    {
        BehaviorSave behavior = _project.Behaviors.Single(item => item.Name == control + "Behavior");
        behavior.FormsProperties.Add(new VariableSave { Name = "N1", Type = "float", Value = 1f, SetsValue = true });
        behavior.ToolOnlyVariableReferences.RemoveAll(line => line.StartsWith(category + "State"));
        behavior.ToolOnlyVariableReferences.Add($"{category}State = {right}");
        StoredCategoryStateCase stateCase = new StoredCategoryStateCase(control, category, "N1", expected, Instance: 20f);
        ScreenSave screen = stateCase.AddTo(_project, _project.Components.Single(item => item.Name == "Controls/" + control));

        GraphicalUiElement root = StateSelectionCanvasHarness.Show(screen, screen.DefaultState!);

        stateCase.GetBox(root).GetAppliedState(category).ShouldBe(expected);
    }

    [Fact]
    public void SliderStateStoresItsThumbsState_ThumbShowsIt()
    {
        ScreenSave screen = new ScreenSave { Name = "SliderScreen" };
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
        screen.Instances.Add(new InstanceSave { Name = "Box", BaseType = "Controls/Slider", ParentContainer = screen });
        screen.DefaultState!.Variables.Add(new VariableSave { Name = "Box.IsEnabled", Type = "bool", Value = false, SetsValue = true });
        screen.DefaultState.Variables.Add(new VariableSave { Name = "Box.SliderCategoryState", Type = "SliderCategory", Value = "Disabled", SetsValue = true });
        _project.Screens.Add(screen);

        GraphicalUiElement root = StateSelectionCanvasHarness.Show(screen, screen.DefaultState!);

        root.GetGraphicalUiElementByName("Box")!.GetGraphicalUiElementByName("ThumbInstance")!.GetAppliedState("ButtonCategory").ShouldBe("Disabled");
    }

    [Fact]
    public void Follow_BuildThrows_LeavesNoObserver()
    {
        FormsSetterStates sut = new FormsSetterStates();

        Should.Throw<InvalidOperationException>(() => sut.Follow(() =>
        {
            GraphicalUiElement.FormsPropertyObserver.ShouldBeSameAs(sut);
            throw new InvalidOperationException();
        }));

        GraphicalUiElement.FormsPropertyObserver.ShouldBeNull();
    }
    [Theory]
    [InlineData("Button", "ButtonCategory")]
    [InlineData("TextBox", "TextBoxCategory")]
    public void Canvas_EveryIsEnabledAndStoredStateCombination_ShowsTheStateAGameShows(string control, string category)
    {
        List<string> differences = new List<string>();
        int index = 0;
        foreach (StoredCategoryStateCase stateCase in StoredCategoryStateCase.GetIsEnabledCombinations(control, category))
        {
            if (!SweepScale.Includes(index++))
            {
                continue;
            }
            string? expected = stateCase.KeepsRowStateOnCanvas ? stateCase.RowState : stateCase.Expected;
            string? shown = ShowOnCanvas(stateCase);
            if (shown != expected)
            {
                differences.Add($"{shown} instead of {expected}: {stateCase}");
            }
        }

        differences.ShouldBeEmpty();
    }
}
