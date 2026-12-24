using Avalonia.Headless.XUnit;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Wireframe;
using GumRuntime;
using Shouldly;
using WpfDataUi.DataTypes;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// A value that a variable reference reads from the dragged variable follows at every step of a move, a resize and a
/// rotate, and goes back with undo and a cancel (#9793).
/// </summary>
[Trait("Category", "EndToEnd")]
public class DragReferenceScenarioTests
{
    [AvaloniaTheory]
    [InlineData("move", "X", false)]
    [InlineData("move", "X", true)]
    [InlineData("resize", "Width", false)]
    [InlineData("resize", "Width", true)]
    [InlineData("rotate", "Rotation", false)]
    [InlineData("rotate", "Rotation", true)]
    public void Drag_OfInstances_UpdatesWhatReadsThem(string kind, string source, bool isMany)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave card = tree.Project.AddComponent("Card");
        InstanceSave[] boxes = { AddBox(tree, card, "First"), AddBox(tree, card, "Second") };
        AddBox(tree, card, "Follower");
        AddLine(card, "Follower", $"Height = First.{source}");
        AddLine(card, "First", $"StrokeWidth = First.{source}");
        tree.SaveAll();
        tree.Grid.Select(isMany ? boxes : boxes.Take(1).ToArray());
        List<(object? Source, object? Follower, float Drawn, object? Own)> steps = new();

        using (HandlerDrag drag = new HandlerDrag())
        {
            drag.AfterStep = () => steps.Add((Stored(tree, $"First.{source}"), Stored(tree, "Follower.Height"),
                drag.VisualOf("Follower").Height, Stored(tree, "First.StrokeWidth")));
            Run(drag, kind);
        }

