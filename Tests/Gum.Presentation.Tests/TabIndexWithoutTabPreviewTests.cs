using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Expressions;
using Gum.Managers;
using Gum.ProjectServices;
using Gum.ProjectServices.Editing;
using Gum.Tests.Shared;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;

namespace Gum.Presentation.Tests;

/// <summary>
/// The tab the tool saves and draws for a stored SelectedIndex, past the last tab included (#9565). A game runs the same
/// cases in <c>TabIndexWithoutTabTests</c>.
/// </summary>
public class TabIndexWithoutTabPreviewTests : BaseTestClass
{
    private readonly Func<string, ISystemManagers, IRenderable?>? _previousRenderableFunc;
    private readonly GumProjectSave _project;

    public TabIndexWithoutTabPreviewTests()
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

    private static string SavedAsSelected(ComponentSave component, IEnumerable<string> names, string variable) =>
        string.Join("+", names.Where(name => component.DefaultState!.GetValueRecursive($"{name}.{variable}") as string == "Selected"));

    private static string DrawnPages(TabIndexCase tabCase, GraphicalUiElement root) =>
        string.Join("+", tabCase.PageNames.Where(name => root.GetGraphicalUiElementByName(name)!.Visible));

    // The tool does not derive the state of a tab inside the tab control's own component.
    private static string SelectedInElement(TabIndexCase tabCase) => tabCase.Selected.StartsWith("In") ? "" : tabCase.Selected;

    [Theory]
    [MemberData(nameof(TabIndexCase.Indexes), MemberType = typeof(TabIndexCase))]
    public void Apply_SavesAndDrawsTheTabAGameSelects(int caseIndex)
    {
        TabIndexCase tabCase = TabIndexCase.All[caseIndex];
        (ComponentSave baseComponent, ComponentSave derived) = tabCase.AddTo(_project);

        BehaviorToolOnlyReferencesApplier.Apply(baseComponent, baseComponent.DefaultState!);
        BehaviorToolOnlyReferencesApplier.Apply(derived, derived.DefaultState!);

        SavedAsSelected(derived, tabCase.TabNames, "TabItemCategoryState").ShouldBe(SelectedInElement(tabCase), tabCase.ToString());
        SavedAsSelected(derived, tabCase.PageNames, "TabPageCategoryState").ShouldBe(tabCase.SelectedPage, tabCase.ToString());
        DrawnPages(tabCase, StateSelectionCanvasHarness.Show(derived, derived.DefaultState!)).ShouldBe(tabCase.SelectedPage, tabCase.ToString());
    }

    // What the tool saved before it knew the rule: no tab selected for an index with no tab.
    [Theory]
    [InlineData(null)]
    [InlineData(1)]
    public void Canvas_ProjectSavedWithNoTabSelected_DrawsTheTabAGameSelects_AndKeepsTheSavedData(int? componentIndex)
    {
        TabIndexCase tabCase = new TabIndexCase(componentIndex == null ? "T0" : "T1", Base: 5, Component: componentIndex);
        (ComponentSave baseComponent, ComponentSave derived) = tabCase.AddTo(_project);
        foreach (string tab in tabCase.TabNames)
        {
            baseComponent.DefaultState!.SetValue(tab + ".TabItemCategoryState", "Unselected", baseComponent.GetInstance(tab));
        }
        foreach (string page in tabCase.PageNames)
        {
            baseComponent.DefaultState!.SetValue(page + ".TabPageCategoryState", "Unselected", baseComponent.GetInstance(page));
        }
        ScreenSave screen = new ScreenSave { Name = "Holder" };
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
        screen.Instances.Add(new InstanceSave { Name = "Card", BaseType = baseComponent.Name, ParentContainer = screen });
        _project.Screens.Add(screen);

        foreach (ElementSave shown in new ElementSave[] { baseComponent, derived, screen })
        {
            GraphicalUiElement root = StateSelectionCanvasHarness.Show(shown, shown.DefaultState!);
            if (shown == screen)
            {
                root = root.GetGraphicalUiElementByName("Card").ShouldNotBeNull();
            }

            DrawnPages(tabCase, root).ShouldBe(tabCase.SelectedPage, shown.Name);
        }
        SavedAsSelected(baseComponent, tabCase.TabNames, "TabItemCategoryState").ShouldBe("");
        SavedAsSelected(baseComponent, tabCase.PageNames, "TabPageCategoryState").ShouldBe("");
    }

    [Fact]
    public void Canvas_StateWithAnIndexWithoutTab_KeepsTheTabOfTheDefaultState()
    {
        TabIndexCase tabCase = new TabIndexCase("T1", Base: 1);
        (ComponentSave baseComponent, _) = tabCase.AddTo(_project);
        BehaviorToolOnlyReferencesApplier.Apply(baseComponent, baseComponent.DefaultState!);
        StateSave state = new StateSave { Name = "On", ParentContainer = baseComponent };
        state.Variables.Add(new VariableSave { Type = "int", Name = "Tabs.SelectedIndex", Value = 9, SetsValue = true });
        baseComponent.Categories.Add(new StateSaveCategory { Name = "Mode", States = { state } });

        DrawnPages(tabCase, StateSelectionCanvasHarness.Show(baseComponent, state)).ShouldBe("P1");
    }
}
