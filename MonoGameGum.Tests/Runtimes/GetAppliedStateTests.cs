using Gum.DataTypes.Variables;
using Gum.Wireframe;
using MonoGameGum.TestsCommon;
using RenderingLibrary.Graphics;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

// #9188: the generated <Category>State getter reads the state the visual last applied, however it was set.
public class GetAppliedStateTests : BaseTestClass
{
    [Fact]
    public void GetAppliedState_NothingApplied_ReturnsNull()
    {
        GraphicalUiElement element = CreateWithCategory("IconCategory", "Good", "Bad");

        element.GetAppliedState("IconCategory").ShouldBeNull();
        element.GetAppliedState("Missing").ShouldBeNull();
    }

    [Fact]
    public void GetAppliedState_AfterApplyStateByName_ReturnsTheState()
    {
        GraphicalUiElement element = CreateWithCategory("IconCategory", "Good", "Bad");

        element.ApplyState("IconCategory", "Good");
        element.ApplyState("IconCategory", "Bad");

        element.GetAppliedState("IconCategory").ShouldBe("Bad");
        element.GetAppliedState("Missing").ShouldBeNull();
    }

    [Fact]
    public void GetAppliedState_AfterSetPropertyCategoryState_ReturnsTheState()
    {
        GraphicalUiElement element = CreateWithCategory("IconCategory", "Good", "Bad");

        element.SetProperty("IconCategoryState", "Bad");

        element.GetAppliedState("IconCategory").ShouldBe("Bad");
    }

    // Generated Fully In Code setters set the state's values in code and record the state by name.
    [Fact]
    public void RecordAppliedState_ReturnsTheStateWithoutApplyingIt()
    {
        GraphicalUiElement element = CreateWithCategory("IconCategory", "Good", "Bad");

        element.RecordAppliedState("IconCategory", "Bad");

        element.GetAppliedState("IconCategory").ShouldBe("Bad");
        element.Width.ShouldNotBe(10f);
    }

    // A hot reload re-applies the recorded state, so a state a Fully In Code setter recorded is restored too.
    [Fact]
    public void RecordAppliedState_ReapplyAppliedStates_AppliesTheRecordedState()
    {
        GraphicalUiElement element = CreateWithCategory("IconCategory", "Good", "Bad");
        element.RecordAppliedState("IconCategory", "Bad");

        element.ReapplyAppliedCategoryStatesRecursive();

        element.Width.ShouldBe(10f);
        element.GetAppliedState("IconCategory").ShouldBe("Bad");
    }

    [Fact]
    public void GetAppliedState_StateApplied_DoesNotAllocate()
    {
        GraphicalUiElement element = CreateWithCategory("IconCategory", "Good", "Bad");
        element.ApplyState("IconCategory", "Good");
        string? last = null;

        AllocationResult result = AllocationMeasurer.Measure(
            () => last = element.GetAppliedState("IconCategory"),
            warmupIterations: 50,
            measuredIterations: 500);

        last.ShouldBe("Good");
        result.BytesPerIteration.ShouldBe(0);
    }

    private static GraphicalUiElement CreateWithCategory(string categoryName, params string[] stateNames)
    {
        GraphicalUiElement element = new GraphicalUiElement(new InvisibleRenderable());
        StateSaveCategory category = new StateSaveCategory { Name = categoryName };
        foreach (string stateName in stateNames)
        {
            StateSave state = new StateSave { Name = stateName };
            state.Variables.Add(new VariableSave { Name = "Width", Type = "float", Value = 10f, SetsValue = true });
            category.States.Add(state);
        }
        element.AddCategory(category);
        return element;
    }
}
