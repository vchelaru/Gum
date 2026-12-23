using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using MonoGameGum.TestsCommon;
using Shouldly;
using Xunit;
using Xunit.Abstractions;

namespace MonoGameGum.Tests.Performance;

/// <summary>
/// Loading a project initializes every instance of every element, and each instance looks at all of its element's
/// variables, so a string per comparison adds up to instances times variables.
/// </summary>
public class InstanceInitializeAllocationTests : BaseTestClass
{
    private readonly ITestOutputHelper _output;

    public InstanceInitializeAllocationTests(ITestOutputHelper output)
    {
        _output = output;
        StandardElementsManager.Self.Initialize();
    }

    public override void Dispose()
    {
        ObjectFinder.Self.GumProjectSave = null;
        base.Dispose();
    }

    [Fact]
    public void Initialize_ManyVariablesOfOtherInstances_AllocatesNoMoreThanWithFew()
    {
        const int fewVariables = 10;
        const int manyVariables = 1000;

        GumProjectSave project = new GumProjectSave();
        project.StandardElements.Add(new StandardElementSave { Name = "Container" });
        ObjectFinder.Self.GumProjectSave = project;

        AllocationResult few = MeasureInitialize(project, "Few", fewVariables);
        AllocationResult many = MeasureInitialize(project, "Many", manyVariables);

        _output.WriteLine($"{fewVariables} variables: {few.BytesPerIteration:N0} bytes, {manyVariables} variables: {many.BytesPerIteration:N0} bytes");
        many.BytesPerIteration.ShouldBeLessThanOrEqualTo(few.BytesPerIteration);
    }

    private static AllocationResult MeasureInitialize(GumProjectSave project, string elementName, int otherVariableCount)
    {
        ComponentSave component = new ComponentSave { Name = elementName, BaseType = "Container" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = component };
        component.States.Add(state);
        InstanceSave instance = new InstanceSave { Name = "Icon", BaseType = "Container", ParentContainer = component };
        component.Instances.Add(instance);
        for (int i = 0; i < otherVariableCount; i++)
        {
            state.Variables.Add(new VariableSave { Name = $"Other{i}.X", Type = "float", Value = 1f });
        }
        project.Components.Add(component);

        bool wasModified = false;
        return AllocationMeasurer.Measure(
            () => instance.Initialize(component, ref wasModified),
            warmupIterations: 50,
            measuredIterations: 200);
    }
}
