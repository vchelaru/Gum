using System.Collections.Generic;
using System.IO;
using System.Xml.Serialization;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// ClipMode is a standard variable next to ClipsChildren (#8797): it survives a save and load, and a loaded
/// element applies it to the instance that clips.
/// </summary>
public class ClipModeVariableTests : BaseTestClass
{
    public ClipModeVariableTests()
    {
        StandardRuntimeRegistrations.Register();
    }

    public override void Dispose()
    {
        ObjectFinder.Self.GumProjectSave = null;
        base.Dispose();
    }

    [Fact]
    public void ClipModeVariable_ShouldRoundTripThroughCompactXml()
    {
        ComponentSave original = new ComponentSave { Name = "List" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = original };
        state.Variables.Add(new VariableSave { Type = "ClipMode", Name = "ClipContainerInstance.ClipMode", Value = ClipMode.Bounds, SetsValue = true });
        original.States.Add(state);

        foreach (VariableSave variable in state.Variables)
        {
            variable.ConvertEnumerationValuesToInts();
        }
        XmlSerializer serializer = GumFileSerializer.GetCompactSerializer(typeof(ComponentSave));
        using StringWriter writer = new StringWriter();
        serializer.Serialize(writer, original);

        ComponentSave? loaded = GumFileSerializer.DeserializeElementSave<ComponentSave>(writer.ToString(), projectVersion: 10);
        VariableSave loadedVariable = loaded!.DefaultState!.Variables[0];
        loadedVariable.FixEnumerations();

        loadedVariable.Value.ShouldBe(ClipMode.Bounds);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ToGraphicalUiElement_ClipModeBoundsOnClipContainer_DrawsOnlyWholeItems(bool setBounds)
    {
        GumProjectSave project = new GumProjectSave();
        StandardElementSave containerStandard = new StandardElementSave { Name = "Container" };
        containerStandard.States.Add(new StateSave { Name = "Default", ParentContainer = containerStandard });
        project.StandardElements.Add(containerStandard);
        StandardElementSave rectangleStandard = new StandardElementSave { Name = "ColoredRectangle" };
        rectangleStandard.States.Add(new StateSave { Name = "Default", ParentContainer = rectangleStandard });
        project.StandardElements.Add(rectangleStandard);

        ComponentSave list = new ComponentSave { Name = "List", BaseType = "Container" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = list };
        list.States.Add(state);
        AddInstance(list, "ClipContainerInstance", "Container", parent: null, y: 0, height: 100);
        AddInstance(list, "WholeItem", "ColoredRectangle", parent: "ClipContainerInstance", y: 10, height: 20);
        AddInstance(list, "CutItem", "ColoredRectangle", parent: "ClipContainerInstance", y: 90, height: 20);
        state.Variables.Add(new VariableSave { Type = "bool", Name = "ClipContainerInstance.ClipsChildren", Value = true, SetsValue = true });
        if (setBounds)
        {
            state.Variables.Add(new VariableSave { Type = "ClipMode", Name = "ClipContainerInstance.ClipMode", Value = ClipMode.Bounds, SetsValue = true });
        }
        project.Components.Add(list);
        ObjectFinder.Self.GumProjectSave = project;

        GraphicalUiElement element = list.ToGraphicalUiElement();
        element.UpdateLayout();

        ContainerRuntime clipContainer = (ContainerRuntime)element.GetGraphicalUiElementByName("ClipContainerInstance")!;
        clipContainer.ClipMode.ShouldBe(setBounds ? ClipMode.Bounds : ClipMode.Scissor);
        List<string> drawn = DrawnNames(clipContainer);
        drawn.ShouldContain("WholeItem");
        drawn.Contains("CutItem").ShouldBe(!setBounds);
    }

    private static void AddInstance(ComponentSave component, string name, string baseType, string? parent, float y, float height)
    {
        component.Instances.Add(new InstanceSave { Name = name, BaseType = baseType, ParentContainer = component });
        List<VariableSave> variables = component.DefaultState!.Variables;
        if (parent != null)
        {
            variables.Add(new VariableSave { Type = "string", Name = name + ".Parent", Value = parent, SetsValue = true });
        }
        variables.Add(new VariableSave { Type = "float", Name = name + ".Y", Value = y, SetsValue = true });
        variables.Add(new VariableSave { Type = "float", Name = name + ".Width", Value = 100f, SetsValue = true });
        variables.Add(new VariableSave { Type = "DimensionUnitType", Name = name + ".WidthUnits", Value = DimensionUnitType.Absolute, SetsValue = true });
        variables.Add(new VariableSave { Type = "float", Name = name + ".Height", Value = height, SetsValue = true });
        variables.Add(new VariableSave { Type = "DimensionUnitType", Name = name + ".HeightUnits", Value = DimensionUnitType.Absolute, SetsValue = true });
    }

    private static List<string> DrawnNames(GraphicalUiElement root)
    {
        static System.Drawing.Rectangle Bounds(IRenderableIpso renderable)
        {
            GraphicalUiElement gue = (GraphicalUiElement)renderable;
            return new System.Drawing.Rectangle((int)gue.AbsoluteLeft, (int)gue.AbsoluteTop, (int)gue.GetAbsoluteWidth(), (int)gue.GetAbsoluteHeight());
        }
        List<DrawCommand> commands = new List<DrawCommand>();
        HierarchicalOrderer.Instance.BuildDrawList(new List<IRenderableIpso> { root }, commands, new ClipBoundsSource(Bounds));
        List<string> names = new List<string>();
        foreach (DrawCommand command in commands)
        {
            names.Add(((IRenderableIpso)command.Target).Name);
        }
        return names;
    }
}
