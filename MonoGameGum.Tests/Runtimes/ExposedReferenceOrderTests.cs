using FlatRedBall.Glue.StateInterpolation;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Expressions;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.StateAnimation.Runtime;
using Gum.Wireframe;
using GumRuntime;
using Shouldly;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// A line that reads an exposed name (<c>Width = BWidth</c>) runs after the line that writes the variable behind it
/// (<c>B.Width</c>), whatever order they are written in.
/// </summary>
public class ExposedReferenceOrderTests : BaseTestClass
{
    private readonly GumProjectSave _project;

    public ExposedReferenceOrderTests()
    {
        StandardElementsManager.Self.Initialize();
        ElementSaveExtensions.CustomEvaluateExpression = null;
        ElementSaveExtensions.CustomEvaluateExpressionAllBranches = null;
        GumExpressionService.Initialize();
        _project = new GumProjectSave();
        StandardElementSave container = new StandardElementSave { Name = "Container" };
        container.States.Add(StandardElementsManager.Self.GetDefaultStateFor("Container")!.Clone());
        container.DefaultState!.ParentContainer = container;
        _project.StandardElements.Add(container);
        ObjectFinder.Self.GumProjectSave = _project;
    }

    public override void Dispose()
    {
        ElementSaveExtensions.Reset();
        ElementSaveExtensions.CustomEvaluateExpression = null;
        ElementSaveExtensions.CustomEvaluateExpressionAllBranches = null;
        ObjectFinder.Self.GumProjectSave = null;
        base.Dispose();
    }

    // Each instance's Width is exposed as InstanceWidth.
    private ComponentSave AddComponent(string name, string[] instances, params (string Instance, string Line)[] lines)
    {
        ComponentSave component = new ComponentSave { Name = name, BaseType = "Container" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = component };
        component.States.Add(state);
        foreach (string instance in instances)
        {
            component.Instances.Add(new InstanceSave { Name = instance, BaseType = "Container", ParentContainer = component });
            state.Variables.Add(new VariableSave
            {
                Name = instance + ".Width", Type = "float", Value = 10f, SetsValue = true, ExposedAsName = instance + "Width"
            });
        }
        foreach ((string instance, string line) in lines)
        {
            state.VariableLists.Add(new VariableListSave<string>
            {
                Name = instance + ".VariableReferences", Type = "string", Value = new List<string> { line }
            });
        }
        _project.Components.Add(component);
        return component;
    }

    private static float Width(GraphicalUiElement root, string name) => root.GetGraphicalUiElementByName(name)!.Width;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Chain_ThroughAnExposedName_IsRightAtCreationAndAfterAChange(bool isEndFirst)
    {
        (string, string)[] lines = { ("B", "Width = A.Width + 1"), ("C", "Width = BWidth + 1") };
        ComponentSave card = AddComponent("Card", new[] { "A", "B", "C" }, isEndFirst ? lines.Reverse().ToArray() : lines);
        card.DefaultState!.SetValue("A.Width", 20f, "float");

        GraphicalUiElement visual = card.ToGraphicalUiElement();
        (Width(visual, "B"), Width(visual, "C")).ShouldBe((21f, 22f));

        visual.GetGraphicalUiElementByName("A")!.Width = 40;
        (Width(visual, "B"), Width(visual, "C")).ShouldBe((41f, 42f));

        _project.ApplyAllVariableReferences();
        card.DefaultState!.GetValue("B.Width").ShouldBe(21f);
        card.DefaultState!.GetValue("C.Width").ShouldBe(22f);
    }

