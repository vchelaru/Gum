using System.Linq;
using Gum.PropertyGridHelpers;
using WpfDataUi.DataTypes;

namespace Gum.Plugins.InternalPlugins.VariableGrid;

/// <summary>
/// The tooltip of a Variables row's set-value marker: the state that holds the value, worded like the
/// rows' "Set in Default state" detail line.
/// </summary>
public static class SetMarkerToolTip
{
    /// <summary>The tooltip for <paramref name="member"/>'s marker, or null when the row shows no marker.</summary>
    public static string? For(InstanceMember? member)
    {
        if (member == null || member.IsDefault)
        {
            return null;
        }
        string? stateName = StateNameOf(member);
        return stateName == null ? null : "Set in " + stateName + " state";
    }

    private static string? StateNameOf(InstanceMember member) => member switch
    {
        StateReferencingInstanceMember row => row.StateSave?.Name,
        CompositeInstanceMember composite => composite.ChannelMembers.Select(StateNameOf).FirstOrDefault(name => name != null),
        MultiSelectInstanceMember multi => multi.InstanceMembers.Select(StateNameOf).FirstOrDefault(name => name != null),
        _ => null,
    };
}
