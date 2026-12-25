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