    // Playing reuses its variables, so one of them holds the name of each category's variable in turn.
    [Fact]
    public void PlayingAnAnimation_OfTwoCategories_DoesNotCountAsANameChange()
    {
        ContainerRuntime root = new ContainerRuntime { Name = "Root" };
        AnimationRuntime animation = new AnimationRuntime { Name = "Move" };
        foreach (string name in new[] { "Box", "Fill" })
        {
            root.AddChild(new ContainerRuntime { Name = name });
            StateSaveCategory category = new StateSaveCategory { Name = name + "States" };
            root.Categories[category.Name] = category;
            foreach (int time in new[] { 0, 1 })
            {
                StateSave state = new StateSave { Name = "At" + time };
                state.Variables.Add(new VariableSave
                {
                    Name = name + ".X", Type = "float", Value = time * 100f, SetsValue = true, ExposedAsName = name + "X"
                });
                category.States.Add(state);
                animation.Keyframes.Add(new KeyframeRuntime
                {
                    Time = time, StateName = category.Name + "/" + state.Name, InterpolationType = InterpolationType.Linear
                });
            }
        }
        animation.Keyframes.Sort((first, second) => first.Time.CompareTo(second.Time));
        animation.RefreshCumulativeStates(root);
        int version = VariableSave.ExposedNamesVersion;

        animation.ApplyAtTimeTo(0.25, root);
        animation.ApplyAtTimeTo(0.5, root);

        root.GetGraphicalUiElementByName("Box")!.X.ShouldBe(50f);
        root.GetGraphicalUiElementByName("Fill")!.X.ShouldBe(50f);
        VariableSave.ExposedNamesVersion.ShouldBe(version);
    }

