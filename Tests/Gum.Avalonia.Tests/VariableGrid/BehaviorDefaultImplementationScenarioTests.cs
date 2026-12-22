using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using AvaloniaDataUi.Controls;
using Gum.Avalonia.Shell;
using Gum.Avalonia.Tests.Harness;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.Plugins.Errors;
using Gum.Undo;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using System.Linq;
using WpfDataUi.Controls;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>A selected behavior's Default Implementation drop-down, whose first option is null ("no default") (#9251).</summary>
public class BehaviorDefaultImplementationScenarioTests
{
    [AvaloniaFact]
    public void PickingAComponentThenNone_ShowsNoneAndWritesNull()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        BehaviorSave behavior = new BehaviorSave { Name = "ClickBehavior" };
        grid.Project.Project.Behaviors.Add(behavior);
        ComponentSave button = grid.Project.AddComponent("Button");
        button.Behaviors.Add(new ElementBehaviorReference { BehaviorName = behavior.Name });
        grid.Select(behavior);

        // Picking refreshes the row, which compared its items against the null option.
        Pick(grid, "Button");
        behavior.DefaultImplementation.ShouldBe("Button");
        grid.Select(button);
        grid.Select(behavior);
        ComboBox combo = DefaultImplementationCombo(grid);
        combo.Items.Cast<object>().ShouldBe(new object[] { ComboBoxDisplayLogic.NullSentinel, "Button" });
        combo.SelectedItem.ShouldBe("Button");

        Pick(grid, ComboBoxDisplayLogic.NullSentinel);
        behavior.DefaultImplementation.ShouldBeNull();
        grid.Select(button);
        grid.Select(behavior);
        DefaultImplementationCombo(grid).SelectedItem.ShouldBe(ComboBoxDisplayLogic.NullSentinel);
    }

    /// <summary>
    /// A default naming a component the project lacks stays shown and stored until another is picked, and its GUM0054 row
    /// in the Errors tab goes away with the pick and comes back with its undo (#9469).
    /// </summary>
    [AvaloniaFact]
    public void AStoredNameNoComponentHas_ShowsThatName_AndKeepsItUntilPicked()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave myToggle = grid.Project.AddComponent("Controls/MyToggle");
        myToggle.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "ToggleBehavior" });
        grid.Project.Project.Behaviors.Add(new BehaviorSave { Name = "ToggleBehavior", DefaultImplementation = "Controls/TreeViewToggle" });
        grid.Project.Project.BehaviorReferences.Add(new BehaviorReference { Name = "ToggleBehavior" });
        grid.Project.SaveAndReload();
        BehaviorSave behavior = grid.Project.Project.Behaviors.Single();
        string behaviorFile = Path.Combine(grid.Project.ProjectFolder, "Behaviors", "ToggleBehavior.behx");
        string savedBefore = File.ReadAllText(behaviorFile);
        object content = TestAppBuilder.Services.GetRequiredService<AvaloniaTabManager>().AllTabs.Single(tab => tab.Title == "Errors").Content;
        AllErrorsViewModel errors = content as AllErrorsViewModel ?? (AllErrorsViewModel)((Control)content).DataContext!;
        AsyncWorkWait.Until(() => errors.Errors.Any(error => error.Code == "GUM0054"), TimeSpan.FromSeconds(10),
            "the GUM0054 row", () => global::Avalonia.Threading.Dispatcher.UIThread.RunJobs(), grid.Project.Dialogs.Messages);

        grid.Select(behavior);
        ComboBox combo = DefaultImplementationCombo(grid);
        combo.SelectedItem.ShouldBe("Controls/TreeViewToggle");
        combo.Items.Cast<object>().ShouldBe(
            new object[] { "Controls/TreeViewToggle", ComboBoxDisplayLogic.NullSentinel, "Controls/MyToggle" }, ignoreOrder: true);
        grid.Select(grid.Project.Project.Components.Single());
        grid.Select(behavior);
        behavior.DefaultImplementation.ShouldBe("Controls/TreeViewToggle");
        File.ReadAllText(behaviorFile).ShouldBe(savedBefore);

        Pick(grid, "Controls/MyToggle");
        behavior.DefaultImplementation.ShouldBe("Controls/MyToggle");
        File.ReadAllText(behaviorFile).ShouldContain("Controls/MyToggle");
        AsyncWorkWait.Until(() => !errors.Errors.Any(error => error.Code == "GUM0054"), TimeSpan.FromSeconds(10),
            "the GUM0054 row to clear", () => global::Avalonia.Threading.Dispatcher.UIThread.RunJobs(), grid.Project.Dialogs.Messages);

        TestAppBuilder.Services.GetRequiredService<IUndoManager>().PerformUndo();
        behavior.DefaultImplementation.ShouldBe("Controls/TreeViewToggle");
        AsyncWorkWait.Until(() => errors.Errors.Any(error => error.Code == "GUM0054"), TimeSpan.FromSeconds(10),
            "the GUM0054 row to come back", () => global::Avalonia.Threading.Dispatcher.UIThread.RunJobs(), grid.Project.Dialogs.Messages);
    }

    // The behavior rows sit in the tab's behavior grid, not the one VariableGridHarness.Combo reads.
    private static ComboBox DefaultImplementationCombo(VariableGridHarness grid) =>
        grid.View.GetVisualDescendants().OfType<ComboBoxDisplay>()
            .Single(display => display.InstanceMember?.Name == nameof(BehaviorSave.DefaultImplementation))
            .ComboBox;

    private static void Pick(VariableGridHarness grid, string item)
    {
        DefaultImplementationCombo(grid).SelectedItem = item;
        grid.Settle();
    }
}
