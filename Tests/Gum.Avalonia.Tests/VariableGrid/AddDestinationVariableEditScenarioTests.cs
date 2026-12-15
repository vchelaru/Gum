using Avalonia.Headless.XUnit;
using Gum.DataTypes;
using Gum.Logic;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>
/// Editing a value in the Variables tab does not name the selection as the add destination, so the
/// next paste or chip click still lands where the last add went.
/// </summary>
public class AddDestinationVariableEditScenarioTests
{
    [AvaloniaFact]
    public void EditingAValue_KeepsTheAddDestination()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave box = grid.Project.AddInstance(button, "Box", "Container");
        grid.Select(box);
        IAddDestinationTracker tracker = TestAppBuilder.Services.GetRequiredService<IAddDestinationTracker>();
        tracker.Anchor(button);

        grid.TypeAndEnter("X", "42");

        VariableGridHarness.StoredValue(button, "Box.X").ShouldBe(42f);
        tracker.Destination.ShouldBeSameAs(button);
        tracker.HasSelectionChangedSinceAnchor.ShouldBeFalse();
    }
}
