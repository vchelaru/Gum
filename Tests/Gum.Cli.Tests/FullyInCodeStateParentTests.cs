using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices.CodeGeneration;
using Shouldly;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace Gum.Cli.Tests;

// #8711: a Parent set in a category state reparents the instance where a by-name build puts it.
[Collection(GeneratedFormsConstructionHarness.CollectionName)]
public class FullyInCodeStateParentTests : GeneratedFormsConstructionHarness
{
    public FullyInCodeStateParentTests(SharedBuilds sharedBuilds) : base(sharedBuilds)
    {
    }

    // A Parent set only in a category state moves the instance when the state is applied.
    [Fact]
    public void FullyInCode_ParentSetInACategoryState_MatchesByName()
    {
        List<string> differences = CompareElementsWithByName(OutputLibrary.GumForms, project =>
        {
            ComponentSave holder = AddComponent(project, "StateParent/Holder", "Container", ("Panel", "Container"));
            holder.Instances.Add(new InstanceSave { Name = "Moved", BaseType = "Container", ParentContainer = holder });
            StateSaveCategory placement = new StateSaveCategory { Name = "Placement" };
            StateSave inPanel = new StateSave { Name = "InPanel", ParentContainer = holder };
            inPanel.Variables.Add(new VariableSave { Name = "Moved.Parent", Type = "string", Value = "Panel", SetsValue = true });
            placement.States.Add(inPanel);
            holder.Categories.Add(placement);
        }, element => element.Name == "StateParent/Holder");

        differences.ShouldBeEmpty(string.Join("\n", differences));
    }

    // Parents at depth 0 to 2 and one and two components deep, an empty Parent, two Parents in one state whose names sort
    // against instance order, a Parent between X and Y, and switching between states, on a component and a screen.
    [Fact]
    public void FullyInCode_CategoryStateParentsAndStateSwitches_MatchByName()
    {
        List<string> differences = new List<string>();
        WithGumExpressions(() =>
        {
            Assembly generated = GenerateAndCompile(OutputLibrary.GumForms, editProject: project =>
            {
                AddComponent(project, "StateParentSweep/Slotted", "Container", ("Slot", "Container"));
                AddComponent(project, "StateParentSweep/Wrapper", "Container", ("Holder", "StateParentSweep/Slotted"));

                ComponentSave nest = AddComponent(project, "StateParentSweep/Nest", "Container", ("Outer", "Container"));
                foreach ((string name, string baseType) in new[] { ("Inner", "Container"), ("Deep", "Container"),
                    ("Nested", "StateParentSweep/Slotted"), ("Wrapped", "StateParentSweep/Wrapper"), ("Moved", "Container"), ("Also", "Container") })
                {
                    nest.Instances.Add(new InstanceSave { Name = name, BaseType = baseType, ParentContainer = nest });
                }
                SetValue(nest, "Inner.Parent", "string", "Outer");
                SetValue(nest, "Deep.Parent", "string", "Inner");
                SetValue(nest, "Deep.ChildrenLayout", "ChildrenLayout", ChildrenLayout.TopToBottomStack);
                AddPlacementCategory(nest,
                    ("ToOuter", new[] { ("Moved.Parent", "string", (object)"Outer") }),
                    ("ToInner", new[] { ("Moved.Parent", "string", (object)"Inner") }),
                    ("ToDeep", new[] { ("Moved.Parent", "string", (object)"Deep") }),
                    ("ToSlot", new[] { ("Moved.Parent", "string", (object)"Nested.Slot") }),
                    ("ToDeepSlot", new[] { ("Moved.Parent", "string", (object)"Wrapped.Holder.Slot") }),
                    ("ToRoot", new[] { ("Moved.Parent", "string", (object)"") }),
                    ("Positioned", new[] { ("Moved.X", "float", (object)5f), ("Moved.Parent", "string", "Deep"), ("Moved.Y", "float", 7f) }),
                    ("BothToDeep", new[] { ("Also.Parent", "string", (object)"Deep"), ("Moved.Parent", "string", "Deep") }));

                ScreenSave screen = AddScreen(project, "StateParentSweep/Screen", baseType: null, ("Panel", "Container"));
                screen.Instances.Add(new InstanceSave { Name = "Moved", BaseType = "Container", ParentContainer = screen });
                AddPlacementCategory(screen,
                    ("InPanel", new[] { ("Moved.Parent", "string", (object)"Panel") }),
                    ("ToRoot", new[] { ("Moved.Parent", "string", (object)"") }));
            });
            LoadProjectForFindByName();

            ElementSave nest = ObjectFinder.Self.GetElementSave("StateParentSweep/Nest")!;
            foreach (string[] sequence in new[]
            {
                new[] { "ToOuter" }, new[] { "ToInner" }, new[] { "ToDeep" }, new[] { "ToSlot" }, new[] { "ToDeepSlot" }, new[] { "ToRoot" },
                new[] { "Positioned" }, new[] { "BothToDeep" },
                new[] { "ToDeep", "ToInner", "ToDeep" }, new[] { "ToDeep", "ToRoot" }, new[] { "ToSlot", "ToOuter" },
                new[] { "ToDeepSlot", "ToSlot" },
                new[] { "BothToDeep", "ToOuter" },
            })
            {
                differences.AddRange(CompareElementWithByName(generated, OutputLibrary.GumForms, nest,
                    sequence.Select(state => ("Placement", state)).ToArray()));
            }

            ElementSave screen = ObjectFinder.Self.GetElementSave("StateParentSweep/Screen")!;
            foreach (string[] sequence in new[] { new[] { "InPanel" }, new[] { "ToRoot" }, new[] { "InPanel", "ToRoot" } })
            {
                differences.AddRange(CompareElementWithByName(generated, OutputLibrary.GumForms, screen,
                    sequence.Select(state => ("Placement", state)).ToArray()));
            }
        });

        differences.ShouldBeEmpty(string.Join("\n", differences));
    }

    private static void AddPlacementCategory(ElementSave element, params (string State, (string Name, string Type, object Value)[] Variables)[] states)
    {
        StateSaveCategory category = new StateSaveCategory { Name = "Placement" };
        foreach ((string stateName, (string Name, string Type, object Value)[] variables) in states)
        {
            StateSave state = new StateSave { Name = stateName, ParentContainer = element };
            foreach ((string name, string type, object value) in variables)
            {
                state.Variables.Add(new VariableSave { Name = name, Type = type, Value = value, SetsValue = true });
            }
            category.States.Add(state);
        }
        element.Categories.Add(category);
    }
}
