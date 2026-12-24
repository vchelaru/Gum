using Avalonia.Headless.XUnit;
using Gum.Avalonia.Tests.Harness;
using Gum.Avalonia.Tests.VariableGrid;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Expressions;
using Gum.Presentation.Tests;
using Gum.Reflection;
using Gum.Tests.Shared;
using Gum.Wireframe;
using GumRuntime;
using Microsoft.Extensions.DependencyInjection;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// The canvas of a project saved and opened by the tool shows the state a game does for a Forms property and a stored
/// category state that disagree (#9747). <c>StoredCategoryStateCanvasTests</c> runs the cases on a project loaded without
/// the tool, and <c>StoredCategoryStateOnInstanceTests</c> in a game.
/// </summary>
public class StoredCategoryStateToolLoadTests : IDisposable
{
    private readonly Func<string, ISystemManagers, IRenderable?>? _previousRenderableFunc = ElementSaveExtensions.CustomCreateGraphicalComponentFunc;
    private readonly Gum.ElementTypeRegistry _previousTypes = Gum.ElementTypeRegistry.Base.Snapshot();

    public StoredCategoryStateToolLoadTests()
    {
        GumExpressionService.Initialize();
        // A type another scenario registered would be created in place of the renderables below.
        Gum.ElementTypeRegistry.Base.Clear();
        ElementSaveExtensions.CustomCreateGraphicalComponentFunc = (name, _) => new StateSelectionCanvasHarness.RecordingRenderable();
    }

    public void Dispose()
    {
        ElementSaveExtensions.CustomCreateGraphicalComponentFunc = _previousRenderableFunc;
        Gum.ElementTypeRegistry.Base.Restore(_previousTypes);
    }

    [AvaloniaFact]
    public void Canvas_AfterTheToolsLoad_ShowsTheStatesAGameShows()
    {
        using EnumFixups enumFixups = new EnumFixups();
        using ToolProjectFixture fixture = new ToolProjectFixture("GumStoredCategoryState");
        FormsTemplateInstanceVariablesScenarioTests.LoadStandardTemplate(fixture);
        List<ElementSave> shipped = fixture.Project.AllElements.ToList();
        List<string> screenNames = new List<string>();
        foreach (StoredCategoryStateCase stateCase in StoredCategoryStateCase.All)
        {
            // One load for all the cases, so each gets its own copy of the control to change.
            string suffix = screenNames.Count.ToString();
            string controlName = stateCase.Control == "Button" ? "Controls/ButtonStandard" : "Controls/" + stateCase.Control;
            ComponentSave control = fixture.Project.Components.Single(item => item.Name == controlName).Clone();
            control.Name = "StoredStateControl" + suffix;
            fixture.Project.Components.Add(control);
            screenNames.Add(stateCase.AddTo(fixture.Project, control, suffix).Name);
        }
        foreach (ElementSave added in fixture.Project.AllElements.Except(shipped).ToList())
        {
            UseEnums(added);
            (added is ScreenSave ? fixture.Project.ScreenReferences : fixture.Project.ComponentReferences).Add(new ElementReference
            {
                Name = added.Name,
                ElementType = added is ScreenSave ? ElementType.Screen : ElementType.Component
            });
        }
        fixture.SaveAndReload();

        List<string> differences = new List<string>();
        for (int i = 0; i < screenNames.Count; i++)
        {
            StoredCategoryStateCase stateCase = StoredCategoryStateCase.All[i];
            ScreenSave screen = fixture.Project.Screens.Single(item => item.Name == screenNames[i]);
            GraphicalUiElement root = StateSelectionCanvasHarness.Show(screen, stateCase.GetShownState(screen));
            GraphicalUiElement owner = stateCase.IsNested ? root.GetGraphicalUiElementByName("Row1")! : root;
            string? shown = owner.GetGraphicalUiElementByName("Box")!.GetAppliedState(stateCase.Category);
            if (shown != stateCase.Expected)
            {
                differences.Add($"{stateCase} shows {shown}");
            }
        }

        differences.ShouldBeEmpty();
    }

    // Without the enum fixups the file's number for Orientation stays a number.
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void ShippedScrollViewer_KeepsItsHorizontalScrollBar(bool hasEnumFixups)
    {
        using EnumFixups? enumFixups = hasEnumFixups ? new EnumFixups() : null;
        using ToolProjectFixture fixture = new ToolProjectFixture("GumStoredCategoryState");
        FormsTemplateInstanceVariablesScenarioTests.LoadStandardTemplate(fixture);
        ScreenSave screen = fixture.AddScreen("ScrollScreen");
        fixture.AddInstance(screen, "Box", "Controls/ScrollViewer");

        GraphicalUiElement root = StateSelectionCanvasHarness.Show(screen, screen.DefaultState!);

        root.GetGraphicalUiElementByName("Box")!.GetGraphicalUiElementByName("HorizontalScrollBarInstance")!
            .GetAppliedState("OrientationCategory").ShouldBe("Horizontal");
    }

    /// <summary>Gives the enum variables named by text in the shared cases the value the tool stores.</summary>
    private static void UseEnums(ElementSave element)
    {
        ITypeManager typeManager = TestAppBuilder.Services.GetRequiredService<ITypeManager>();
        foreach (VariableSave variable in element.AllStates.SelectMany(state => state.Variables))
        {
            if (variable.Value is string text && !string.IsNullOrEmpty(variable.Type) &&
                typeManager.GetTypeFromString(variable.Type) is { IsEnum: true } enumType && Enum.TryParse(enumType, text, out object? value))
            {
                variable.Value = value;
            }
        }
    }
}
