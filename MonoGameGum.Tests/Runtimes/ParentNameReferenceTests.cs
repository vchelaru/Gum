using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Expressions;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using Gum.GueDeriving;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// Pins how the name Parent reads in a variable reference: @Parent is the owner's Parent variable
/// (the parent's name as a string), and a bare Parent inside a component placed in a screen reads
/// the component instance's Parent variable.
/// </summary>
public class ParentNameReferenceTests : BaseTestClass
{
    public override void Dispose()
    {
        ElementSaveExtensions.CustomEvaluateExpression = null;
        ElementSaveExtensions.CustomEvaluateExpressionAllBranches = null;
        ObjectFinder.Self.GumProjectSave = null;
        base.Dispose();
    }

    private static (GumProjectSave project, ComponentSave component, StateSave state) BuildProject(
        bool useExpressions, string owner, string row)
    {
        ElementSaveExtensions.CustomEvaluateExpression = null;
        ElementSaveExtensions.CustomEvaluateExpressionAllBranches = null;
        if (useExpressions)
        {
            GumExpressionService.Initialize();
        }

        GumProjectSave project = new GumProjectSave();
        foreach (string name in new[] { "Container", "Text" })
        {
            StandardElementSave element = new StandardElementSave { Name = name };
            element.States.Add(StandardElementsManager.Self.GetDefaultStateFor(name)!);
            element.DefaultState!.ParentContainer = element;
            project.StandardElements.Add(element);
        }
        StandardRuntimeRegistrations.Register();
        ObjectFinder.Self.GumProjectSave = project;

        ComponentSave component = new ComponentSave { Name = "Comp", BaseType = "Container" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = component };
        component.States.Add(state);
        component.Instances.Add(new InstanceSave { Name = "Holder", BaseType = "Container", ParentContainer = component });
        component.Instances.Add(new InstanceSave { Name = "Lbl", BaseType = "Text", ParentContainer = component });
        component.Instances.Add(new InstanceSave { Name = "InTxt", BaseType = "Text", ParentContainer = component });
        state.Variables.Add(new VariableSave { Name = "Lbl.Text", Type = "string", Value = "orig", SetsValue = true });
        state.Variables.Add(new VariableSave { Name = "InTxt.Parent", Type = "string", Value = "Holder", SetsValue = true });
        state.Variables.Add(new VariableSave { Name = "InTxt.Text", Type = "string", Value = "orig", SetsValue = true });

        VariableListSave<string> list = new VariableListSave<string> { Type = "string", Name = owner + ".VariableReferences" };
        list.Value.Add(row);
        state.VariableLists.Add(list);
        project.Components.Add(component);
        return (project, component, state);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AtParent_OnInstanceWithParent_RuntimeReadsParentName(bool useExpressions)
    {
        (_, ComponentSave component, _) = BuildProject(useExpressions, "InTxt", "Text = @Parent");

        GraphicalUiElement root = component.ToGraphicalUiElement();

        ((TextRuntime)root.GetGraphicalUiElementByName("InTxt")!).Text.ShouldBe("Holder");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AtParent_OnInstanceWithParent_ToolPathWritesParentName(bool useExpressions)
    {
        (_, ComponentSave component, StateSave state) = BuildProject(useExpressions, "InTxt", "Text = @Parent");

        component.ApplyVariableReferences(state);

        state.GetValue("InTxt.Text").ShouldBe("Holder");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Parent_InComponentPlacedInScreen_RuntimeReadsComponentInstanceParent(bool useExpressions)
    {
        (GumProjectSave project, _, _) = BuildProject(useExpressions, "Lbl", "Text = Parent");
        ScreenSave screen = new ScreenSave { Name = "Scr" };
        StateSave screenState = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(screenState);
        screen.Instances.Add(new InstanceSave { Name = "Box", BaseType = "Container", ParentContainer = screen });
        screen.Instances.Add(new InstanceSave { Name = "CompInst", BaseType = "Comp", ParentContainer = screen });
        screenState.Variables.Add(new VariableSave { Name = "CompInst.Parent", Type = "string", Value = "Box", SetsValue = true });
        project.Screens.Add(screen);

        GraphicalUiElement screenGue = screen.ToGraphicalUiElement();

        GraphicalUiElement compInst = screenGue.GetGraphicalUiElementByName("CompInst")!;
        ((TextRuntime)compInst.GetGraphicalUiElementByName("Lbl")!).Text.ShouldBe("Box");
    }
}
