using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.DataTypes;

/// <summary>
/// Initializing an instance turns its variables' string values into the type its standard element declares.
/// </summary>
public class InstanceSaveInitializeTests : BaseTestClass
{
    public InstanceSaveInitializeTests()
    {
        StandardElementsManager.Self.Initialize();
    }

    public override void Dispose()
    {
        ObjectFinder.Self.GumProjectSave = null;
        base.Dispose();
    }

    // A culture-aware comparison skips the soft hyphen and takes an accent written as one character or as two for the
    // same name, while instances and variables are matched by exact name everywhere else.
    [Theory]
    [InlineData("Icon", "Icon.X", true)]
    [InlineData("Icon", "Icon2.X", false)]
    [InlineData("Icon", "icon.X", false)]
    [InlineData("Icon", "X", false)]
    [InlineData("Icon", "Ico\u00ADn.X", false)]
    [InlineData("Caf\u00E9", "Cafe\u0301.X", false)]
    public void Initialize_StringValue_IsConvertedOnlyForVariablesOfThatInstance(string instanceName, string variableName, bool isConverted)
    {
        GumProjectSave project = new GumProjectSave();
        project.StandardElements.Add(new StandardElementSave { Name = "Container" });
        ComponentSave component = new ComponentSave { Name = "Panel", BaseType = "Container" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = component };
        VariableSave variable = new VariableSave { Name = variableName, Type = "float", Value = "12" };
        state.Variables.Add(variable);
        component.States.Add(state);
        InstanceSave instance = new InstanceSave { Name = instanceName, BaseType = "Container", ParentContainer = component };
        component.Instances.Add(instance);
        project.Components.Add(component);
        ObjectFinder.Self.GumProjectSave = project;

        bool wasModified = false;
        instance.Initialize(component, ref wasModified);

        wasModified.ShouldBe(isConverted);
        variable.Value.ShouldBe(isConverted ? 12f : (object)"12");
    }
}