        steps.Count.ShouldBe(2);
        steps[0].Source.ShouldNotBe(steps[1].Source);
        steps.ShouldAllBe(step => Equals(step.Follower, step.Source) && Equals(step.Drawn, step.Source) && Equals(step.Own, step.Source));
        Stored(tree, "Follower.Height").ShouldBe(steps[1].Source);
        tree.Grid.Undo();
        Stored(tree, "Follower.Height").ShouldBe(50f);
        Stored(tree, $"First.{source}").ShouldBe(50f);
    }

    /// <summary>The component itself is dragged, and an instance in it reads its variable.</summary>
    [AvaloniaTheory]
    [InlineData("move", "X")]
    [InlineData("resize", "Width")]
    [InlineData("rotate", "Rotation")]
    public void Drag_OfTheElement_UpdatesWhatReadsIt(string kind, string source)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave card = tree.Project.AddComponent("Card");
        AddBox(tree, card, "Follower");
        foreach (string name in new[] { "X", "Y", "Width", "Height", "Rotation" })
        {
            card.DefaultState!.SetValue(name, 50f, "float");
        }
        AddLine(card, "Follower", $"Height = {source}");
        tree.SaveAll();
        tree.Grid.Select(card);
        List<(object? Source, object? Follower, float Drawn)> steps = new();

        using (HandlerDrag drag = new HandlerDrag())
        {
            drag.AfterStep = () => steps.Add((Stored(tree, source), Stored(tree, "Follower.Height"), drag.VisualOf("Follower").Height));
            Run(drag, kind);
        }

        steps.Count.ShouldBe(2);
        steps[0].Source.ShouldNotBe(steps[1].Source);
        steps.ShouldAllBe(step => Equals(step.Follower, step.Source) && Equals(step.Drawn, step.Source));
        Stored(tree, "Follower.Height").ShouldBe(steps[1].Source);
        tree.Grid.Undo();
        Stored(tree, "Follower.Height").ShouldBe(50f);
    }

    /// <summary>End reads Middle, which reads the dragged variable, with the lines written in either order.</summary>
    [AvaloniaTheory]
    [InlineData("move", "X", false, false, false)]
    [InlineData("move", "X", false, false, true)]
    [InlineData("move", "X", false, true, false)]
    [InlineData("move", "X", false, true, true)]
    [InlineData("move", "X", true, false, false)]
    [InlineData("move", "X", true, false, true)]
    [InlineData("move", "X", true, true, false)]
    [InlineData("move", "X", true, true, true)]
    [InlineData("resize", "Width", false, false, false)]
    [InlineData("resize", "Width", false, false, true)]
    [InlineData("resize", "Width", false, true, false)]
    [InlineData("resize", "Width", false, true, true)]
    [InlineData("resize", "Width", true, false, false)]
    [InlineData("resize", "Width", true, false, true)]
    [InlineData("resize", "Width", true, true, false)]
    [InlineData("resize", "Width", true, true, true)]
    [InlineData("rotate", "Rotation", false, false, false)]
    [InlineData("rotate", "Rotation", false, false, true)]
    [InlineData("rotate", "Rotation", false, true, false)]
    [InlineData("rotate", "Rotation", false, true, true)]
    [InlineData("rotate", "Rotation", true, false, false)]
    [InlineData("rotate", "Rotation", true, false, true)]
    [InlineData("rotate", "Rotation", true, true, false)]
    [InlineData("rotate", "Rotation", true, true, true)]
    public void Drag_UpdatesEveryValueInAChain(string kind, string source, bool isElement, bool isEndFirst, bool isExposed)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave card = tree.Project.AddComponent("Card");
        InstanceSave first = AddBox(tree, card, "First");
        AddBox(tree, card, "Middle");
        AddBox(tree, card, "End");
        foreach (string name in new[] { "X", "Y", "Width", "Height", "Rotation" })
        {
            card.DefaultState!.SetValue(name, 50f, "float");
        }
        if (isExposed)
        {
            card.DefaultState!.Variables.Single(variable => variable.Name == "Middle.Height").ExposedAsName = "MiddleHeight";
        }
        (string Owner, string Line)[] lines =
        {
            ("Middle", $"Height = {(isElement ? "" : "First.")}{source}"),
            ("End", $"Height = {(isExposed ? "MiddleHeight" : "Middle.Height")}"),
        };
        foreach ((string owner, string line) in isEndFirst ? lines.Reverse() : lines)
        {
            AddLine(card, owner, line);
        }
        tree.SaveAll();
        if (isElement)
        {
            tree.Grid.Select(card);
        }
        else
        {
            tree.Grid.Select(first);
        }
        List<(object? Source, object? Middle, object? End, float DrawnMiddle, float DrawnEnd)> steps = new();

        using (HandlerDrag drag = new HandlerDrag())
        {
            drag.AfterStep = () => steps.Add((Stored(tree, isElement ? source : $"First.{source}"), Stored(tree, "Middle.Height"),
                Stored(tree, "End.Height"), drag.VisualOf("Middle").Height, drag.VisualOf("End").Height));
            Run(drag, kind);
        }

        steps.Count.ShouldBe(2);
        steps[0].Source.ShouldNotBe(steps[1].Source);
        steps.ShouldAllBe(step => Equals(step.Middle, step.Source) && Equals(step.End, step.Source) &&
            Equals(step.DrawnMiddle, step.Source) && Equals(step.DrawnEnd, step.Source));
    }

    [AvaloniaTheory]
    [InlineData("move", "X")]
    [InlineData("resize", "Width")]
    [InlineData("rotate", "Rotation")]
    public void Cancel_PutsBackWhatReadsTheDraggedValue(string kind, string source)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave card = tree.Project.AddComponent("Card");
        InstanceSave first = AddBox(tree, card, "First");
        AddBox(tree, card, "Follower");
        AddLine(card, "Follower", $"Height = First.{source}");
        tree.SaveAll();
        tree.Grid.Select(first);
        object? during = null;

        using (HandlerDrag drag = new HandlerDrag { IsCanceled = true })
        {
            drag.AfterStep = () => during = Stored(tree, "Follower.Height");
            Run(drag, kind);
        }

        during.ShouldNotBe(50f);
        Stored(tree, "Follower.Height").ShouldBe(50f);
        Stored(tree, $"First.{source}").ShouldBe(50f);
    }

    [AvaloniaTheory]
    [InlineData("move", "X")]
    [InlineData("resize", "Width")]
    [InlineData("rotate", "Rotation")]
    public void Drag_InACategoryState_UpdatesWhatALineOfThatStateReads(string kind, string source)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave card = tree.Project.AddComponent("Card");
        InstanceSave first = AddBox(tree, card, "First");
        AddBox(tree, card, "Follower");
        StateSaveCategory category = new StateSaveCategory { Name = "Looks" };
        StateSave wide = new StateSave { Name = "Wide", ParentContainer = card };
        wide.VariableLists.Add(CreateLine("Follower", $"Height = First.{source}"));
        category.States.Add(wide);
        card.Categories.Add(category);
        tree.SaveAll();
        tree.Grid.Select(first);
        tree.Grid.SelectedState.SelectedStateSave = wide;
        List<(object? Source, object? Follower)> steps = new();

        using (HandlerDrag drag = new HandlerDrag())
        {
            drag.AfterStep = () => steps.Add((wide.GetValue($"First.{source}"), wide.GetValue("Follower.Height")));
            Run(drag, kind);
        }

        steps.Count.ShouldBe(2);
        steps[0].Source.ShouldNotBe(steps[1].Source);
        steps.ShouldAllBe(step => step.Source != null && Equals(step.Follower, step.Source));
    }

    [AvaloniaFact]
    public void RotateStep_RefreshesOnlyTheRowsThatChanged()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave card = tree.Project.AddComponent("Card");
        InstanceSave first = AddBox(tree, card, "First");
        AddLine(card, "First", "StrokeWidth = First.Rotation");
        tree.SaveAll();
        tree.Grid.Select(first);
        tree.Grid.GridManager.RefreshVariablesDataGridValues();
        List<string> updated = new List<string>();
        foreach (InstanceMember member in tree.Grid.Grid.Categories.SelectMany(category => category.Members))
        {
            member.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(InstanceMember.IsDefault))
                {
                    updated.Add(member.Name);
                }
            };
        }
        List<string[]> steps = new List<string[]>();

        using (HandlerDrag drag = new HandlerDrag())
        {
            drag.AfterStep = () =>
            {
                steps.Add(updated.Order().ToArray());
                updated.Clear();
            };
            Run(drag, "rotate");
        }

        steps.Count.ShouldBe(2);
        steps.ShouldAllBe(step => step.SequenceEqual(new[] { "First.Rotation", "First.StrokeWidth" }),
            string.Join(" | ", steps.Select(step => string.Join(",", step))));
    }

    /// <summary>Counts the evaluated right sides, which only a line with an operator reaches.</summary>
    [AvaloniaTheory]
    [InlineData("move", "Other.Width + 1", false)]
    [InlineData("resize", "Other.Width + 1", false)]
    [InlineData("rotate", "Other.Width + 1", false)]
    [InlineData("rotate", "Components/Other.Box.Width + 1", false)]
    [InlineData("rotate", "First.Rotation + 1", true)]
    [InlineData("rotate", "FirstAngle + 1", true)]
    [InlineData("rotate", "Components/Card.First.Rotation + 1", true)]
    [InlineData("rotate", "First.AbsoluteX + 1", true)]
    public void DragStep_EvaluatesLines_OnlyWhenOneReadsWhatChanged(string kind, string right, bool isEvaluated)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave otherComponent = tree.Project.AddComponent("Other");
        AddBox(tree, otherComponent, "Box");
        ComponentSave card = tree.Project.AddComponent("Card");
        InstanceSave first = AddBox(tree, card, "First");
        AddBox(tree, card, "Other");
        AddBox(tree, card, "Follower");
        card.DefaultState!.Variables.Single(variable => variable.Name == "First.Rotation").ExposedAsName = "FirstAngle";
        AddLine(card, "Follower", $"Height = {right}");
        tree.SaveAll();
        tree.Grid.Select(first);
        Func<StateSave, string, string?, GraphicalUiElement?, object?> evaluate = ElementSaveExtensions.CustomEvaluateExpression!;
        int count = 0;
        int inSteps = 0;
        ElementSaveExtensions.CustomEvaluateExpression = (state, text, type, root) =>
        {
            count++;
            return evaluate(state, text, type, root);
        };

        try
        {
            using HandlerDrag drag = new HandlerDrag();
            drag.BeforeSteps = () => count = 0;
            drag.AfterStep = () => inSteps = count;
            Run(drag, kind);
        }
        finally
        {
            ElementSaveExtensions.CustomEvaluateExpression = evaluate;
        }

        (inSteps > 0).ShouldBe(isEvaluated, $"{inSteps} evaluations");
    }

    private static void Run(HandlerDrag drag, string kind)
    {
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

    private static object? Stored(ProjectTreeHarness tree, string name) =>
        tree.Grid.SelectedState.SelectedElement!.DefaultState!.GetValue(name);

    private static void AddLine(ComponentSave component, string owner, string line) =>
        component.DefaultState!.VariableLists.Add(CreateLine(owner, line));

    private static VariableListSave<string> CreateLine(string owner, string line) => new VariableListSave<string>
    {
        Name = $"{owner}.VariableReferences",
        Type = "string",
        Value = new List<string> { line },
    };

    private static InstanceSave AddBox(ProjectTreeHarness tree, ComponentSave component, string name)
    {
        InstanceSave box = tree.Project.AddInstance(component, name, "Rectangle");
        foreach (string variable in new[] { "X", "Y", "Width", "Height", "Rotation", "StrokeWidth" })
        {
            component.DefaultState!.SetValue($"{name}.{variable}", 50f, "float");
        }
        return box;
    }
}
