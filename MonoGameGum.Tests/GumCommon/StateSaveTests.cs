using Gum.DataTypes;
using Gum.DataTypes.Variables;
using MonoGameGum.TestsCommon;
using Shouldly;
using System;
using System.Collections.Generic;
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
