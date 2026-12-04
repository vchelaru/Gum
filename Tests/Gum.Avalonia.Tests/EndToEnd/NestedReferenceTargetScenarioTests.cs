using Avalonia.Headless.XUnit;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Avalonia.Tests.VariableGrid;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// A reference row whose target is on an instance inside a component instance (<c>InnerInst.Box.Width</c>) stores a
/// value nobody can remove by hand, so deleting the row in the Variables tab removes the value too (#8868).
/// </summary>
[Trait("Category", "EndToEnd")]
public class NestedReferenceTargetScenarioTests
{
    [AvaloniaFact]
    public void DeletingARowWithANestedTarget_RemovesItsValue_AndUndoRedoRestoresAndRemovesIt()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave inner = tree.Project.AddComponent("Inner");
        tree.Project.AddInstance(inner, "Box", "Container");
        ComponentSave outer = tree.Project.AddComponent("Outer");
        InstanceSave innerInst = tree.Project.AddInstance(outer, "InnerInst", "Inner");
        tree.Project.AddInstance(outer, "Src", "Container");
        // The row and the value it stored, as a project file can hold them; typing normalizes a dotted left side.
        StateSave state = outer.GetDefaultStateOrThrow();
        state.VariableLists.Add(new VariableListSave<string>
        {
            Name = "InnerInst.VariableReferences",
            Type = "string",
            Value = new List<string> { "Box.Width = Src.Width", "Height = Src.Width" },
        });
        state.Variables.Add(new VariableSave { Name = "Src.Width", Type = "float", Value = 30f, SetsValue = true });
        state.Variables.Add(new VariableSave { Name = "InnerInst.Box.Width", Type = "float", Value = 30f, SetsValue = true });

        tree.Click(tree.NodeFor(outer));
        tree.Click(tree.NodeFor(innerInst));
        tree.Grid.TypeLinesAndApply("VariableReferences", "Height = Src.Width");

        VariableGridHarness.StoredValue(outer, "InnerInst.Box.Width").ShouldBeNull();

        tree.Undo();
        VariableGridHarness.StoredValue(outer, "InnerInst.Box.Width").ShouldBe(30f);

        tree.Redo();
        VariableGridHarness.StoredValue(outer, "InnerInst.Box.Width").ShouldBeNull();
        tree.AssertOracles();
    }

    [AvaloniaFact]
    public void ReplacingARowThatCarriesAValueIntoContainers_RemovesTheCarriedValue_AndUndoRedoRestoresAndRemovesIt()
    {
        // Box.Width follows Inner.Width, so Outer storing InnerInst.Width also stores InnerInst.Box.Width.
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave inner = tree.Project.AddComponent("Inner");
        InstanceSave box = tree.Project.AddInstance(inner, "Box", "Container");
        ComponentSave outer = tree.Project.AddComponent("Outer");
        tree.Project.AddInstance(outer, "InnerInst", "Inner");
        inner.GetDefaultStateOrThrow().VariableLists.Add(new VariableListSave<string>
        {
            Name = "Box.VariableReferences",
            Type = "string",
            Value = new List<string> { "Width = Components/Inner.Width" },
        });
        StateSave outerState = outer.GetDefaultStateOrThrow();
        outerState.Variables.Add(new VariableSave { Name = "InnerInst.Width", Type = "float", Value = 77f, SetsValue = true });
        outerState.Variables.Add(new VariableSave { Name = "InnerInst.Box.Width", Type = "float", Value = 77f, SetsValue = true });

        tree.Click(tree.NodeFor(inner));
        tree.Click(tree.NodeFor(box));
        tree.Grid.TypeLinesAndApply("VariableReferences", "Width = 10");

        VariableGridHarness.StoredValue(outer, "InnerInst.Box.Width").ShouldBeNull();

        tree.Undo();
        VariableGridHarness.StoredValue(outer, "InnerInst.Box.Width").ShouldBe(77f);

        tree.Redo();
        VariableGridHarness.StoredValue(outer, "InnerInst.Box.Width").ShouldBeNull();
        tree.AssertOracles();
    }
}
