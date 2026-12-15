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

    private static void Visit(VariableGridScrollMemory memory, string key, VariableGridScrollPosition? leaving)
    {
        memory.SwitchTo(key);
        memory.Remember(leaving);
    }

    [Fact]
    public void SwitchTo_ReturnsWhatWasRememberedForThatKey()
    {
        VariableGridScrollMemory memory = new VariableGridScrollMemory();
        VariableGridScrollPosition position = new VariableGridScrollPosition("Label.Font", 5);
        Visit(memory, "A", position);

        memory.SwitchTo("B").ShouldBeNull();
        memory.SwitchTo("A").ShouldBe(position);
    }

    [Fact]
    public void Remember_Null_ForgetsTheKey()
    {
        VariableGridScrollMemory memory = new VariableGridScrollMemory();
        Visit(memory, "A", new VariableGridScrollPosition("Label.Font", 5));
        Visit(memory, "A", null);

        memory.SwitchTo("A").ShouldBeNull();
    }

    [Fact]
    public void Remember_WithNoCurrentKey_StoresNothing()
    {
        VariableGridScrollMemory memory = new VariableGridScrollMemory();
        memory.SwitchTo(null);
        memory.Remember(new VariableGridScrollPosition("Label.Font", 5));

        memory.SwitchTo(null).ShouldBeNull();
        memory.CurrentKey.ShouldBeNull();
    }

    [Fact]
    public void PastTheCapacity_TheLeastRecentlyUsedKeyIsDropped()
    {
        VariableGridScrollMemory memory = new VariableGridScrollMemory();
        VariableGridScrollPosition position = new VariableGridScrollPosition("X", 1);
        for (int i = 0; i < VariableGridScrollMemory.Capacity; i++)
        {
            Visit(memory, "Key" + i, position);
        }
        // Using Key0 again makes Key1 the oldest.
        memory.SwitchTo("Key0").ShouldBe(position);
        memory.Remember(position);

        Visit(memory, "Overflow", position);

        memory.SwitchTo("Key1").ShouldBeNull();
        memory.SwitchTo("Key0").ShouldBe(position);
        memory.SwitchTo("Key2").ShouldBe(position);
        memory.SwitchTo("Overflow").ShouldBe(position);
    }

    [Fact]
    public void KeyFor_DistinguishesInstanceStateCategoryAndElementType()
    {
        VariableGridScrollMemory memory = new VariableGridScrollMemory();
        ComponentSave component = new ComponentSave { Name = "Main" };
        ScreenSave screen = new ScreenSave { Name = "Main" };
        InstanceSave instance = new InstanceSave { Name = "Label" };
        StateSaveCategory category = new StateSaveCategory { Name = "Buttons" };
        StateSave hover = new StateSave { Name = "Hover" };
        StateSave defaultState = new StateSave { Name = "Default" };

        string?[] keys =
        {
            memory.KeyFor(component, defaultState, null, NoInstances, null),
            memory.KeyFor(screen, defaultState, null, NoInstances, null),
            memory.KeyFor(component, hover, category, NoInstances, null),
            memory.KeyFor(component, null, category, NoInstances, null),
            memory.KeyFor(component, defaultState, null, new[] { instance }, null),
            memory.KeyFor(component, null, category, new[] { instance }, null),
        };

        keys.ShouldAllBe(key => key != null);
        keys.ShouldBeUnique();
        // The state an instance is shown in does not change its key.
        memory.KeyFor(component, hover, category, new[] { instance }, null).ShouldBe(keys[4]);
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

    [Fact]
    public void KeyFor_Behavior_IncludesItsInstance()
    {
        VariableGridScrollMemory memory = new VariableGridScrollMemory();
        BehaviorSave behavior = new BehaviorSave { Name = "ButtonBehavior" };
        InstanceSave instance = new InstanceSave { Name = "Label" };

        string? behaviorKey = memory.KeyFor(null, null, null, NoInstances, behavior);
        string? instanceKey = memory.KeyFor(null, null, null, new[] { instance }, behavior);

        behaviorKey.ShouldNotBeNull();
        instanceKey.ShouldNotBeNull();
        instanceKey.ShouldNotBe(behaviorKey);
    }
}
