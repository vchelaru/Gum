using System;
using System.Collections.Generic;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Shouldly;
using Xunit;

namespace Gum.Presentation.Tests.VariableGrid;

public class VariableGridScrollMemoryTests
{
    private static readonly IReadOnlyList<InstanceSave> NoInstances = Array.Empty<InstanceSave>();

    [Fact]
    public void AnInstancesRow_IsStoredWithoutItsPrefix_AndReturnedWithTheNextInstances()
    {
        VariableGridScrollMemory memory = new VariableGridScrollMemory();
        InstanceSave label = new InstanceSave { Name = "Label" };
        InstanceSave dot = new InstanceSave { Name = "Dot" };
        memory.SwitchTo("Instance", label);
        memory.Remember(new VariableGridScrollPosition("Label.Font", 5), label);

        VariableGridScrollPosition? restored = memory.SwitchTo("Instance", dot);

        restored.ShouldBe(new VariableGridScrollPosition("Dot.Font", 5));
    }

    [Fact]
    public void Remember_Null_ForgetsTheKey()
    {
        VariableGridScrollMemory memory = new VariableGridScrollMemory();
        memory.SwitchTo("State", null);
        memory.Remember(new VariableGridScrollPosition("Width", 5), null);
        memory.Remember(null, null);

        memory.SwitchTo("State", null).ShouldBeNull();
    }

    [Fact]
    public void Remember_WithNoCurrentKey_StoresNothing()
    {
        VariableGridScrollMemory memory = new VariableGridScrollMemory();
        memory.SwitchTo(null, null);
        memory.Remember(new VariableGridScrollPosition("Width", 5), null);

        memory.SwitchTo(null, null).ShouldBeNull();
    }

    [Fact]
    public void KeyFor_IsTheKindOfSelection_NotWhichElementOrInstance()
    {
        VariableGridScrollMemory memory = new VariableGridScrollMemory();
        ComponentSave component = new ComponentSave { Name = "Main" };
        ScreenSave screen = new ScreenSave { Name = "Other" };
        InstanceSave label = new InstanceSave { Name = "Label" };
        InstanceSave dot = new InstanceSave { Name = "Dot" };
        StateSaveCategory category = new StateSaveCategory { Name = "Buttons" };
        StateSave hover = new StateSave { Name = "Hover" };
        StateSave defaultState = new StateSave { Name = "Default" };
        BehaviorSave behavior = new BehaviorSave { Name = "ButtonBehavior" };

        string? instanceKey = memory.KeyFor(component, defaultState, null, new[] { label }, null);
        string? stateKey = memory.KeyFor(component, defaultState, null, NoInstances, null);
        string? categoryKey = memory.KeyFor(component, null, category, NoInstances, null);
        string? behaviorKey = memory.KeyFor(null, null, null, NoInstances, behavior);

        new[] { instanceKey, stateKey, categoryKey, behaviorKey }.ShouldAllBe(key => key != null);
        new[] { instanceKey, stateKey, categoryKey, behaviorKey }.ShouldBeUnique();
        memory.KeyFor(screen, hover, category, new[] { dot }, null).ShouldBe(instanceKey);
        memory.KeyFor(screen, hover, category, NoInstances, null).ShouldBe(stateKey);
        // A category with no state shows the category's variables even with an instance selected.
        memory.KeyFor(component, null, category, new[] { label }, null).ShouldBe(categoryKey);
    }

    [Fact]
    public void KeyFor_IsNull_ForNothingSelectedOrSeveralInstances()
    {
        VariableGridScrollMemory memory = new VariableGridScrollMemory();
        ComponentSave component = new ComponentSave { Name = "Main" };
        InstanceSave first = new InstanceSave { Name = "First" };
        InstanceSave second = new InstanceSave { Name = "Second" };

        memory.KeyFor(null, null, null, NoInstances, null).ShouldBeNull();
        memory.KeyFor(component, null, null, new[] { first, second }, null).ShouldBeNull();
    }
}
