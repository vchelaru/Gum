using Avalonia.Headless.XUnit;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Wireframe;
using GumRuntime;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// The drag steps of <see cref="LayoutReferenceCanvasScenarioTests"/> without a canvas, so they are checked on any machine.
/// </summary>
[Trait("Category", "EndToEnd")]
public class LayoutReferenceScenarioTests
{
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void DragStep_StoresTheFinishedLayout(bool isEndFirst)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave card = BuildChain(tree, isEndFirst);
        tree.Grid.Select(card.GetInstance("A")!);
        List<(float, float)> steps = new List<(float, float)>();
        List<(float, float)> drawn = new List<(float, float)>();

        using (HandlerDrag drag = new HandlerDrag())
        {
            drag.AfterStep = () =>
            {
                steps.Add(Stored(tree));
                drawn.Add((drag.VisualOf("B").X, drag.VisualOf("C").X));
            };
            drag.Move((20, 0), (35, 0));
        }

        steps.ShouldBe(new[] { (64f, 88f), (79f, 103f) });
        drawn.ShouldBe(steps);
    }

    /// <summary>Twice the lines take about twice the evaluations, not four times. The end of the chain comes first in the file.</summary>
    [AvaloniaFact]
    public void DragStep_EvaluationsGrowWithTheLengthOfAChain()
    {
        int few = CountFor(20);
        CountFor(40).ShouldBeLessThan(few * 3);

        static int CountFor(int lines)
        {
            using ProjectTreeHarness tree = new ProjectTreeHarness();
            ComponentSave card = tree.Project.AddComponent("Card");
            for (int i = 0; i <= lines; i++)
            {
                tree.Project.AddInstance(card, "I" + i, "Container");
                card.DefaultState!.SetValue($"I{i}.X", (float)i, "float");
            }
            for (int i = lines; i > 0; i--)
            {
                AddLine(card, "I" + i, $"X = I{i - 1}.AbsoluteLeft + 1");
            }
            tree.SaveAll();
            tree.Grid.Select(card.GetInstance("I0")!);
            using HandlerDrag drag = new HandlerDrag();
            int evaluations = 0;
            CountEvaluations(count =>
            {
                int before = 0;
                drag.BeforeSteps = () => before = count();
                drag.AfterStep = () => evaluations = count() - before;
                drag.Move((20, 0));
            });
            card.DefaultState!.GetValue($"I{lines}.X").ShouldBe(20f + lines);
            return evaluations;
        }
    }

    /// <summary>Runs <paramref name="action"/>, which gets a way to read how many lines were evaluated so far, and returns the total.</summary>
    internal static int CountEvaluations(Action<Func<int>> action)
    {
        Func<StateSave, string, string?, GraphicalUiElement?, object?> evaluate = ElementSaveExtensions.CustomEvaluateExpression!;
        int count = 0;
        ElementSaveExtensions.CustomEvaluateExpression = (state, text, type, root) =>
        {
            count++;
            return evaluate(state, text, type, root);
        };
        try
        {
            action(() => count);
        }
        finally
        {
            ElementSaveExtensions.CustomEvaluateExpression = evaluate;
        }
        return count;
    }

    internal static void AddLine(ComponentSave card, string owner, string line) =>
        card.DefaultState!.VariableLists.Add(new VariableListSave<string>
        {
            Name = $"{owner}.VariableReferences",
            Type = "string",
            Value = new List<string> { line },
        });

    private static (float B, float C) Stored(ProjectTreeHarness tree)
    {
        StateSave state = tree.SelectedState.SelectedElement!.DefaultState!;
        return ((float)state.GetValue("B.X")!, (float)state.GetValue("C.X")!);
    }

    // A ends at 40, B starts 4 after it and is 20 wide, C starts 4 after B.
    private static ComponentSave BuildChain(ProjectTreeHarness tree, bool isEndFirst)
    {
        ComponentSave card = tree.Project.AddComponent("Card");
        foreach ((string name, float x, float width) in new[] { ("A", 0f, 40f), ("B", 44f, 20f), ("C", 68f, 20f) })
        {
            tree.Project.AddInstance(card, name, "Container");
            card.DefaultState!.SetValue($"{name}.X", x, "float");
            card.DefaultState!.SetValue($"{name}.Width", width, "float");
        }
        (string Owner, string Line)[] lines = { ("B", "X = A.AbsoluteRight + 4"), ("C", "X = B.AbsoluteRight + 4") };
        foreach ((string owner, string line) in isEndFirst ? lines.Reverse() : lines)
        {
            AddLine(card, owner, line);
        }
        tree.SaveAll();
        return card;
    }
}
