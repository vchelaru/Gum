using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;

namespace Gum.Plugins.InternalPlugins.VariableGrid;

/// <summary>
/// Coordinates the synchronous selection cascade between state and instance events
/// for the Variables grid. When a new instance is selected from the tree, the cascade
/// fires the state event first (forcing the default state) and then the instance event.
/// The state event has already done a full grid refresh, so the instance event can skip
/// its refresh, but only when the selected instances are the same ones the state refresh
/// showed. A standalone state-pane click followed later by a different instance selection
/// must still refresh (issue #2615), and so must a multi-selection change that keeps the
/// first instance (issue #9317).
/// </summary>
internal class VariableGridSelectionCoordinator
{
    private List<InstanceSave>? _instancesFromStateRefresh;

    public void OnStateRefreshed(IEnumerable<InstanceSave> selectedInstances)
    {
        _instancesFromStateRefresh = selectedInstances.ToList();
    }

    public bool ShouldRefreshOnInstanceSelected(IEnumerable<InstanceSave> selectedInstances)
    {
        var skip = _instancesFromStateRefresh != null && _instancesFromStateRefresh.SequenceEqual(selectedInstances);
        _instancesFromStateRefresh = null;
        return !skip;
    }

    public void Reset()
    {
        _instancesFromStateRefresh = null;
    }
}
