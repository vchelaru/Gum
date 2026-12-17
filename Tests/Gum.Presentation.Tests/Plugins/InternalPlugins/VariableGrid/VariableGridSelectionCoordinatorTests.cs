using Gum.DataTypes;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Shouldly;
using Xunit;

namespace Gum.Presentation.Tests.Plugins.InternalPlugins.VariableGrid;

public class VariableGridSelectionCoordinatorTests : BaseTestClass
{
    private readonly VariableGridSelectionCoordinator _coordinator = new();

    [Fact]
    public void ShouldRefreshOnInstanceSelected_consumes_pending_state_refresh()
    {
        var instance = new InstanceSave();
        _coordinator.OnStateRefreshed([instance]);

        _coordinator.ShouldRefreshOnInstanceSelected([instance]).ShouldBeFalse();
        // Second call: pending state refresh has been consumed, must refresh now.
        _coordinator.ShouldRefreshOnInstanceSelected([instance]).ShouldBeTrue();
    }

    [Fact]
    public void ShouldRefreshOnInstanceSelected_returns_false_when_state_cascade_was_for_same_instance()
    {
        var instance = new InstanceSave();
        _coordinator.OnStateRefreshed([instance]);

        _coordinator.ShouldRefreshOnInstanceSelected([instance]).ShouldBeFalse();
    }

    [Fact]
    public void ShouldRefreshOnInstanceSelected_returns_false_when_state_cascade_was_for_same_instances()
    {
        // Selecting several instances in another element force-selects its default state first;
        // that refresh already shows these instances, so the instance event must not refresh again.
        var a = new InstanceSave();
        var b = new InstanceSave();
        _coordinator.OnStateRefreshed([a, b]);

        _coordinator.ShouldRefreshOnInstanceSelected([a, b]).ShouldBeFalse();
    }

    [Fact]
    public void ShouldRefreshOnInstanceSelected_returns_true_when_an_instance_was_added_after_a_state_refresh()
    {
        var a = new InstanceSave();
        var b = new InstanceSave();
        _coordinator.OnStateRefreshed([a]);

        _coordinator.ShouldRefreshOnInstanceSelected([a, b]).ShouldBeTrue();
    }

    [Fact]
    public void ShouldRefreshOnInstanceSelected_returns_true_when_a_non_first_instance_was_removed_after_a_state_refresh()
    {
        var a = new InstanceSave();
        var b = new InstanceSave();
        _coordinator.OnStateRefreshed([a, b]);

        _coordinator.ShouldRefreshOnInstanceSelected([a]).ShouldBeTrue();
    }

    [Fact]
    public void ShouldRefreshOnInstanceSelected_returns_true_when_no_state_cascade()
    {
        var instance = new InstanceSave();

        _coordinator.ShouldRefreshOnInstanceSelected([instance]).ShouldBeTrue();
    }

    [Fact]
    public void ShouldRefreshOnInstanceSelected_returns_true_when_state_refresh_was_for_different_instance()
    {
        // Bug repro for issue #2615: user selects instance A, clicks a state in the
        // States pane, then selects instance B. The Variables pane must refresh for B.
        var instanceA = new InstanceSave();
        var instanceB = new InstanceSave();
        _coordinator.OnStateRefreshed([instanceA]);

        _coordinator.ShouldRefreshOnInstanceSelected([instanceB]).ShouldBeTrue();
    }

    [Fact]
    public void Reset_clears_pending_state_refresh()
    {
        var instance = new InstanceSave();
        _coordinator.OnStateRefreshed([instance]);

        _coordinator.Reset();

        _coordinator.ShouldRefreshOnInstanceSelected([instance]).ShouldBeTrue();
    }
}
