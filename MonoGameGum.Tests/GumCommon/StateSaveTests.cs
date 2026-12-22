using Gum.DataTypes;
using Gum.DataTypes.Serialization.Json;
using Gum.DataTypes.Variables;
using Gum.GueDeriving;
using GumRuntime;
using MonoGameGum.TestsCommon;
using Shouldly;
using System;
using System.Collections.Generic;
using System.IO;
using System.Xml.Serialization;
using System.Runtime.CompilerServices;
using Xunit;

namespace MonoGameGum.Tests.GumCommon;
public class StateSaveTests
{
    [Fact]
    public void SetValue_CreatesVariable()
    {
        StateSave sut = new();

        sut.SetValue("TestVariable", 1f);

        sut.Variables.Count.ShouldBe(1);
        sut.Variables[0].Value.ShouldBe(1f);
        sut.Variables[0].Name.ShouldBe("TestVariable");

        sut.SetValue("TestVariable", 2f);
        sut.Variables.Count.ShouldBe(1);
        sut.Variables[0].Value.ShouldBe(2f);
        sut.Variables[0].Name.ShouldBe("TestVariable");
    }

    [Fact]
    public void RemoveValue_RemovesVariables()
    {
        StateSave sut = new();

        sut.SetValue("TestVariable", 1f);
        sut.RemoveValue("TestVariable");
        sut.Variables.Count.ShouldBe(0);
    }

    [Fact]
    public void GetValue_BaseType_ReturnsString_EvenWhenNameMatchesStandardElementType()
    {
        ElementSave elementSave = new ComponentSave { BaseType = "Sprite" };
        StateSave sut = new() { ParentContainer = elementSave };

        object result = sut.GetValue("BaseType");

        result.ShouldBe("Sprite");
        result.ShouldBeOfType<string>();
    }

    [Fact]
    public void Clone_EmptyState_AllocatesTheSameAsANewState()
    {
        StateSave source = new() { Name = "Source" };

        double newStateBytes = BytesPerCall(() => new StateSave());
        double cloneBytes = BytesPerCall(() => source.Clone());

        cloneBytes.ShouldBe(newStateBytes);
    }

    [Fact]
    public void Constructor_AllocatesOneListPerCollection()
    {
        double expected = BytesPerCall(() => RuntimeHelpers.GetUninitializedObject(typeof(StateSave)))
            + BytesPerCall(() => new List<VariableSave>())
            + BytesPerCall(() => new List<VariableListSave>());

        BytesPerCall(() => new StateSave()).ShouldBe(expected);
    }

    [Fact]
    public void StateSaveCategoryConstructor_AllocatesOneStatesList()
    {
        double expected = BytesPerCall(() => RuntimeHelpers.GetUninitializedObject(typeof(StateSaveCategory)))
            + BytesPerCall(() => new List<StateSave>());

        BytesPerCall(() => new StateSaveCategory()).ShouldBe(expected);
    }

    [Fact]
    public void KeepOneEntryPerName_AllocatesNothing_ForAStateWithoutDuplicates()
    {
        StateSave state = new StateSave();
        for (int i = 0; i < 500; i++)
        {
            state.Variables.Add(new VariableSave { Name = "Instance" + i + ".X", Value = 1f });
        }
        state.VariableLists.Add(new VariableListSave<string> { Name = "VariableReferences" });

        AllocationResult result = AllocationMeasurer.Measure(() => state.KeepOneEntryPerName(), warmupIterations: 50, measuredIterations: 500);

        result.BytesPerIteration.ShouldBe(0);
    }

    [Theory]
    [InlineData("compact")]
    [InlineData("legacy")]
    [InlineData("json")]
    public void AVariableStoredTwice_IsHeldOnce_AndBothEntriesAreSavedAgain(string format)
    {
        ComponentSave component = new ComponentSave { Name = "Card" };
        StateSave state = new StateSave { Name = "Default" };
        component.States.Add(state);
        foreach (string text in new[] { "Hi", "Bye" })
        {
            state.Variables.Add(new VariableSave { Name = "Label.Text", Type = "string", Value = text });
            state.VariableLists.Add(new VariableListSave<string> { Name = "Label.Names", Type = "string", Value = new List<string> { text } });
        }

        // The second pass starts from a state that holds each name once, and renames the variable.
        for (int i = 0; i < 2; i++)
        {
            component = RoundTrip(component, format);
            state = component.States[0];
            VariableSave variable = state.Variables.ShouldHaveSingleItem();
            variable.Value.ShouldBe("Bye");
            variable.ConflictingEntries.ShouldHaveSingleItem().Value.ShouldBe("Hi");
            variable.ConflictingEntries[0].Name.ShouldBe(variable.Name);
            VariableListSave list = state.VariableLists.ShouldHaveSingleItem();
            list.ValueAsIList[0].ShouldBe("Bye");
            list.ConflictingEntries.ShouldHaveSingleItem().ValueAsIList[0].ShouldBe("Hi");
            variable.Name = "Title.Text";
        }
        state.Variables[0].Clone().ConflictingEntries.Count.ShouldBe(1);

        state.Variables[0].Value = "Hi";
        state.Variables[0].ConflictingEntries.ShouldBeEmpty();
    }

    private static ComponentSave RoundTrip(ComponentSave component, string format)
    {
        if (format == "json")
        {
            return GumJsonFileSerializer.DeserializeElement<ComponentSave>(GumJsonFileSerializer.SerializeElement(component));
        }
        XmlSerializer serializer = format == "compact"
            ? GumFileSerializer.GetCompactSerializer(typeof(ComponentSave))
            : new XmlSerializer(typeof(ComponentSave));
        StringWriter writer = new StringWriter();
        serializer.Serialize(writer, component);
        return (ComponentSave)serializer.Deserialize(new StringReader(writer.ToString()))!;
    }

    [Fact]
    public void AVariableExposedUnderTwoNames_IsExposedUnderBoth()
    {
        ComponentSave component = new ComponentSave { Name = "Card" };
        StateSave state = new StateSave { Name = "Default" };
        component.States.Add(state);
        state.Variables.Add(new VariableSave { Name = "Label.Text", Value = "Hi", ExposedAsName = "First" });
        state.Variables.Add(new VariableSave { Name = "Label.Text", Value = "Bye", ExposedAsName = "Second" });
        state.KeepOneEntryPerName();
        ContainerRuntime visual = new ContainerRuntime();

        visual.AddExposedVariablesRecursively(component);

        visual.IsExposedVariable("First").ShouldBeTrue();
        visual.IsExposedVariable("Second").ShouldBeTrue();
    }

    private static double BytesPerCall(Func<object> create)
    {
        object? last = null;
        AllocationResult result = AllocationMeasurer.Measure(
            () => last = create(),
            warmupIterations: 50,
            measuredIterations: 500);
        GC.KeepAlive(last);
        return result.BytesPerIteration;
    }
}
