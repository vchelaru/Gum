using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;

namespace Gum.Logic;

// These reference-result data types (returned by IReferenceFinder) were relocated out of the
// tool assembly's Gum/Logic/RenameLogic.cs into the headless Gum.Presentation assembly
// (ADR-0005 Phase 3) so the IReferenceFinder port can live headless alongside the other
// relocated rename-change types (see RenameChangeTypes.cs). They are framework-neutral
// (GumDataTypes only). The namespace is intentionally kept as Gum.Logic so the many tool-side
// consumers compile unchanged.

#region ElementReferences Class

public class ElementReferences
{
    // Screens or components where BaseType == oldName
    public List<ElementSave> ElementsWithBaseTypeReference = new();
    // Instances in any element where BaseType == oldName
    public List<(ElementSave Container, InstanceSave Instance)> InstancesWithBaseTypeReference = new();
    // ContainedType variables whose value == oldName
    public List<(ElementSave Container, VariableSave Variable)> ContainedTypeVariableReferences = new();
    // Variables of type Component (in any state) whose value == oldName, such as a ListBox's FrameworkElementTemplate
    public List<(ElementSave Container, VariableSave Variable)> ComponentVariableReferences = new();
    // VariableReferences list entries whose right-hand side references oldName
    public List<VariableReferenceChange> VariableReferenceChanges = new();
    // Behaviors whose default implementation == oldName, in the behavior or in the project's override of it
    public List<(BehaviorSave Behavior, BehaviorReference? Reference)> BehaviorsWithDefaultImplementation = new();

    public string GetChangesDetails()
    {
        var details = string.Empty;

        if (ElementsWithBaseTypeReference.Count > 0)
        {
            if (!string.IsNullOrEmpty(details)) details += "\n\n";
            details += "The following elements will have their base type updated:";
            foreach (var element in ElementsWithBaseTypeReference)
            {
                details += $"\n• {element.Name}";
            }
        }

        if (InstancesWithBaseTypeReference.Count > 0)
        {
            if (!string.IsNullOrEmpty(details)) details += "\n\n";
            details += "The following instances will have their base type updated:";
            foreach (var (container, instance) in InstancesWithBaseTypeReference)
            {
                details += $"\n• {instance.Name} in {container.Name}";
            }
        }

        if (ContainedTypeVariableReferences.Count > 0)
        {
            if (!string.IsNullOrEmpty(details)) details += "\n\n";
            details += "The following ContainedType variables will be updated:";
            foreach (var (container, variable) in ContainedTypeVariableReferences)
            {
                details += $"\n• {variable.Name} in {container.Name}";
            }
        }

        details = AppendComponentVariables(details, "will be updated");
        details = AppendBehaviors(details, "The following behaviors will have their default implementation updated:");

        return VariableReferenceChange.AppendLines(details, VariableReferenceChanges, "The following variable references will be updated:");
    }

    private string AppendComponentVariables(string details, string outcome)
    {
        if (ComponentVariableReferences.Count == 0)
        {
            return details;
        }
        if (!string.IsNullOrEmpty(details)) details += "\n\n";
        details += $"The following component variables {outcome}:";
        foreach (var (container, variable) in ComponentVariableReferences)
        {
            details += $"\n• {variable.Name} in {container.Name}";
        }
        return details;
    }

    private string AppendBehaviors(string details, string heading)
    {
        if (BehaviorsWithDefaultImplementation.Count == 0)
        {
            return details;
        }
        if (!string.IsNullOrEmpty(details)) details += "\n\n";
        details += heading;
        foreach ((BehaviorSave behavior, _) in BehaviorsWithDefaultImplementation)
        {
            details += $"\n• {behavior.Name}";
        }
        return details;
    }

    /// <summary>The names of the elements and behaviors that use the element, in the order of the lists above; one can repeat.</summary>
    public IEnumerable<string> GetUserNames() =>
        ElementsWithBaseTypeReference
            .Concat(InstancesWithBaseTypeReference.Select(item => item.Container))
            .Concat(ContainedTypeVariableReferences.Select(item => item.Container))
            .Concat(ComponentVariableReferences.Select(item => item.Container))
            .Concat(VariableReferenceChanges.Select(item => item.Container))
            .Select(element => element.Name)
            .Concat(BehaviorsWithDefaultImplementation.Select(item => item.Behavior.Name));

    /// <summary>Drops the behaviors that go away in the same delete.</summary>
    public void ExcludeBehaviorsBeingDeleted(IEnumerable<BehaviorSave> deletedBehaviors)
    {
        HashSet<BehaviorSave> deletedSet = new HashSet<BehaviorSave>(deletedBehaviors);
        BehaviorsWithDefaultImplementation.RemoveAll(item => deletedSet.Contains(item.Behavior));
    }

    public void ExcludeContainersBeingDeleted(IEnumerable<ElementSave> deletedElements)
    {
        var deletedSet = new HashSet<ElementSave>(deletedElements);
        InstancesWithBaseTypeReference.RemoveAll(pair => deletedSet.Contains(pair.Container));
        ElementsWithBaseTypeReference.RemoveAll(e => deletedSet.Contains(e));
    }

