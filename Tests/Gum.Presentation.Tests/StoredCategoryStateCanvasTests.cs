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
        string controlName = stateCase.Control == "Button" ? "Controls/ButtonStandard" : "Controls/" + stateCase.Control;
        ScreenSave screen = stateCase.AddTo(_project, _project.Components.Single(item => item.Name == controlName));

        GraphicalUiElement root = StateSelectionCanvasHarness.Show(screen, stateCase.GetShownState(screen));

        stateCase.GetBox(root).GetAppliedState(stateCase.Category).ShouldBe(stateCase.Expected, stateCase.ToString());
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
}
