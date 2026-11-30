using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Renderables;
using Gum.Wireframe;
using GumRuntime;
using Shouldly;

namespace MonoGameGum.Shapes.Tests;

/// <summary>
/// #8615: SetProperty("FillRed") on an Apos circle reports FillColor, its four channels and FillRed. They
/// share one check of the container's reference graph, and a row reading FillRed still follows.
/// </summary>
public class FillColorReferenceAudienceTests : RegistrationIsolatedTest
{
    private readonly GumProjectSave _project = new GumProjectSave();
    private readonly GumProjectSave? _previousProject = ObjectFinder.Self.GumProjectSave;

    public FillColorReferenceAudienceTests()
    {
        AposShapeRuntime.RegisterRuntimeTypes();
        ShapeRenderer.Self.SetIsInitializedForTesting(true);
        ElementSaveExtensions.RegisterGueInstantiation("Container", () => new ContainerRuntime());
        ElementSaveExtensions.RegisterGueInstantiation("Circle", () => new CircleRuntime());
        StandardElementsManager.Self.PopulateProjectWithDefaultStandards(_project);
        ObjectFinder.Self.GumProjectSave = _project;
    }

    public override void Dispose()
    {
        ObjectFinder.Self.GumProjectSave = _previousProject;
        base.Dispose();
    }

    private GraphicalUiElement BuildBall(string outlineRow)
    {
        ComponentSave component = new ComponentSave { Name = "Ball", BaseType = "Container" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = component };
        component.States.Add(state);
        component.Instances.Add(new InstanceSave { Name = "Body", BaseType = "Circle", ParentContainer = component });
        component.Instances.Add(new InstanceSave { Name = "Outline", BaseType = "Circle", ParentContainer = component });
        VariableListSave<string> list = new VariableListSave<string> { Type = "string", Name = "Outline.VariableReferences" };
        list.Value.Add(outlineRow);
        state.VariableLists.Add(list);
        _project.Components.Add(component);
        return component.ToGraphicalUiElement();
    }

    [Fact]
    public void SetProperty_FillRedNoRowReads_ChecksTheContainerGraphOnce()
    {
        GraphicalUiElement ball = BuildBall("X = Body.X");
        GraphicalUiElement body = ball.GetGraphicalUiElementByName("Body")!;

        int before = GraphicalUiElement.ReferenceGraphValidations;
        body.SetProperty("FillRed", 50);

        (GraphicalUiElement.ReferenceGraphValidations - before).ShouldBe(1);
    }

    [Fact]
    public void SetProperty_FillRedARowReads_TheRowFollows()
    {
        GraphicalUiElement ball = BuildBall("FillBlue = Body.FillRed");
        GraphicalUiElement body = ball.GetGraphicalUiElementByName("Body")!;
        CircleRuntime outline = (CircleRuntime)ball.GetGraphicalUiElementByName("Outline")!;

        body.SetProperty("FillRed", 50);

        outline.FillBlue.ShouldBe(50);
    }
}
