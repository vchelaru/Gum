using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

// AddStatesAndCategoriesRecursivelyToGue gives each visual the states and categories its element chain has
// at build time. Visuals built from one element may share that set while nobody changes it (#8615).
public class BuiltStatesAndCategoriesTests : BaseTestClass
{
    static StateSave State(string name, ElementSave parent) => new StateSave { Name = name, ParentContainer = parent };

    static ComponentSave Component(string name, string? baseType = null)
    {
        var component = new ComponentSave { Name = name, BaseType = baseType };
        component.States.Add(State("Default", component));
        var category = new StateSaveCategory { Name = name + "Category" };
        category.States.Add(State("On", component));
        component.Categories.Add(category);
        return component;
    }

    static ContainerRuntime Build(ElementSave element)
    {
        var visual = new ContainerRuntime();
        visual.AddStatesAndCategoriesRecursivelyToGue(element);
        return visual;
    }

    [Fact]
    public void Build_ChangingOneVisualsStates_ShouldNotChangeAnotherVisualOrLaterBuilds()
    {
        ComponentSave element = Component("Shared");
        ContainerRuntime first = Build(element);
        ContainerRuntime second = Build(element);
        var extraState = new StateSave { Name = "Extra" };
        var extraCategory = new StateSaveCategory { Name = "ExtraCategory" };

        first.States["Extra"] = extraState;
        first.Categories["ExtraCategory"] = extraCategory;
        first.States.Remove("Default");
        ContainerRuntime third = Build(element);

        second.States.Keys.ShouldBe(new[] { "Default" });
        second.Categories.Keys.ShouldBe(new[] { "SharedCategory" });
        third.States.Keys.ShouldBe(new[] { "Default" });
        third.Categories.Keys.ShouldBe(new[] { "SharedCategory" });
        first.States.Keys.ShouldBe(new[] { "Extra" });
        first.Categories.Keys.ShouldBe(new[] { "SharedCategory", "ExtraCategory" });
    }

    [Fact]
    public void Build_ElementChangedAfterAnEarlierBuild_ShouldGiveLaterBuildsTheChangeAndKeepEarlierOnesAsBuilt()
    {
        ComponentSave element = Component("Changing");
        ContainerRuntime before = Build(element);
        StateSave originalDefault = element.States[0];
        var replacementDefault = State("Default", element);

        element.States.Add(State("Added", element));
        element.Categories[0].Name = "Renamed";
        element.States[0] = replacementDefault;
        ContainerRuntime after = Build(element);

        after.States.Keys.ShouldBe(new[] { "Default", "Added" });
        after.States["Default"].ShouldBeSameAs(replacementDefault);
        after.Categories.Keys.ShouldBe(new[] { "Renamed" });
        before.States.Keys.ShouldBe(new[] { "Default" });
        before.States["Default"].ShouldBeSameAs(originalDefault);
        before.Categories.Keys.ShouldBe(new[] { "ChangingCategory" });
    }

    [Fact]
    public void Build_BaseElementChangedAfterAnEarlierBuild_ShouldGiveLaterBuildsTheBaseChange()
    {
        ComponentSave baseElement = Component("Base");
        ComponentSave derived = Component("Derived", baseType: "Base");
        var project = new GumProjectSave();
        project.Components.Add(baseElement);
        project.Components.Add(derived);
        ObjectFinder.Self.GumProjectSave = project;
        Build(derived);

        baseElement.States.Add(State("FromBase", baseElement));
        ContainerRuntime after = Build(derived);

        after.States.Keys.ShouldBe(new[] { "Default", "FromBase" });
        after.Categories.Keys.ShouldBe(new[] { "BaseCategory", "DerivedCategory" });
    }

    [Fact]
    public void Build_ElementWithStates_ShouldApplyAndFindStatesByName()
    {
        ComponentSave element = Component("Applied");
        element.States[0].Variables.Add(new VariableSave { Name = "Width", Value = 33f, SetsValue = true });
        element.Categories[0].States[0].Variables.Add(new VariableSave { Name = "Height", Value = 44f, SetsValue = true });
        Build(element);
        ContainerRuntime visual = Build(element);

        visual.ApplyState("Default");
        visual.ApplyState("AppliedCategory", "On");

        visual.Width.ShouldBe(33f);
        visual.Height.ShouldBe(44f);
        visual.TryGetStateByName("On", out StateSave? found).ShouldBeTrue();
        found.ShouldBeSameAs(element.Categories[0].States[0]);
    }

    [Fact]
    public void Build_ElementWithNoStatesOrCategories_ShouldLeaveEmptyCollections()
    {
        var element = new ComponentSave { Name = "Empty" };

        ContainerRuntime visual = Build(element);

        visual.States.ShouldBeEmpty();
        visual.Categories.ShouldBeEmpty();
    }

    [Fact]
    public void Build_SameElementOnSeveralThreadsAtOnce_ShouldNotThrow()
    {
        const int threadCount = 4;
        var elements = new ComponentSave[100];
        for (int i = 0; i < elements.Length; i++)
        {
            elements[i] = Component("Concurrent" + i);
        }
        using var barrier = new System.Threading.Barrier(threadCount);
        var failures = new System.Collections.Concurrent.ConcurrentBag<System.Exception>();

        var threads = new System.Threading.Thread[threadCount];
        for (int t = 0; t < threadCount; t++)
        {
            threads[t] = new System.Threading.Thread(() =>
            {
                foreach (ComponentSave element in elements)
                {
                    barrier.SignalAndWait();
                    try
                    {
                        var visual = new GraphicalUiElement();
                        visual.AddStatesAndCategoriesRecursivelyToGue(element);
                    }
                    catch (System.Exception exception)
                    {
                        failures.Add(exception);
                    }
                }
            });
            threads[t].Start();
        }
        foreach (System.Threading.Thread thread in threads)
        {
            thread.Join(System.TimeSpan.FromSeconds(30)).ShouldBeTrue();
        }

        failures.ShouldBeEmpty();
    }

    [Fact]
    public void Clone_BuiltVisual_ShouldNotShareStateChangesWithTheSource()
    {
        ComponentSave element = Component("Cloned");
        ContainerRuntime source = Build(element);
        var clone = (ContainerRuntime)source.Clone();

        clone.States["Extra"] = new StateSave { Name = "Extra" };

        source.States.Keys.ShouldBe(new[] { "Default" });
        Build(element).States.Keys.ShouldBe(new[] { "Default" });
        clone.States.Keys.ShouldBe(new[] { "Default", "Extra" });
    }
}
