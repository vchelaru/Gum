using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;

namespace Gum.ProjectServices.Editing;

/// <summary>Where a child goes when it is put in an instance without naming a slot.</summary>
public class DefaultSlotRule
{
    /// <summary>The component's variable that names its Default Slot.</summary>
    public const string VariableName = "DefaultChildContainer";

    /// <summary>
    /// The value of a child's Parent variable for <paramref name="parent"/>: the parent's name, plus the Default Slot
    /// of its component (a ScrollViewer's clip panel) when it has one.
    /// </summary>
    /// <param name="state">The state to read the Default Slot in; null for the default state of the parent's element.</param>
    public string GetParentName(InstanceSave parent, StateSave? state = null)
    {
        string? defaultChild = ObjectFinder.Self.GetDefaultChildName(parent, state);
        return string.IsNullOrEmpty(defaultChild) ? parent.Name : $"{parent.Name}.{defaultChild}";
    }
}
