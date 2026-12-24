using Avalonia.Headless.XUnit;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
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
            card.DefaultState!.VariableLists.Add(new VariableListSave<string>
            {
                Name = $"{owner}.VariableReferences",
                Type = "string",
                Value = new List<string> { line },
            });
        }
        tree.SaveAll();
        return card;
    }
}
