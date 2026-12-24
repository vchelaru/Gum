using Avalonia.Headless.XUnit;
using Gum.Avalonia.Tests.VariableGrid;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Wireframe;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// The base component exposes Middle's height, and a component derived from it has the lines: Middle reads First, and End
/// reads Middle. A typed edit of First stores the new value in both, by either name of the height.
/// </summary>
[Trait("Category", "EndToEnd")]
public class ExposedInBaseReferenceScenarioTests
{
    public static TheoryData<int, bool, string, bool> Cases()
    {
        TheoryData<int, bool, string, bool> cases = new();
        foreach (int levels in new[] { 1, 2 })
        {
            foreach (bool isMiddleLineInBase in new[] { false, true })
            {
                foreach (string read in new[] { "Middle.Height", "MiddleHeight" })
                {
                    cases.Add(levels, isMiddleLineInBase, read, false);
                    cases.Add(levels, isMiddleLineInBase, read, true);
                }
            }
        }
        return cases;
    }

    [AvaloniaTheory]
    [MemberData(nameof(Cases))]
    public void TypedInBase_ReachesTheLinesOfTheDerivedComponent(int levels, bool isMiddleLineInBase, string read, bool isEndFirst)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        List<ComponentSave> chain = Build(tree, levels, isMiddleLineInBase, read, isEndFirst);
        ComponentSave derived = chain[^1];
        tree.Grid.Select(chain[0].Instances[0]);

        tree.Grid.TypeAndEnter("X", "70");