    public string GetDeleteImpactDetails()
    {
        var details = string.Empty;

        if (ElementsWithBaseTypeReference.Count > 0)
        {
            if (!string.IsNullOrEmpty(details)) details += "\n\n";
            details += "The following elements inherit from this and will lose their base type:";
            foreach (var element in ElementsWithBaseTypeReference)
            {
                details += $"\n• {element.Name}";
            }
        }

        if (InstancesWithBaseTypeReference.Count > 0)
        {
            if (!string.IsNullOrEmpty(details)) details += "\n\n";
            details += "The following instances will lose their type and become invalid:";
            foreach (var (container, instance) in InstancesWithBaseTypeReference)
            {
                details += $"\n• {instance.Name} in {container.Name}";
            }
        }

        if (ContainedTypeVariableReferences.Count > 0)
        {
            if (!string.IsNullOrEmpty(details)) details += "\n\n";
            details += "The following ContainedType variables will become invalid:";
            foreach (var (container, variable) in ContainedTypeVariableReferences)
            {
                details += $"\n• {variable.Name} in {container.Name}";
            }
        }

        details = AppendComponentVariables(details, "will become invalid");
        details = AppendBehaviors(details, "The following behaviors will lose their default implementation:");

        return VariableReferenceChange.AppendLines(details, VariableReferenceChanges, "The following variable references will become invalid:");
    }
}

#endregion

#region InstanceReferences Class

/// <summary>
/// A variable in <paramref name="Container"/> whose name (or, when <paramref name="IsInValue"/>, whose Parent value)
/// is a dotted path that reaches an instance through other instances. <paramref name="SegmentIndex"/> is the
/// position of the instance's name in that path: 2 for Pic in Outer1.Inner.Pic.X.
/// </summary>
public sealed record InstancePathReference(ElementSave Container, StateSave State, VariableSave Variable, int SegmentIndex, bool IsInValue);

public class InstanceReferences
{
    // Variables across all states in the containing element that reference the instance by name
    public List<(ElementSave Container, VariableSave Variable)> VariablesToRename = new();
    // Events in the containing element whose source object matches the instance name
    public List<EventSave> EventsToRename = new();
    // Whether any DefaultChildContainer in the containing element equals the instance's old name
    public bool DefaultChildContainerWillChange;
    // Parent variables in other elements whose value names the instance through a chain of instances
    // (MyDialog.Body, Outer1.Inner.Pic), including instances of components that inherit the container
    public List<(ElementSave Container, VariableSave Variable)> ParentVariablesInOtherElements = new();
    // Variable names and Parent values in other elements that reach the instance through a chain of instances,
    // such as Outer1.Inner.Pic.X; each names the path segment that is the instance
    public List<InstancePathReference> PathReferences = new();
    // VariableReferences list entries that contain the instance name on the left or right side
    public List<VariableReferenceChange> VariableReferenceChanges = new();

    public string GetChangesDetails(bool includeVariablesWithinElement = true)
    {
        var details = string.Empty;

        if (includeVariablesWithinElement && VariablesToRename.Count > 0)
        {
            details += "The following variables will be renamed:";
            foreach (var (container, variable) in VariablesToRename)
            {
                details += $"\n• {variable.Name} in {container.Name}";
            }
        }

        bool hasNestedValues = false;
        foreach (InstancePathReference reference in PathReferences)
        {
            if (reference.IsInValue) continue;
            if (!hasNestedValues)
            {
                if (!string.IsNullOrEmpty(details)) details += "\n\n";
                details += "The following variables in other elements will be renamed:";
                hasNestedValues = true;
            }
            details += $"\n• {reference.Variable.Name} in {reference.Container.Name}";
        }

        if (EventsToRename.Count > 0)
        {
            if (!string.IsNullOrEmpty(details)) details += "\n\n";
            details += "The following events will be renamed:";
            foreach (var evt in EventsToRename)
            {
                details += $"\n• {evt.Name}";
            }
        }

        if (DefaultChildContainerWillChange)
        {
            if (!string.IsNullOrEmpty(details)) details += "\n\n";
            details += "The DefaultChildContainer reference will be updated.";
        }

        if (ParentVariablesInOtherElements.Count > 0)
        {
            if (!string.IsNullOrEmpty(details)) details += "\n\n";
            details += "The following Parent variables in other elements will be updated:";
            foreach (var (container, variable) in ParentVariablesInOtherElements)
            {
                details += $"\n• {variable.Name} ({variable.Value}) in {container.Name}";
            }
        }

        return VariableReferenceChange.AppendLines(details, VariableReferenceChanges, "The following variable references will be updated:");
    }

