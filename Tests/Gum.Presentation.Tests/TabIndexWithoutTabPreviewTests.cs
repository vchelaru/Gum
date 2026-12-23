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

    // An instance at any depth, such as a tab inside the tab control's component.
    private static GraphicalUiElement? Find(GraphicalUiElement root, string name) =>
        root.GetGraphicalUiElementByName(name) ??
        root.ContainedElements.Select(item => Find(item, name)).FirstOrDefault(found => found != null);

    private static string DrawnPages(TabIndexCase tabCase, GraphicalUiElement root) =>
        string.Join("+", tabCase.PageNames.Where(name => Find(root, name)?.Visible == true));

    // The Selected state gives a tab's background another color.
    private static string DrawnTabs(TabIndexCase tabCase, GraphicalUiElement root) =>
        string.Join("+", tabCase.AllTabNames.Where(name => Find(root, name) is { } tab &&
            StateSelectionCanvasHarness.BackgroundOf(tab).Green == StateSelectionCanvasHarness.Teal.Green));

    [Theory]
    [MemberData(nameof(TabIndexCase.Indexes), MemberType = typeof(TabIndexCase))]
    public void Apply_SavesAndDrawsTheTabAGameSelects(int caseIndex)
    {
        TabIndexCase tabCase = TabIndexCase.All[caseIndex];
        TabIndexParts parts = tabCase.AddTo(_project);
        ComponentSave shown = tabCase.GetShown(parts);
        StateSave state = tabCase.State == null ? shown.DefaultState! : TabIndexParts.Mode(shown, tabCase.State);

        foreach (ComponentSave component in new[] { parts.Control, parts.Base, parts.Derived, parts.User, parts.Top })
        {
            BehaviorToolOnlyReferencesApplier.Apply(component, component.DefaultState!);
        }

        if (tabCase.State == null && tabCase.Shows == TabIndexShown.Derived)
        {
            // A tab inside the tab control's component has no saved state: it differs per instance.
            SavedAsSelected(shown, tabCase.AllTabNames.Where(name => shown.GetInstance(name) != null), "TabItemCategoryState")
                .ShouldBe(tabCase.Selected.StartsWith("In") ? "" : tabCase.Selected, tabCase.ToString());
            SavedAsSelected(shown, tabCase.PageNames, "TabPageCategoryState").ShouldBe(tabCase.SelectedPage, tabCase.ToString());
        }
        GraphicalUiElement root = StateSelectionCanvasHarness.Show(shown, state);
        DrawnTabs(tabCase, root).ShouldBe(tabCase.Selected, tabCase.ToString());
        DrawnPages(tabCase, root).ShouldBe(tabCase.SelectedPage, tabCase.ToString());
    }

    [Fact]
    public void Canvas_StateSelectedAndDeselected_ShowsTheTabOfEach()
    {
        TabIndexCase tabCase = new TabIndexCase("T0", Setup: parts => parts.AddMode(1));
        TabIndexParts parts = tabCase.AddTo(_project);
        BehaviorToolOnlyReferencesApplier.Apply(parts.Base, parts.Base.DefaultState!);
        StateSelectionCanvasHarness.CanvasSession canvas = new StateSelectionCanvasHarness.CanvasSession(parts.Derived, parts.Derived.DefaultState!);
        DrawnTabs(tabCase, canvas.Root!).ShouldBe("T0");

        canvas.Select(parts.Mode("On"));
        DrawnTabs(tabCase, canvas.Root!).ShouldBe("T1");

        canvas.Select(parts.Derived.DefaultState!);
        DrawnTabs(tabCase, canvas.Root!).ShouldBe("T0");
        DrawnPages(tabCase, canvas.Root!).ShouldBe("P0");
    }

    // What the tool saved before it knew the rule: no tab selected for an index with no tab.
    [Theory]
    [InlineData(null)]
    [InlineData(1)]
    public void Canvas_ProjectSavedWithNoTabSelected_DrawsTheTabAGameSelects_AndKeepsTheSavedData(int? componentIndex)
    {
        TabIndexCase tabCase = new TabIndexCase(componentIndex == null ? "T0" : "T1", Base: 5, Component: componentIndex);
        (_, ComponentSave baseComponent, ComponentSave derived, _, _) = tabCase.AddTo(_project);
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
        ComponentSave baseComponent = tabCase.AddTo(_project).Base;
        BehaviorToolOnlyReferencesApplier.Apply(baseComponent, baseComponent.DefaultState!);
        StateSave state = new StateSave { Name = "On", ParentContainer = baseComponent };
        state.Variables.Add(new VariableSave { Type = "int", Name = "Tabs.SelectedIndex", Value = 9, SetsValue = true });
        baseComponent.Categories.Add(new StateSaveCategory { Name = "Mode", States = { state } });

        DrawnPages(tabCase, StateSelectionCanvasHarness.Show(baseComponent, state)).ShouldBe("P1");
    }
}