        Height(derived, "End").ShouldBe(70f);
        Height(derived, "Middle").ShouldBe(70f);
        tree.Grid.Undo();
        Height(derived, "End").ShouldBe(50f);
    }

    [AvaloniaTheory]
    [MemberData(nameof(Cases))]
    public void TypedInDerived_ReachesItsLines(int levels, bool isMiddleLineInBase, string read, bool isEndFirst)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        List<ComponentSave> chain = Build(tree, levels, isMiddleLineInBase, read, isEndFirst);
        ComponentSave derived = chain[^1];
        tree.Grid.Select(derived.Instances[0]);

        tree.Grid.TypeAndEnter("X", "70");

        Height(derived, "End").ShouldBe(70f);
        Height(chain[0], "Middle").ShouldBe(50f);
    }

    /// <summary>The height is typed in the component between the one that exposes it and the one that reads it.</summary>
    [AvaloniaTheory]
    [InlineData("Middle.Height")]
    [InlineData("MiddleHeight")]
    public void TypedBetweenTheNameAndTheLine_ReachesTheLine(string read)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        List<ComponentSave> chain = Build(tree, levels: 2, isMiddleLineInBase: false, read, isEndFirst: false);
        chain[2].DefaultState!.VariableLists.RemoveAll(list => list.SourceObject == "Middle");
        chain[1].DefaultState!.Variables.Add(new VariableSave { Name = "Middle.Height", Type = "float", Value = 50f, SetsValue = true });
        tree.SaveAll();
        tree.Grid.Select(chain[1].Instances[1]);

        tree.Grid.TypeAndEnter("Height", "70");

        Height(chain[2], "End").ShouldBe(70f);
    }

    /// <summary>A category state of the derived component reads the height that its Default state sets.</summary>
    [AvaloniaTheory]
    [InlineData("Middle.Height")]
    [InlineData("MiddleHeight")]
    public void TypedInDerived_ReachesALineOfItsOtherState(string read)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave derived = Build(tree, levels: 1, isMiddleLineInBase: false, read, isEndFirst: false)[1];
        derived.DefaultState!.VariableLists.Clear();
        derived.DefaultState.Variables.Add(new VariableSave { Name = "Middle.Height", Type = "float", Value = 50f, SetsValue = true });
        StateSave wide = new StateSave { Name = "Wide", ParentContainer = derived };
        wide.SetValue("End.Height", 50f, "float");
        wide.VariableLists.Add(new VariableListSave<string>
        {
            Name = "End.VariableReferences",
            Type = "string",
            Value = new List<string> { "Height = " + read }
        });
        StateSaveCategory sizes = new StateSaveCategory { Name = "Sizes" };
        sizes.States.Add(wide);
        derived.Categories.Add(sizes);
        tree.SaveAll();
        tree.Grid.Select(derived.Instances[1]);

        tree.Grid.TypeAndEnter("Height", "70");

        wide.GetValue("End.Height").ShouldBe(70f);
    }

    /// <summary>A line of the derived component reads the dragged value, by the name the base exposes it as.</summary>
    [AvaloniaTheory]
    [InlineData("move", "X", "FirstValue")]
    [InlineData("move", "X", "First.X")]
    [InlineData("resize", "Width", "FirstValue")]
    [InlineData("resize", "Width", "First.Width")]
    [InlineData("rotate", "Rotation", "FirstValue")]
    [InlineData("rotate", "Rotation", "First.Rotation")]
    public void DraggedInDerived_ReachesItsLineOnEachStep(string kind, string source, string read)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        List<ComponentSave> chain = Build(tree, levels: 1, isMiddleLineInBase: false, read, isEndFirst: false);
        ComponentSave derived = chain[1];
        foreach (string name in new[] { "X", "Y", "Width", "Height", "Rotation" })
        {
            chain[0].DefaultState!.SetValue("First." + name, 50f, "float");
        }
        chain[0].DefaultState!.GetVariableSave("First." + source)!.ExposedAsName = "FirstValue";
        derived.DefaultState!.VariableLists.RemoveAll(list => list.SourceObject == "Middle");
        tree.SaveAll();
        tree.Grid.Select(derived.Instances[0]);
        List<(object? Source, object? End)> steps = new();

        using (HandlerDrag drag = new HandlerDrag())
        {
            drag.AfterStep = () => steps.Add((derived.DefaultState.GetValue("First." + source), Height(derived, "End")));
            switch (kind)
            {
                case "move":
                    drag.Move((20, 0), (35, 0));
                    break;
                case "resize":
                    drag.Resize(ResizeSide.BottomRight, (20, 10), (35, 20));
                    break;
                default:
                    drag.Rotate((0, 40), (0, 90));
                    break;
            }
        }

        steps.Count.ShouldBe(2);
        steps[0].Source.ShouldNotBe(steps[1].Source);
        steps.ShouldAllBe(step => step.Source != null && Equals(step.End, step.Source));
    }

    // The base, then each component derived from the one before it. The last one has the lines.
    private static List<ComponentSave> Build(ProjectTreeHarness tree, int levels, bool isMiddleLineInBase, string read, bool isEndFirst)
    {
        ComponentSave root = tree.Project.AddComponent("BaseCard");
        foreach (string name in new[] { "First", "Middle", "End" })
        {
            tree.Project.AddInstance(root, name, "Rectangle");
        }
        foreach (string name in new[] { "First.X", "Middle.Height", "End.Height" })
        {
            root.DefaultState!.SetValue(name, 50f, "float");
        }
        root.DefaultState!.GetVariableSave("Middle.Height")!.ExposedAsName = "MiddleHeight";
        List<ComponentSave> chain = new List<ComponentSave> { root };
        for (int level = 1; level <= levels; level++)
        {
            ComponentSave derived = tree.Project.AddComponent("Derived" + level);
            derived.BaseType = chain[^1].Name;
            foreach (InstanceSave instance in root.Instances)
            {
                derived.Instances.Add(new InstanceSave
                {
                    Name = instance.Name, BaseType = instance.BaseType, ParentContainer = derived, DefinedByBase = true
                });
            }
            chain.Add(derived);
        }
        (string Owner, string Line)[] lines = { ("Middle", "Height = First.X"), ("End", "Height = " + read) };
        foreach ((string owner, string line) in isEndFirst ? lines.Reverse() : lines)
        {
            ComponentSave holder = isMiddleLineInBase && owner == "Middle" ? root : chain[^1];
            holder.DefaultState!.VariableLists.Add(new VariableListSave<string>
            {
                Name = owner + ".VariableReferences",
                Type = "string",
                Value = new List<string> { line }
            });
        }
        tree.SaveAll();
        return chain;
    }

    // The value in effect: the component's own, or the nearest base's.
    private static object? Height(ComponentSave component, string instance) =>
        new RecursiveVariableFinder(component.DefaultState!).GetValue(instance + ".Height");
}
