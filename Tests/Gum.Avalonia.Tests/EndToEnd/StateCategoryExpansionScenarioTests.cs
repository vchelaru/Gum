using Avalonia.Headless.XUnit;
using Gum.DataTypes;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// The States tab remembers, for each element, which of its categories the user expanded, so leaving
/// an element and coming back shows them as they were. The memory lasts for the session only, and the
/// States tab is the tool's singleton, so element names here must not match another test's.
/// </summary>
[Trait("Category", "EndToEnd")]
public class StateCategoryExpansionScenarioTests
{
    [AvaloniaFact]
    public void ReturningToAnElement_RestoresItsExpandedCategories_WithoutExpandingAnotherElementsSameNamedCategory()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave button = tree.Project.AddComponent("ExpansionButton");
        tree.Project.AddState(button, tree.Project.AddCategory(button, "ButtonCategory"), "Pressed");
        tree.Project.AddState(button, tree.Project.AddCategory(button, "Size"), "Big");
        InstanceSave label = tree.Project.AddInstance(button, "Label", "Text");
        ComponentSave slider = tree.Project.AddComponent("ExpansionSlider");
        tree.Project.AddState(slider, tree.Project.AddCategory(slider, "SliderCategory"), "Pressed");
        ComponentSave toggle = tree.Project.AddComponent("ExpansionToggle");
        tree.Project.AddState(toggle, tree.Project.AddCategory(toggle, "ButtonCategory"), "Pressed");
        StatesTabHarness states = tree.States;

        tree.Click(tree.NodeFor(button));
        states.ItemFor("ButtonCategory").IsExpanded.ShouldBeFalse();
        states.ClickExpander(states.ItemFor("ButtonCategory"));
        states.ItemFor("ButtonCategory").IsExpanded.ShouldBeTrue();

        tree.Click(tree.NodeFor(slider));
        states.ItemFor("SliderCategory").IsExpanded.ShouldBeFalse();

        tree.Click(tree.NodeFor(button));
        states.ItemFor("ButtonCategory").IsExpanded.ShouldBeTrue();
        states.ItemFor("Size").IsExpanded.ShouldBeFalse();

        tree.Click(tree.NodeFor(toggle));
        states.ItemFor("ButtonCategory").IsExpanded.ShouldBeFalse("another element's same-named category keeps its own state");

        tree.Click(tree.NodeFor(label));
        states.ItemFor("ButtonCategory").IsExpanded.ShouldBeTrue("selecting an instance shows its element's categories as the user left them");
        states.ItemFor("Size").IsExpanded.ShouldBeFalse();
        tree.AssertOracles();
    }
}