    // The lines never change; only the names do.
    [Fact]
    public void ExposingRenamingAndUnexposing_InPlace_ChangesTheOrder()
    {
        ComponentSave card = AddComponent("Card", new[] { "A", "B", "C" }, ("C", "Width = BWidth + 1"), ("B", "Width = A.Width + 1"));
        VariableSave exposed = card.DefaultState!.GetVariableSave("B.Width")!;
        exposed.ExposedAsName = null;
        VariableReferenceGraph.GetFor(card).HasChains.ShouldBeFalse();

        exposed.ExposedAsName = "BWidth";
        VariableReferenceGraph graph = VariableReferenceGraph.GetFor(card);
        graph.OrderedRows.Select(row => row.WrittenName).ShouldBe(new[] { "B.Width", "C.Width" });
        GraphicalUiElement visual = card.ToGraphicalUiElement();
        (Width(visual, "B"), Width(visual, "C")).ShouldBe((11f, 12f));
        VariableReferenceGraph.GetFor(card).ShouldBeSameAs(graph);

        exposed.ExposedAsName = "Other";
        VariableReferenceGraph.GetFor(card).HasChains.ShouldBeFalse();

        exposed.ExposedAsName = "BWidth";
        VariableReferenceGraph.GetFor(card).HasChains.ShouldBeTrue();
        card.DefaultState.Variables.Remove(exposed);
        VariableReferenceGraph.GetFor(card).HasChains.ShouldBeFalse();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Chain_WithoutExpressions_FollowsAChange(bool isEndFirst)
    {
        ElementSaveExtensions.CustomEvaluateExpression = null;
        ElementSaveExtensions.CustomEvaluateExpressionAllBranches = null;
        (string, string)[] lines = { ("B", "Width = A.Width"), ("C", "Width = BWidth") };
        ComponentSave card = AddComponent("Card", new[] { "A", "B", "C" }, isEndFirst ? lines.Reverse().ToArray() : lines);
        GraphicalUiElement visual = card.ToGraphicalUiElement();

        visual.GetGraphicalUiElementByName("A")!.Width = 40;

        (Width(visual, "B"), Width(visual, "C")).ShouldBe((40f, 40f));
    }

    [Theory]
    [InlineData(new[] { 0, 1, 2, 3 })]
    [InlineData(new[] { 3, 2, 1, 0 })]
    [InlineData(new[] { 2, 0, 3, 1 })]
    public void LongerChain_RunsInDependencyOrder(int[] order)
    {
        (string, string)[] lines =
        {
            ("B", "Width = AWidth + 1"), ("C", "Width = BWidth + 1"), ("D", "Width = C.Width + 1"), ("E", "Width = DWidth + 1")
        };
        ComponentSave card = AddComponent("Card", new[] { "A", "B", "C", "D", "E" }, order.Select(i => lines[i]).ToArray());

        card.ApplyVariableReferences(card.DefaultState!);

        new[] { "B", "C", "D", "E" }.Select(name => card.DefaultState!.GetValue(name + ".Width")).ShouldBe(new object[] { 11f, 12f, 13f, 14f });
        GraphicalUiElement visual = card.ToGraphicalUiElement();
        visual.GetGraphicalUiElementByName("A")!.Width = 40;
        new[] { "B", "C", "D", "E" }.Select(name => Width(visual, name)).ShouldBe(new[] { 41f, 42f, 43f, 44f });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Chain_InACategoryState_RunsInDependencyOrder(bool isEndFirst)
    {
        ComponentSave card = AddComponent("Card", new[] { "A", "B", "C" });
        StateSave wide = new StateSave { Name = "Wide", ParentContainer = card };
        (string Instance, string Line)[] lines = { ("B", "Width = A.Width + 1"), ("C", "Width = BWidth + 1") };
        foreach ((string instance, string line) in isEndFirst ? lines.Reverse().ToArray() : lines)
        {
            wide.VariableLists.Add(new VariableListSave<string>
            {
                Name = instance + ".VariableReferences", Type = "string", Value = new List<string> { line }
            });
        }
        card.Categories.Add(new StateSaveCategory { Name = "Looks", States = { wide } });

        card.ApplyVariableReferences(wide);

        wide.GetValue("B.Width").ShouldBe(11f);
        wide.GetValue("C.Width").ShouldBe(12f);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ChainAcrossTwoElements_IsAppliedInOnePass(bool isEndFirst)
    {
        (string, string)[] lines = { ("B", "Width = A.Width + 1"), ("C", "Width = BWidth + 1") };
        ComponentSave reader = AddComponent("Reader", new[] { "R", "S" },
            ("S", "Width = RWidth + 1"), ("R", "Width = Components/Source.CWidth + 1"));
        AddComponent("Source", new[] { "A", "B", "C" }, isEndFirst ? lines.Reverse().ToArray() : lines);

        _project.ApplyAllVariableReferences();

        reader.DefaultState!.GetValue("R.Width").ShouldBe(13f);
        reader.DefaultState!.GetValue("S.Width").ShouldBe(14f);
    }

    [Fact]
    public void LoopThroughAnExposedName_IsNotEvaluated()
    {
        ComponentSave card = AddComponent("Card", new[] { "A", "B", "C" },
            ("A", "Width = BWidth + 1"), ("B", "Width = AWidth + 1"), ("C", "Width = CWidth + 1"));

        VariableReferenceGraph.GetFor(card).CyclicRows.Count.ShouldBe(3);
        _project.ApplyAllVariableReferences();
        _project.ApplyAllVariableReferences();

        new[] { "A", "B", "C" }.Select(name => card.DefaultState!.GetValue(name + ".Width")).ShouldBe(new object[] { 10f, 10f, 10f });
    }

    [Fact]
    public void LoopThroughTwoElementsAndAnExposedName_IsNotEvaluated()
    {
        ComponentSave one = AddComponent("One", new[] { "A" }, ("A", "Width = Components/Two.BWidth + 1"));
        ComponentSave two = AddComponent("Two", new[] { "B" }, ("B", "Width = Components/One.AWidth + 1"));

        _project.ApplyAllVariableReferences();
        _project.ApplyAllVariableReferences();

        one.DefaultState!.GetValue("A.Width").ShouldBe(10f);
        two.DefaultState!.GetValue("B.Width").ShouldBe(10f);
        VariableReferenceGraph.FindCrossElementLoop(one, VariableReferenceGraph.GetForState(one, one.DefaultState!).CyclicRows.Single())!
            .Count.ShouldBe(2);
    }
}
