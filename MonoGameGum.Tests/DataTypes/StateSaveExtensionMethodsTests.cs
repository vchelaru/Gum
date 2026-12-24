using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.DataTypes;

public class StateSaveExtensionMethodsTests : BaseTestClass
{
    [Fact]
    public void GetValueRecursive_StateWithoutParentContainer_ReturnsNullForUnsetVariable()
    {
        StateSave state = new StateSave();
        state.Variables.Add(new VariableSave { Name = "Text", Type = "string", Value = "Hello", SetsValue = true });

        object? value = state.GetValueRecursive("Width");

        value.ShouldBeNull();
    }

    [Fact]
    public void GetStateSaveRecursively_BaseTypeMissingFromProject_ReturnsNull()
    {
        ObjectFinder.Self.GumProjectSave = new GumProjectSave();
        ComponentSave component = new ComponentSave { Name = "Derived", BaseType = "MissingBase" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        ObjectFinder.Self.GumProjectSave.Components.Add(component);

        StateSave? found = component.GetStateSaveRecursively("Highlighted");

        found.ShouldBeNull();
    }

    /// <summary>The names as they are written to the file, which must stay in one order whatever the edit was.</summary>
    [Theory]
    [InlineData("new variable")]
    [InlineData("existing variable")]
    [InlineData("renamed variable")]
    [InlineData("variables out of order")]
    public void SetValue_SavesVariablesInNameOrder(string edit)
    {
        ObjectFinder.Self.GumProjectSave = new GumProjectSave();
        ComponentSave component = new ComponentSave { Name = "Container" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = component };
        component.States.Add(state);
        foreach (string name in new[] { "Alpha", "beta", "Delta", "gamma" })
        {
            state.Variables.Add(new VariableSave { Name = name, Type = "float", Value = 1f, SetsValue = true });
        }
        string[] expected = { "Alpha", "beta", "Delta", "gamma" };
        switch (edit)
        {
            case "new variable":
                StateSaveExtensionMethods.SetValue(state, "Charlie", 2f, instanceSave: null, "float");
                expected = new[] { "Alpha", "beta", "Charlie", "Delta", "gamma" };
                break;
            case "existing variable":
                StateSaveExtensionMethods.SetValue(state, "beta", 2f, instanceSave: null, "float");
                break;
            case "renamed variable":
                state.Variables[0].Name = "Zeta";
                StateSaveExtensionMethods.SetValue(state, "beta", 2f, instanceSave: null, "float");
                expected = new[] { "beta", "Delta", "gamma", "Zeta" };
                break;
            case "variables out of order":
                state.Variables.Reverse();
                StateSaveExtensionMethods.SetValue(state, "beta", 2f, instanceSave: null, "float");
                break;
        }
        string file = Path.Combine(Path.GetTempPath(), $"SetValueOrder{Guid.NewGuid():N}.gucx");

        try
        {
            component.Save(file);

            System.Xml.Linq.XDocument.Load(file).Descendants("Variable")
                .Select(variable => variable.Element("Name")?.Value ?? variable.Attribute("Name")?.Value)
                .ShouldBe(expected);
        }
        finally
        {
            File.Delete(file);
        }
    }

    /// <summary>List.Sort ends an enumeration of the list, so this one ending normally shows that nothing was sorted.</summary>
    [Fact]
    public void SetValue_ExistingVariableInAnOrderedState_DoesNotSortAgain()
    {
        ObjectFinder.Self.GumProjectSave = new GumProjectSave();
        ComponentSave component = new ComponentSave { Name = "Container" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = component };
        component.States.Add(state);
        StateSaveExtensionMethods.SetValue(state, "Alpha", 1f, instanceSave: null, "float");
        StateSaveExtensionMethods.SetValue(state, "Beta", 1f, instanceSave: null, "float");

        Should.NotThrow(() =>
        {
            foreach (VariableSave variable in state.Variables)
            {
                StateSaveExtensionMethods.SetValue(state, "Alpha", 5f, instanceSave: null, "float");
            }
        });

        state.GetValue("Alpha").ShouldBe(5f);
    }

    [Fact]
    public void SetValue_InstanceWhoseBaseTypeIsMissing_AddsTheVariable()
    {
        ObjectFinder.Self.GumProjectSave = new GumProjectSave();
        ComponentSave component = new ComponentSave { Name = "Container" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = component };
        component.States.Add(state);
        InstanceSave instance = new InstanceSave { Name = "Orphan", BaseType = "MissingComponent", ParentContainer = component };
        component.Instances.Add(instance);
        ObjectFinder.Self.GumProjectSave.Components.Add(component);

        StateSaveExtensionMethods.SetValue(state, "Orphan.X", 5f, instance);
        StateSaveExtensionMethods.SetValue(state, "Orphan.Items", new List<string> { "a" }, instance, "string");

        state.GetValue("Orphan.X").ShouldBe(5f);
        state.GetVariableListSave("Orphan.Items").ShouldNotBeNull();
    }

    [Fact]
    public void SetValue_NameOnStateWithoutParentContainer_StoresItAsAVariable()
    {
        StateSave state = new StateSave();

        StateSaveExtensionMethods.SetValue(state, "Name", "Renamed", instanceSave: null);

        state.GetValue("Name").ShouldBe("Renamed");
    }

    [Fact]
    public void SetValue_ReservedInstanceVariableWithoutInstanceArgument_SetsItOnTheNamedInstance()
    {
        ComponentSave component = new ComponentSave { Name = "Container" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = component };
        component.States.Add(state);
        InstanceSave instance = new InstanceSave { Name = "ButtonInstance", BaseType = "Button", ParentContainer = component };
        component.Instances.Add(instance);

        StateSaveExtensionMethods.SetValue(state, "ButtonInstance.Locked", true, instanceSave: null);

        instance.Locked.ShouldBeTrue();
    }

    // Czech collation sorts "ch" after "h", so a CurrentCulture sort orders these variables
    // differently on a cs-CZ machine, and the element file re-saves reordered there (#5207).
    [Fact]
    public void Initialize_SortsVariablesTheSame_UnderADifferentCulture()
    {
        CultureInfo originalCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("cs-CZ");
            StateSave state = new StateSave();
            state.Variables.Add(new VariableSave { Name = "HealthBar.X", Type = "float", Value = 1f });
            state.Variables.Add(new VariableSave { Name = "CheckBox.X", Type = "float", Value = 2f });

            state.Initialize();

            state.Variables.Select(item => item.Name).ShouldBe(new[] { "CheckBox.X", "HealthBar.X" });
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
        }
    }

