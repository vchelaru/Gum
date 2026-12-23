using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Logic;
using Gum.ProjectServices.Editing;
using Shouldly;

namespace Gum.ProjectServices.Tests.Editing;

public class ExposeVariableLogicTests : BaseTestClass
{
    [Fact]
    public void Expose_UnsetVariable_AddsItWithoutSettingAValue()
    {
        Project.StandardElements.Single(item => item.Name == "Text").DefaultState.Variables
            .Add(new VariableSave { Name = "Text", Type = "string", Value = "Hello" });
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud");
        InstanceSave counter = new InstanceSave { Name = "Counter1", BaseType = "Text", ParentContainer = hud };
        hud.Instances.Add(counter);
        ExposeVariableLogic logic = new ExposeVariableLogic(new ExposedNameSync(), EditingTestProject.CreateReferenceFinder());

        VariableSave exposed = logic.Expose(hud, counter, "Text", "Counter1Text");

        exposed.Name.ShouldBe("Counter1.Text");
        exposed.Type.ShouldBe("string");
        exposed.SetsValue.ShouldBeFalse();
        exposed.ExposedAsName.ShouldBe("Counter1Text");
        hud.DefaultState.Variables.ShouldContain(exposed);
        logic.GetUnauthoredVariableType(counter, "Nope", hud).ShouldBeNull();
    }

    [Fact]
    public void Unexpose_ClearsTheExposedName_AndReturnsTheValuesSetThroughIt()
    {
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud");
        EditingTestProject.AddInstance(hud, "Label", "Text");
        VariableSave exposed = new VariableSave { Name = "Label.Text", Type = "string", Value = "Hi", ExposedAsName = "LabelText" };
        hud.DefaultState.Variables.Add(exposed);
        ScreenSave game = EditingTestProject.AddScreen(Project, "Game");
        EditingTestProject.AddInstance(game, "HudInstance", "Hud");
        VariableSave instanceValue = new VariableSave { Name = "HudInstance.LabelText", Type = "string", Value = "Yo" };
        game.DefaultState.Variables.Add(instanceValue);
        ExposeVariableLogic logic = new ExposeVariableLogic(new ExposedNameSync(), EditingTestProject.CreateReferenceFinder());

        string? whyNot = logic.GetWhyCannotUnexpose(hud, exposed, out List<VariableChange> valuesToClear);
        logic.Unexpose(hud, exposed);

        whyNot.ShouldBeNull();
        valuesToClear.Select(item => item.Variable).ShouldBe(new[] { instanceValue });
        exposed.ExposedAsName.ShouldBeNull();
        hud.DefaultState.Variables.ShouldContain(exposed);
    }

    [Fact]
    public void Unexpose_ClearsTheExposedNameCopiedIntoCategoryStates()
    {
        // Setting an exposed variable in a category state copies the exposed name onto that state's variable.
        // Leaving the copy behind stores an exposure no instance lists, which blocks exposing it again (#9447).
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud");
        EditingTestProject.AddInstance(hud, "Label", "Text");
        VariableSave exposed = new VariableSave { Name = "Label.Text", Type = "string", SetsValue = false, ExposedAsName = "LabelText" };
        hud.DefaultState!.Variables.Add(exposed);
        StateSaveCategory category = new StateSaveCategory { Name = "Mood" };
        StateSave happy = new StateSave { Name = "Happy", ParentContainer = hud };
        VariableSave happyCopy = new VariableSave { Name = "Label.Text", Type = "string", Value = "Yay", SetsValue = true, ExposedAsName = "LabelText" };
        happy.Variables.Add(happyCopy);
        category.States.Add(happy);
        hud.Categories.Add(category);

        new ExposeVariableLogic(new ExposedNameSync(), EditingTestProject.CreateReferenceFinder()).Unexpose(hud, exposed);

        happyCopy.ExposedAsName.ShouldBeNull();
        happyCopy.Value.ShouldBe("Yay");
        exposed.ExposedAsName.ShouldBeNull();
    }

    [Fact]
    public void GetWhyCannotUnexpose_OnAnInheritingElementsCopy_ClearsNothing()
    {
        // The base still exposes the name, so what others set through it keeps working.
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud");
        EditingTestProject.AddInstance(hud, "Label", "Text");
        hud.DefaultState.Variables.Add(new VariableSave { Name = "Label.Text", Type = "string", ExposedAsName = "LabelText" });
        VariableSave copy = new VariableSave { Name = "Label.Text", Type = "string", Value = "Derived", ExposedAsName = "LabelText" };
        VariableSave leafValue = new VariableSave { Name = "Label.Text", Type = "string", Value = "Leaf", ExposedAsName = "LabelText" };
        ComponentSave derived = EditingTestProject.AddComponent(Project, "HudDerived");
        ComponentSave leaf = EditingTestProject.AddComponent(Project, "HudLeaf");
        foreach ((ComponentSave element, string baseType, VariableSave value) in new[] { (derived, "Hud", copy), (leaf, "HudDerived", leafValue) })
        {
            element.BaseType = baseType;
            element.Instances.Add(new InstanceSave { Name = "Label", BaseType = "Text", ParentContainer = element, DefinedByBase = true });
            element.DefaultState.Variables.Add(value);
        }

        string? whyNot = new ExposeVariableLogic(new ExposedNameSync(), EditingTestProject.CreateReferenceFinder())
            .GetWhyCannotUnexpose(derived, copy, out List<VariableChange> valuesToClear);

        whyNot.ShouldBeNull();
        valuesToClear.ShouldBeEmpty();
    }

    [Fact]
    public void GetWhyCannotUnexpose_WhenAVariableReferenceUsesTheName_NamesTheLine()
    {
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud");
        EditingTestProject.AddInstance(hud, "Label", "Text");
        VariableSave exposed = new VariableSave { Name = "Label.Text", Type = "string", ExposedAsName = "LabelText" };
        hud.DefaultState.Variables.Add(exposed);
        ScreenSave game = EditingTestProject.AddScreen(Project, "Game");
        EditingTestProject.AddInstance(game, "HudInstance", "Hud");
        EditingTestProject.AddInstance(game, "Title", "Text");
        game.DefaultState.VariableLists.Add(new VariableListSave<string>
        {
            Name = "HudInstance.VariableReferences",
            Type = "string",
            Value = new List<string> { "LabelText = Title.Text" }
        });

        string? whyNot = new ExposeVariableLogic(new ExposedNameSync(), EditingTestProject.CreateReferenceFinder()).GetWhyCannotUnexpose(hud, exposed, out List<VariableChange> valuesToClear);

        whyNot.ShouldBe("Cannot unexpose variable \"LabelText\" because it is referenced by:\n\n" +
            "LabelText = Title.Text in HudInstance.VariableReferences (Game)\n");
        valuesToClear.ShouldBeEmpty();
    }
}
