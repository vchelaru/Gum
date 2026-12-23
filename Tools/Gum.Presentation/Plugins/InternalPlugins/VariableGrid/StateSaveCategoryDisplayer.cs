using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Logic;
using Gum.PropertyGridHelpers;
using System.Collections.Generic;
using System.Linq;

namespace Gum.Plugins.InternalPlugins.VariableGrid;

/// <summary>
/// Builds the rows shown when a state category is selected: one remove-button row per variable or
/// variable list set by any state in the category, with channels the Variables tab shows as one row
/// (Red/Green/Blue as a color) combined the same way. Also builds the (always-empty, see
/// <see cref="GetCategoriesFor"/>) per-category behavior properties header.
/// </summary>
public class StateSaveCategoryDisplayer
{
    private readonly IVariableInCategoryPropagationLogic _variableInCategoryPropagationLogic;
    private readonly ICompositeMemberRegistry _compositeMemberRegistry;
    private readonly ObjectFinder _objectFinder;

    public StateSaveCategoryDisplayer(IVariableInCategoryPropagationLogic variableInCategoryPropagationLogic,
        ICompositeMemberRegistry compositeMemberRegistry,
        ObjectFinder objectFinder)
    {
        _variableInCategoryPropagationLogic = variableInCategoryPropagationLogic;
        _compositeMemberRegistry = compositeMemberRegistry;
        _objectFinder = objectFinder;
    }

    /// <summary>
    /// Builds the "common members" category for <paramref name="stateCategory"/> - one
    /// <see cref="VariableDisplayerKind.RemoveButton"/> row per variable/variable-list set by any
    /// state in the category - or null when the category has none. A complete set of composite
    /// channels on one instance (or the element itself) becomes a single row named like the
    /// Variables tab's composite row, whose remove button removes every channel; an incomplete set
    /// shows each channel that is set.
    /// </summary>
    public SyntheticCategoryDescriptor? BuildCommonMembersCategory(ElementSave element, InstanceSave? instance, StateSaveCategory stateCategory)
    {
        List<string> variableNames = new List<string>();
        List<string> variableListNames = new List<string>();

        // Any state may set a variable the others do not (hand- or tool-authored files), so list the
        // union, each name once.
        foreach (var state in stateCategory.States)
        {
            foreach (var variable in state.Variables)
            {
                bool canAdd = variable.ExcludeFromInstances == false || instance == null;

                if (canAdd && !variableNames.Contains(variable.Name))
                {
                    variableNames.Add(variable.Name);
                }
            }

            foreach (var variableList in state.VariableLists)
            {
                if (!variableListNames.Contains(variableList.Name))
                {
                    variableListNames.Add(variableList.Name);
                }
            }
        }

        List<(string Name, IReadOnlyList<string> RemovedNames)> rows = GroupComposites(element, variableNames);
        foreach (string variableListName in variableListNames)
        {
            if (!rows.Any(row => row.Name == variableListName))
            {
                rows.Add((variableListName, new[] { variableListName }));
            }
        }

        if (!rows.Any())
        {
            return null;
        }

        // One order for variables and variable lists across all states, so
        // Background.VariableReferences sits with the other Background.* rows. Same comparison a
        // save uses for StateSave.Variables.
        rows.Sort((first, second) => GumProjectSave.CompareNames(first.Name, second.Name));

        var descriptor = new SyntheticCategoryDescriptor($"{stateCategory.Name} Variables");

        foreach ((string name, IReadOnlyList<string> removedNames) in rows)
        {
            // An exposed variable is the element's own, which a locked instance leaves editable.
            bool isLocked = VariableSave.GetSourceObject(name) is { } instanceName && element.GetInstance(instanceName)?.Locked == true
                && !removedNames.All(removed => ExposedVariableLookup.GetExposures(element).Any(exposed => exposed.Name == removed));
            descriptor.Members.Add(new SyntheticVariableRow
            {
                Name = name,
                ValueType = typeof(string),
                Get = () => name,
                Set = isLocked ? null : _ => AskRemove(name, removedNames, stateCategory),
                IsReadOnly = isLocked,
                PreferredDisplayerKindOverride = VariableDisplayerKind.RemoveButton
            });
        }

        return descriptor;
    }

    private void AskRemove(string rowName, IReadOnlyList<string> removedNames, StateSaveCategory stateCategory)
    {
        if (removedNames.Count == 1)
        {
            _variableInCategoryPropagationLogic.AskRemoveVariableFromAllStatesInCategory(removedNames[0], stateCategory);
        }
        else
        {
            _variableInCategoryPropagationLogic.AskRemoveVariablesFromAllStatesInCategory(rowName, removedNames, stateCategory);
        }
    }

    // Groups by owner (the instance before the dot, or the element itself) so channels of different
    // instances never combine, then by root variable, the way the Variables tab groups its rows.
    private List<(string Name, IReadOnlyList<string> RemovedNames)> GroupComposites(ElementSave element, List<string> variableNames)
    {
        List<(string Name, IReadOnlyList<string> RemovedNames)> rows = new();
        HashSet<string> combined = new HashSet<string>();

        foreach (IGrouping<string, string> owner in variableNames.GroupBy(GetOwnerPrefix))
        {
            Dictionary<string, string> namesByRootName = new Dictionary<string, string>();
            foreach (string variableName in owner)
            {
                string rootName = _objectFinder.GetRootVariable(variableName, element)?.Name
                    ?? variableName.Substring(owner.Key.Length);
                namesByRootName.TryAdd(rootName, variableName);
            }

            foreach (CompositeMemberDescriptor compositeDescriptor in _compositeMemberRegistry.Descriptors)
            {
                Dictionary<string, string> available = namesByRootName
                    .Where(pair => !combined.Contains(pair.Value))
                    .ToDictionary(pair => pair.Key, pair => pair.Value);

                foreach (CompositeChannelGroup<string> group in compositeDescriptor.GroupChannels(available))
                {
                    rows.Add((owner.Key + group.CompositeName, group.Members));
                    combined.UnionWith(group.Members);
                }
            }
        }

        rows.AddRange(variableNames
            .Where(name => !combined.Contains(name))
            .Select(name => (name, (IReadOnlyList<string>)new[] { name })));
        return rows;
    }

    private static string GetOwnerPrefix(string variableName)
    {
        int dot = variableName.IndexOf('.');
        return dot < 0 ? "" : variableName.Substring(0, dot + 1);
    }

    /// <summary>
    /// Preserved as-ported from the original WPF-typed class: always returns a single, permanently
    /// empty "{category.Name} Properties" category - no member is ever added to it. Left unchanged
    /// (behavior-preserving relocation); flagged as likely-dead functionality in the accompanying PR.
    /// </summary>
    public static List<SyntheticCategoryDescriptor> GetCategoriesFor(BehaviorSave behavior, StateSaveCategory category)
    {
        List<SyntheticCategoryDescriptor> categories = new List<SyntheticCategoryDescriptor>();
        categories.Add(new SyntheticCategoryDescriptor($"{category.Name} Properties"));

        return categories;
    }
}