    [Fact]
    public void SetValue_SortsVariablesTheSame_UnderADifferentCulture()
    {
        CultureInfo originalCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("cs-CZ");
            StateSave state = new StateSave();
            state.Variables.Add(new VariableSave { Name = "HealthBar.X", Type = "float", Value = 1f, SetsValue = true });

            StateSaveExtensionMethods.SetValue(state, "CheckBox.X", 2f, instanceSave: null, variableType: "float");

            state.Variables.Select(item => item.Name).ShouldBe(new[] { "CheckBox.X", "HealthBar.X" });
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
        }
    }

    private static StateSave CreateStateWith(string name, string type, object value)
    {
        StateSave state = new StateSave();
        state.Variables.Add(new VariableSave { Name = name, Type = type, Value = value, SetsValue = true });
        return state;
    }

    [Fact]
    public void SubtractFromThis_BoolVariable_KeepsTheValueBeingSubtractedFrom()
    {
        // Relative animations compute end - start. A bool can't be subtracted, so the end value must survive;
        // otherwise a Visible true -> false animation never ends invisible.
        StateSave end = CreateStateWith("Visible", "bool", false);
        StateSave start = CreateStateWith("Visible", "bool", true);

        end.SubtractFromThis(start);

        end.Variables.Single().Value.ShouldBe(false);
    }

    [Fact]
    public void SubtractFromThis_StringVariable_KeepsTheValueBeingSubtractedFrom()
    {
        StateSave end = CreateStateWith("Text", "string", "End");
        StateSave start = CreateStateWith("Text", "string", "Start");

        end.SubtractFromThis(start);

        end.Variables.Single().Value.ShouldBe("End");
    }

    [Fact]
    public void RelativeAnimationMath_BoolVariable_EndsOnTheEndValue()
    {
        // The generated relative animation does: difference = end - start; target = current + difference.
        StateSave start = CreateStateWith("Visible", "bool", true);
        StateSave end = CreateStateWith("Visible", "bool", false);
        StateSave current = CreateStateWith("Visible", "bool", true);

        end.SubtractFromThis(start);
        current.AddIntoThis(end);

        current.Variables.Single().Value.ShouldBe(false);
    }

    [Fact]
    public void RelativeAnimationMath_FloatVariable_AddsTheDifference()
    {
        StateSave start = CreateStateWith("Y", "float", -150f);
        StateSave end = CreateStateWith("Y", "float", 400f);
        StateSave current = CreateStateWith("Y", "float", 10f);

        end.SubtractFromThis(start);
        current.AddIntoThis(end);

        current.Variables.Single().Value.ShouldBe(560f);
    }
}
