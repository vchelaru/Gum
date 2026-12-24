using Avalonia.Headless.XUnit;
using Gum.Avalonia.Tests.VariableGrid;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Services;
using GumRuntime;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// End reads Middle's height by its exposed name, and Middle reads First. A typed edit of First stores the new value in
/// both, whichever line comes first in the file.
/// </summary>
[Trait("Category", "EndToEnd")]
public class ExposedReferenceOrderScenarioTests
{
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void TypedEdit_StoresEveryValueInTheChain(bool isEndFirst)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave card = tree.Project.AddComponent("Card");
        InstanceSave first = tree.Project.AddInstance(card, "First", "Rectangle");
        tree.Project.AddInstance(card, "Middle", "Rectangle");
        tree.Project.AddInstance(card, "End", "Rectangle");
        StateSave state = card.DefaultState!;
        foreach (string name in new[] { "First.X", "Middle.Height", "End.Height" })
        {
            state.SetValue(name, 50f, "float");
        }
        state.GetVariableSave("Middle.Height")!.ExposedAsName = "MiddleHeight";
        (string Owner, string Line)[] lines = { ("Middle", "Height = First.X"), ("End", "Height = MiddleHeight") };
        foreach ((string owner, string line) in isEndFirst ? lines.Reverse() : lines)
        {
            state.VariableLists.Add(new VariableListSave<string>
            {
                Name = owner + ".VariableReferences",
                Type = "string",
                Value = new List<string> { line }
            });
        }
        tree.SaveAll();
        tree.Grid.Select(first);

        tree.Grid.TypeAndEnter("X", "77");

        VariableGridHarness.StoredValue(card, "Middle.Height").ShouldBe(77f);
        VariableGridHarness.StoredValue(card, "End.Height").ShouldBe(77f);
        tree.Grid.Undo();
        VariableGridHarness.StoredValue(card, "End.Height").ShouldBe(50f);
    }

    /// <summary>
    /// End's line stands before the name it reads exists. The names are changed between edits, without touching a line,
    /// and each next edit follows the names as they are then, in the stored values and in the cached order.
    /// </summary>
    [AvaloniaFact]
    public void ExposeUndoAndRedo_BetweenEdits_ChangeWhatTheNextEditReaches()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave card = tree.Project.AddComponent("Card");
        InstanceSave first = tree.Project.AddInstance(card, "First", "Rectangle");
        InstanceSave middle = tree.Project.AddInstance(card, "Middle", "Rectangle");
        tree.Project.AddInstance(card, "End", "Rectangle");
        StateSave state = card.DefaultState!;
        foreach (string name in new[] { "First.X", "Middle.Height", "End.Height" })
        {
            state.SetValue(name, 50f, "float");
        }
        foreach ((string owner, string line) in new[] { ("End", "Height = MiddleHeight"), ("Middle", "Height = First.X") })
        {
            state.VariableLists.Add(new VariableListSave<string>
            {
                Name = owner + ".VariableReferences",
                Type = "string",
                Value = new List<string> { line }
            });
        }
        tree.SaveAll();
        tree.Grid.Select(first);

        tree.Grid.TypeAndEnter("X", "60");
        End().ShouldBe((50f, false), "the name does not exist yet");

        TestAppBuilder.Services.GetRequiredService<IExposeVariableService>()
            .ExposeVariable(middle, "Height", "MiddleHeight").Succeeded.ShouldBeTrue();
        tree.Grid.Select(first);
        tree.Grid.TypeAndEnter("X", "70");
        End().ShouldBe((70f, true), "exposed");

        tree.Grid.Undo();
        tree.Grid.Undo();
        card.DefaultState!.Variables.ShouldNotContain(item => item.ExposedAsName == "MiddleHeight");
        End().IsOrdered.ShouldBeFalse("the exposing is undone");

        tree.Grid.Redo();
        tree.Grid.Redo();
        End().ShouldBe((70f, true), "exposed again");

        (float Stored, bool IsOrdered) End() =>
            ((float)card.DefaultState!.GetValue("End.Height")!, VariableReferenceGraph.GetFor(card).HasChains);
    }
}
