using Avalonia.Headless.XUnit;
using Gum.Avalonia.Tests.VariableGrid;
using Gum.DataTypes;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// #9569: Hud's Caption is an instance of Label with the line <c>Height = @Width</c>. Editing Label's Width in the
/// Variables tab saves the new height in Hud, and undo and redo take both files along in one step.
/// </summary>
[Trait("Category", "EndToEnd")]
public class OwnComponentReferenceScenarioTests
{
    [AvaloniaFact]
    public void EditOfTheComponent_SavesAndShowsTheInstancesNewValue_WithOneUndoStep()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave label = tree.Project.AddComponent("Label");
        ComponentSave hud = tree.Project.AddComponent("Hud");
        InstanceSave caption = tree.Project.AddInstance(hud, "Caption", "Label");
        // Has an instance of Label but no line, so its file is never written.
        ComponentSave unrelated = tree.Project.AddComponent("Unrelated");
        tree.Project.AddInstance(unrelated, "Plain", "Label");
        tree.TreeManager.RefreshUi();
        tree.Click(tree.NodeFor(label));
        tree.Grid.TypeAndEnter("Width", "77");
        tree.Click(tree.NodeFor(caption));
        tree.Grid.TypeLinesAndApply("VariableReferences", "Height = @Width");
        tree.SaveAll();
        AssertHeight(tree, 77f);

        tree.Click(tree.NodeFor(label));
        string unrelatedFile = Directory.GetFiles(tree.Project.ProjectFolder, "Unrelated.gucx", SearchOption.AllDirectories).Single();
        DateTime writtenBefore = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(unrelatedFile, writtenBefore);
        tree.Grid.TypeAndEnter("Width", "55");
        AssertHeight(tree, 55f);

        tree.Undo();
        VariableGridHarness.StoredValue(Find(tree, "Label"), "Width").ShouldBe(77f);
        AssertHeight(tree, 77f);

        tree.Redo();
        VariableGridHarness.StoredValue(Find(tree, "Label"), "Width").ShouldBe(55f);
        AssertHeight(tree, 55f);
        File.GetLastWriteTimeUtc(unrelatedFile).ShouldBe(writtenBefore);

        // The Variables tab shows what the file holds.
        tree.Click(tree.NodeFor(Find(tree, "Hud").GetInstance("Caption")!));
        tree.Grid.FieldText("Height").ShouldBe("55");
        tree.AssertOracles();
    }

    private static ComponentSave Find(ProjectTreeHarness tree, string name) =>
        tree.Project.Project.Components.Single(component => component.Name == name);

    private static void AssertHeight(ProjectTreeHarness tree, float expected)
    {
        ComponentSave hud = Find(tree, "Hud");
        VariableGridHarness.StoredValue(hud, "Caption.Height").ShouldBe(expected);
        VariableGridHarness.StoredValue(tree.Grid.ReadSaved(hud), "Caption.Height").ShouldBe(expected);
    }
}
