using Avalonia.Headless.XUnit;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Wireframe;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// #9849, #9850: a line of Derived follows a drag in Derived at every step, and a drag in the component its value comes from
/// after the drop. The line reads the value by a name only Derived exposes, by a name BaseCard exposes from an instance of
/// Label, or through a line that Derived inherits.
/// </summary>
[Trait("Category", "EndToEnd")]
public class DerivedLineDragScenarioTests
{
    [AvaloniaFact]
    public void NameOnlyDerivedExposes_Follows()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave baseCard = AddBaseCard(tree);
        ComponentSave derived = AddDerived(tree, baseCard);
        derived.DefaultState!.Variables.Add(new VariableSave { Name = "First.X", Type = "float", ExposedAsName = "OwnName" });
        AddLine(derived, "Other", "Height = OwnName");
        tree.SaveAll();

        DragFirst(tree, baseCard, derived);
        DragFirst(tree, derived, derived);
    }

    /// <summary>
    /// Derived has no line of its own. <see cref="InheritedReferenceCanvasScenarioTests"/> checks what the canvas draws:
    /// the stand-ins here do not run inherited lines.
    /// </summary>
    [AvaloniaFact]
    public void LineOnlyTheBaseHas_Follows()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave baseCard = AddBaseCard(tree);
        AddLine(baseCard, "Other", "Height = First.X");
        ComponentSave derived = AddDerived(tree, baseCard);
        tree.SaveAll();

        DragFirst(tree, derived, derived, isDrawn: false);

        baseCard.DefaultState!.GetValue("Other.Height").ShouldBe(50f);
    }

    [AvaloniaFact]
    public void LineThatReadsAnInheritedLine_Follows()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave baseCard = AddBaseCard(tree);
        AddLine(baseCard, "End", "Height = Middle.Height");
        ComponentSave derived = AddDerived(tree, baseCard);
        AddLine(derived, "Middle", "Height = First.X");
        AddLine(derived, "Other", "Height = End.Height");
        tree.SaveAll();

        DragFirst(tree, baseCard, derived);
        DragFirst(tree, derived, derived);
    }

    [AvaloniaFact]
    public void NameTheBaseExposesFromAnInstance_FollowsAResizeOfTheInstancesType()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave label = tree.Project.AddComponent("Label");
        foreach (string name in new[] { "X", "Y", "Width", "Height" })
        {
            label.DefaultState!.SetValue(name, 50f, "float");
        }
        ComponentSave baseCard = AddBaseCard(tree);
        tree.Project.AddInstance(baseCard, "Caption", "Label");
        baseCard.DefaultState!.Variables.Add(new VariableSave { Name = "Caption.Width", Type = "float", ExposedAsName = "CaptionWidth" });
        AddLine(baseCard, "Middle", "Height = Caption.Width");
        ComponentSave derived = AddDerived(tree, baseCard);
        AddLine(derived, "Other", "Height = CaptionWidth");
        tree.SaveAll();
        tree.Grid.Select(label);

        using (HandlerDrag drag = new HandlerDrag())
        {
            // Only the width changes. A second changed variable would have every line read again.
            drag.Resize(ResizeSide.Right, (20, 0), (35, 0));
        }

        label.DefaultState!.GetValue("Width").ShouldNotBe(50f);
        derived.DefaultState!.GetValue("Other.Height").ShouldBe(label.DefaultState.GetValue("Width"));
    }

    /// <summary>
    /// The line gives what Derived inherits once the drag passes 50, so its stored result is removed during the drag. The
    /// state Wide reads that result.
    /// </summary>
    [AvaloniaTheory]
    [InlineData("Move", "X")]
    [InlineData("Resize", "Width")]
    [InlineData("Rotate", "Rotation")]
    [InlineData("ScalePolygon", "X")]
    public void InheritedResultRemovedDuringTheDrag_IsFollowedByAnotherState(string gesture, string variable)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave derived = AddDerivedWithAStateReadingAnInheritedResult(tree, variable, start: 30,
            firstType: gesture == "ScalePolygon" ? "Polygon" : "Rectangle");
        StateSave wide = derived.Categories[0].States[0];
        tree.SaveAll();
        tree.Grid.Select(derived.Instances.Single(instance => instance.Name == "First"));
        ProjectFileSnapshot before = tree.SnapshotFiles();

        using (HandlerDrag drag = new HandlerDrag())
        {
            switch (gesture)
            {
                case "Move":
                    drag.Move((20, 0), (35, 0));
                    break;
                case "Resize":
                    drag.Resize(ResizeSide.Right, (20, 0), (35, 0));
                    break;
                case "Rotate":
                    drag.Rotate((-50, -80), (-100, -100));
                    break;
                case "ScalePolygon":
                    drag.ScalePolygon(ResizeSide.Left, (20, 0), (35, 0));
                    break;
            }
        }

        derived.DefaultState!.GetValue("First." + variable).ShouldBeOfType<float>().ShouldBeGreaterThan(50f);
        derived.DefaultState.GetValue("Other.Height").ShouldBeNull();
        wide.GetValue("Middle.Height").ShouldBe(50f);
        tree.Grid.Undo();
        tree.SnapshotFiles().ShouldMatch(before, "one undo takes the drag back");
    }

    /// <summary>The line's stored result is removed during the drag. Its reader is not a plain line in a state of Derived.</summary>
    [AvaloniaTheory]
    [InlineData("exposed result")]
    [InlineData("chain in the state")]
    [InlineData("derived again")]
    [InlineData("screen line")]
    public void InheritedResultRemovedDuringTheDrag_ReachesEveryReader(string reader)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave derived = AddDerivedWithAStateReadingAnInheritedResult(tree, "X", start: 30);
        StateSave wide = derived.Categories[0].States[0];
        (ElementSave Element, StateSave State, string Name) followed = (derived, wide, "Middle.Height");
        switch (reader)
        {
            case "exposed result":
                derived.DefaultState!.GetVariableSave("Other.Height")!.ExposedAsName = "Result";
                ((VariableListSave<string>)wide.VariableLists[0]).Value[0] = "Height = Result";
                break;
            case "chain in the state":
                wide.SetValue("End.Height", 30f, "float");
                AddLine(wide, "End", "Height = Middle.Height");
                followed.Name = "End.Height";
                break;
            case "derived again":
                ComponentSave last = AddDerived(tree, derived, "Last");
                last.DefaultState!.Variables.RemoveAll(variable => variable.Name == "Other.Height");
                last.DefaultState.SetValue("Middle.Height", 30f, "float");
                AddLine(last.DefaultState, "Middle", "Height = Other.Height");
                followed = (last, last.DefaultState, "Middle.Height");
                break;
            case "screen line":
                ScreenSave screen = tree.Project.AddScreen("Main");
                screen.Instances.Add(new InstanceSave { Name = "Card", BaseType = derived.Name, ParentContainer = screen });
                screen.Instances.Add(new InstanceSave { Name = "Target", BaseType = "Rectangle", ParentContainer = screen });
                screen.DefaultState!.SetValue("Target.Height", 30f, "float");
                AddLine(screen.DefaultState, "Target", "Height = Card.Other.Height");
                followed = (screen, screen.DefaultState, "Target.Height");
                break;
        }
        tree.SaveAll();
        tree.Grid.Select(derived.Instances.Single(instance => instance.Name == "First"));

        using (HandlerDrag drag = new HandlerDrag())
        {
            drag.Move((20, 0), (35, 0));
        }

        derived.DefaultState!.GetValue("Other.Height").ShouldBeNull();
        followed.State.GetValue(followed.Name).ShouldBe(50f);
        tree.Grid.Undo();
        followed.Element.AllStates.Single(state => state.Name == followed.State.Name).GetValue(followed.Name).ShouldBe(30f);
    }

    // Moves First in edited. Derived is only displayed, and so only follows each step, when it is the edited one.
    private static void DragFirst(ProjectTreeHarness tree, ComponentSave edited, ComponentSave derived, bool isDrawn = true)
    {
        tree.Grid.Select(edited.Instances.Single(instance => instance.Name == "First"));
        object? before = derived.DefaultState!.GetValue("Other.Height");
        List<(object? Source, object? Other, float Drawn)> steps = new();

        using (HandlerDrag drag = new HandlerDrag())
        {
            drag.AfterStep = () => steps.Add((edited.DefaultState!.GetValue("First.X"), derived.DefaultState.GetValue("Other.Height"),
                drag.VisualOf("Other").Height));
            drag.Move((20, 0), (35, 0));
        }

        steps.Count.ShouldBe(2);
        steps[0].Source.ShouldNotBe(steps[1].Source);
        if (edited == derived)
        {
            steps.ShouldAllBe(step => Equals(step.Other, step.Source) && (!isDrawn || Equals(step.Drawn, step.Source)));
        }
        derived.DefaultState.GetValue("Other.Height").ShouldBe(steps[1].Source);
        tree.Grid.Undo();
        derived.DefaultState.GetValue("Other.Height").ShouldBe(before);
    }

    /// <summary>
    /// Derived, whose Other.Height is First's <paramref name="variable"/> up to the inherited 50 by a line of its base, and
    /// whose state Wide sets Middle.Height to Other.Height.
    /// </summary>
    internal static ComponentSave AddDerivedWithAStateReadingAnInheritedResult(ProjectTreeHarness tree, string variable, float start,
        string firstType = "Rectangle")
    {
        ComponentSave baseCard = AddBaseCard(tree);
        baseCard.Instances.Single(instance => instance.Name == "First").BaseType = firstType;
        AddLine(baseCard, "Other", $"Height = Min(First.{variable}, 50)");
        ComponentSave derived = AddDerived(tree, baseCard);
        derived.DefaultState!.SetValue("First." + variable, start, "float");
        derived.DefaultState.SetValue("Other.Height", start, "float");
        StateSave wide = new StateSave { Name = "Wide", ParentContainer = derived };
        wide.SetValue("Middle.Height", start, "float");
        wide.VariableLists.Add(new VariableListSave<string>
        {
            Name = "Middle.VariableReferences", Type = "string", Value = new List<string> { "Height = Other.Height" }
        });
        StateSaveCategory sizes = new StateSaveCategory { Name = "Sizes" };
        sizes.States.Add(wide);
        derived.Categories.Add(sizes);
        return derived;
    }

    internal static ComponentSave AddBaseCard(ProjectTreeHarness tree)
    {
        ComponentSave baseCard = tree.Project.AddComponent("BaseCard");
        foreach (string name in new[] { "First", "Middle", "End", "Other" })
        {
            tree.Project.AddInstance(baseCard, name, "Rectangle");
            foreach (string variable in new[] { "X", "Y", "Width", "Height" })
            {
                baseCard.DefaultState!.SetValue($"{name}.{variable}", 50f, "float");
            }
        }
        return baseCard;
    }

    internal static ComponentSave AddDerived(ProjectTreeHarness tree, ComponentSave baseCard, string name = "Derived")
    {
        ComponentSave derived = tree.Project.AddComponent(name);
        derived.BaseType = baseCard.Name;
        foreach (InstanceSave instance in baseCard.Instances)
        {
            derived.Instances.Add(new InstanceSave
            {
                Name = instance.Name, BaseType = instance.BaseType, ParentContainer = derived, DefinedByBase = true
            });
        }
        // The results of the lines, which a typed line stores.
        derived.DefaultState!.SetValue("Other.Height", 50f, "float");
        return derived;
    }

    private static void AddLine(ComponentSave component, string owner, string line) => AddLine(component.DefaultState!, owner, line);

    internal static void AddLine(StateSave state, string owner, string line) =>
        state.VariableLists.Add(new VariableListSave<string>
        {
            Name = owner + ".VariableReferences", Type = "string", Value = new List<string> { line }
        });
}