    /// <summary>
    /// Returns a description of the orphaned references that will remain invalid after
    /// this instance is deleted. Variables and events directly on the instance are
    /// auto-cleaned by the delete logic; this reports only the references that will not
    /// be automatically removed.
    /// </summary>
    public string GetDeleteImpactDetails()
    {
        var details = string.Empty;

        if (DefaultChildContainerWillChange)
        {
            details += "The DefaultChildContainer reference will become invalid.";
        }

        if (ParentVariablesInOtherElements.Count > 0)
        {
            if (!string.IsNullOrEmpty(details)) details += "\n\n";
            details += "The following Parent variables in other elements will become invalid:";
            foreach (var (container, variable) in ParentVariablesInOtherElements)
            {
                details += $"\n• {variable.Name} ({variable.Value}) in {container.Name}";
            }
        }

        return VariableReferenceChange.AppendLines(details, VariableReferenceChanges, "The following variable references will become invalid:");
    }
}

#endregion

#region StateReferences Class

public class StateReferences
{
    // Variables in referencing elements whose value == oldStateName and which need updating
    public List<(ElementSave Container, VariableSave Variable)> VariablesToUpdate = new();
    // Variables a line in VariableReferenceChanges set to the state's name, so they follow the line
    public List<(ElementSave Container, VariableSave Variable)> VariablesSetByLines = new();
    // VariableReferences lines naming the state in quotes, as in ModeState = "On"
    public List<VariableReferenceChange> VariableReferenceChanges = new();

    public string GetChangesDetails()
    {
        string details = VariablesToUpdate.Count == 0 ? string.Empty : "This will also update the following variables:";
        foreach (var (container, variable) in VariablesToUpdate)
        {
            details += $"\n• {variable.Name} in {container.Name}";
        }

        return VariableReferenceChange.AppendLines(details, VariableReferenceChanges, "The following variable references will be updated:");
    }

    /// <summary>
    /// Returns a description of which variables reference this state and will lose their value
    /// when it is deleted.
    /// </summary>
    public string GetDeleteImpactDetails()
    {
        string details = VariablesToUpdate.Count == 0 ? string.Empty : "The following variables reference this state and will be cleared:";
        foreach (var (container, variable) in VariablesToUpdate)
        {
            details += $"\n• {variable.Name} in {container.Name}";
        }

        return VariableReferenceChange.AppendLines(details, VariableReferenceChanges, "The following variable references will become invalid:");
    }
}

#endregion

#region BehaviorReferences Class

public class BehaviorReferences
{
    // ElementBehaviorReference entries in any screen or component that reference the old behavior name
    public List<(ElementSave Container, ElementBehaviorReference Reference)> ElementsWithBehaviorReference = new();

    public string GetChangesDetails()
    {
        if (ElementsWithBehaviorReference.Count == 0)
        {
            return string.Empty;
        }

        string details = "The following elements will have their behavior reference updated:";
        foreach (var (container, _) in ElementsWithBehaviorReference)
        {
            details += $"\n• {container.Name}";
        }
        return details;
    }

    /// <summary>
    /// Returns a description of which elements reference this behavior and will be
    /// affected by its deletion.
    /// </summary>
    public string GetDeleteImpactDetails()
    {
        if (ElementsWithBehaviorReference.Count == 0)
        {
            return string.Empty;
        }

        string details = "The following elements reference this behavior:";
        foreach (var (container, _) in ElementsWithBehaviorReference)
        {
            details += $"\n• {container.Name}";
        }
        return details;
    }
}

#endregion

#region CategoryReferences Class

public class CategoryReferences
{
    // Variables in referencing elements/components whose Type matches the old category name
    public List<VariableChange> VariableChanges = new();
    // Values of the category's state variable stored with another type, as a VariableReferences line stores them
    public List<VariableChange> VariablesOfOtherType = new();
    // VariableReferences lines naming the category's state variable, as in ModeState = "On"
    public List<VariableReferenceChange> VariableReferenceChanges = new();

    public string GetChangesDetails()
    {
        string details = VariableChanges.Count == 0 ? string.Empty : "The following variables will be affected:";
        foreach (var change in VariableChanges)
        {
            var containerDisplay = change.Container is ElementSave elementSave
                ? elementSave.Name
                : change.Container.ToString();
            details += $"\n• {change.Variable.Name} in {containerDisplay}";
        }
        return VariableReferenceChange.AppendLines(details, VariableReferenceChanges, "The following variable references will be updated:");
    }

    /// <summary>
    /// Returns a description of which variables use this category type and will be removed with it.
    /// </summary>
    public string GetDeleteImpactDetails()
    {
        string details = VariableChanges.Count == 0 ? string.Empty : "The following variables use this category type and will be removed:";
        foreach (var change in VariableChanges)
        {
            var containerDisplay = change.Container is ElementSave elementSave
                ? elementSave.Name
                : change.Container.ToString();
            details += $"\n• {change.Variable.Name} in {containerDisplay}";
            if (!string.IsNullOrEmpty(change.Variable.ExposedAsName))
            {
                details += $", exposed as \"{change.Variable.ExposedAsName}\"";
            }
        }
        return VariableReferenceChange.AppendLines(details, VariableReferenceChanges, "The following variable references will become invalid:");
    }
}

#endregion
