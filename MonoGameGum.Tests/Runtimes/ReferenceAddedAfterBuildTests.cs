using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using Gum.GueDeriving;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// A reference row added to an element after its visual was built, by code or a reload of the data, still
/// follows later sets. Typed setters skip the reference check while no reference can read them (#8615), so
/// these pin that the skip ends once the element is built.
/// </summary>
public class ReferenceAddedAfterBuildTests : BaseTestClass
{
    public override void Dispose()
    {
        ElementSaveExtensions.CustomEvaluateExpression = null;
        ElementSaveExtensions.CustomEvaluateExpressionAllBranches = null;
        ObjectFinder.Self.GumProjectSave = null;
        base.Dispose();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RowAddedAfterByNameBuild_SourceSetByCode_TargetFollows(bool useExpressions)
    {
        GumProjectSave project = VariableReferenceLiveReadTests.NewProject(useExpressions);
        ComponentSave component = VariableReferenceLiveReadTests.NewComponent(project, "Panel", "Container", true, targetRow: null);
        GraphicalUiElement panel = component.ToGraphicalUiElement();

        AddRow(component, "Width = Source.Width");
        panel.GetGraphicalUiElementByName("Source")!.Width = 70;

        panel.GetGraphicalUiElementByName("Target")!.Width.ShouldBe(70f);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RowAddedAfterGeneratedStyleBuild_SourceSetByCode_TargetFollows(bool useExpressions)
    {
        GumProjectSave project = VariableReferenceLiveReadTests.NewProject(useExpressions);
        ComponentSave component = VariableReferenceLiveReadTests.NewComponent(project, "Panel", "Container", true, targetRow: null);
        (ContainerRuntime panel, ContainerRuntime source, ContainerRuntime target) = BuildLikeGeneratedCode(component);

        AddRow(component, "Width = Source.Width");
        source.Width = 70;

        target.Width.ShouldBe(70f);
        panel.Children.Count.ShouldBe(2);
    }

    [Fact]
    public void GeneratedStyleBuild_ChildSetBeforeContainerIsBuilt_DoesNotEvaluateTheRow()
    {
        GumProjectSave project = VariableReferenceLiveReadTests.NewProject(useExpressions: false);
        ComponentSave component = VariableReferenceLiveReadTests.NewComponent(project, "Panel", "Container", true, "Width = Source.Width");
        ContainerRuntime panel = new ContainerRuntime { ElementSave = component, Tag = component };
        ContainerRuntime source = NewChild(panel, component, "Source");
        ContainerRuntime target = NewChild(panel, component, "Target");
        target.Width = 10;

        // The row is applied by the container's own build, not by this set.
        source.Width = 70;

        target.Width.ShouldBe(10f);
    }

    [Fact]
    public void RowAddedByElementReplacement_TextSetByCode_TargetFollows()
    {
        GumProjectSave project = VariableReferenceLiveReadTests.NewProject(useExpressions: false);
        ComponentSave component = NewTextPanel(project);
        GraphicalUiElement panel = component.ToGraphicalUiElement();
        TextRuntime source = (TextRuntime)panel.GetGraphicalUiElementByName("Source")!;
        TextRuntime target = (TextRuntime)panel.GetGraphicalUiElementByName("Target")!;
        source.Text = "first";

        // Hot reload hands the visual a new element of the same name.
        ComponentSave reloaded = NewTextPanel(project);
        AddRow(reloaded, "Text = Source.Text");
        panel.ElementSave = reloaded;
        source.Text = "second";

        target.Text.ShouldBe("second");
    }

    [Fact]
    public void RowAddedThenApplyAllVariableReferences_TextSetByCode_TargetFollows()
    {
        GumProjectSave project = VariableReferenceLiveReadTests.NewProject(useExpressions: false);
        ComponentSave component = NewTextPanel(project);
        GraphicalUiElement panel = component.ToGraphicalUiElement();
        TextRuntime source = (TextRuntime)panel.GetGraphicalUiElementByName("Source")!;
        TextRuntime target = (TextRuntime)panel.GetGraphicalUiElementByName("Target")!;
        source.Text = "first";

        AddRow(component, "Text = Source.Text");
        project.ApplyAllVariableReferences();
        source.Text = "second";

        target.Text.ShouldBe("second");
    }

    private static ComponentSave NewTextPanel(GumProjectSave project)
    {
        ComponentSave component = new ComponentSave { Name = "TextPanel", BaseType = "Container" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        component.Instances.Add(new InstanceSave { Name = "Source", BaseType = "Text", ParentContainer = component });
        component.Instances.Add(new InstanceSave { Name = "Target", BaseType = "Text", ParentContainer = component });
        project.Components.RemoveAll(item => item.Name == component.Name);
        project.Components.Add(component);
        return component;
    }

    // The order a FullyInCode constructor uses: each child fully created and tagged, then the container.
    private static (ContainerRuntime Panel, ContainerRuntime Source, ContainerRuntime Target) BuildLikeGeneratedCode(ComponentSave component)
    {
        ContainerRuntime panel = new ContainerRuntime { ElementSave = component, Tag = component };
        ContainerRuntime source = NewChild(panel, component, "Source");
        ContainerRuntime target = NewChild(panel, component, "Target");
        panel.AddChild(source);
        panel.AddChild(target);
        panel.AfterFullCreation();
        return (panel, source, target);
    }

    private static ContainerRuntime NewChild(GraphicalUiElement panel, ComponentSave component, string name)
    {
        ContainerRuntime child = new ContainerRuntime { ElementSave = ObjectFinder.Self.GetStandardElement("Container") };
        child.AfterFullCreation();
        child.Tag = component.GetInstance(name);
        child.ElementGueContainingThis = panel;
        child.Name = name;
        return child;
    }

    private static void AddRow(ComponentSave component, string row)
    {
        VariableListSave<string> list = new VariableListSave<string> { Type = "string", Name = "Target.VariableReferences" };
        list.Value.Add(row);
        component.DefaultState!.VariableLists.Add(list);
    }
}
