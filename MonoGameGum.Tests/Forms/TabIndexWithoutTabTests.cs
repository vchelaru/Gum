using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Forms;
using Gum.Forms.Controls;
using Gum.Tests.Shared;
using Gum.Wireframe;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// The tab a game shows for a stored SelectedIndex, past the last tab included (#9565). The tool runs the same cases in
/// <c>TabIndexWithoutTabPreviewTests</c>.
/// </summary>
public class TabIndexWithoutTabTests : FileThemeInputTestBase
{
    private static (TabControl Tabs, GraphicalUiElement Visual) Build(TabIndexCase tabCase, StateSaveCategory? category = null)
    {
        GumProjectSave project = LoadTheme("");
        TabIndexParts parts = tabCase.AddTo(project);
        ComponentSave shown = tabCase.GetShown(parts);
        if (category != null)
        {
            shown.Categories.Add(category);
            category.States.ForEach(state => state.ParentContainer = shown);
        }
        FormsUtilities.RegisterFromFileFormRuntimeDefaults();
        GraphicalUiElement visual = shown.ToGraphicalUiElement();
        visual.AddToRoot();
        if (tabCase.State != null)
        {
            visual.SetProperty("ModeState", tabCase.State);
        }
        if (tabCase.Shows == TabIndexShown.Control)
        {
            return ((TabControl)((InteractiveGue)visual).FormsControlAsObject!, visual);
        }
        return ((TabControl)((InteractiveGue)Card(tabCase, visual).GetGraphicalUiElementByName("Tabs")!).FormsControlAsObject!, visual);
    }

    private static GraphicalUiElement Card(TabIndexCase tabCase, GraphicalUiElement visual) => tabCase.Shows switch
    {
        TabIndexShown.User => visual.GetGraphicalUiElementByName("Card")!,
        TabIndexShown.Top => visual.GetGraphicalUiElementByName("Holder")!.GetGraphicalUiElementByName("Card")!,
        _ => visual,
    };

    [Theory]
    [MemberData(nameof(TabIndexCase.Indexes), MemberType = typeof(TabIndexCase))]
    public void BuiltFromFile_SelectsTheTabTheToolShows(int caseIndex)
    {
        TabIndexCase tabCase = TabIndexCase.All[caseIndex];

        (TabControl tabs, GraphicalUiElement visual) = Build(tabCase);

        string? selected = tabs.SelectedIndex < 0 ? "" : tabs.TabItems[tabs.SelectedIndex].Visual.Name;
        selected.ShouldBe(tabCase.Selected, tabCase.ToString());
        string.Join("+", tabCase.PageNames.Where(name => Card(tabCase, visual).GetGraphicalUiElementByName(name)?.Visible == true))
            .ShouldBe(tabCase.SelectedPage, tabCase.ToString());
    }

    [Theory]
    [InlineData(9)]
    [InlineData(-4)]
    public void IndexWithoutTabSetWhileRunning_KeepsTheSelectedTab(int index)
    {
        StateSave state = new StateSave { Name = "On" };
        state.Variables.Add(new VariableSave { Type = "int", Name = "Tabs.SelectedIndex", Value = index, SetsValue = true });
        StateSaveCategory category = new StateSaveCategory { Name = "Mode" };
        category.States.Add(state);
        (TabControl tabs, GraphicalUiElement visual) = Build(new TabIndexCase("T1", Base: 1), category);

        tabs.SelectedIndex = index;
        tabs.SelectedIndex.ShouldBe(1);

        visual.SetProperty("ModeState", "On");
        tabs.SelectedIndex.ShouldBe(1);
    }
}
