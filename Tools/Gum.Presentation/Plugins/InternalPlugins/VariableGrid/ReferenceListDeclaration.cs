using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Gum.Plugins.InternalPlugins.VariableGrid;

/// <summary>
/// One of the reference lists that set variables of a selected instance or element, and the state that holds it. An
/// instance can get lines from the element it is shown on (or a base of it) and from its own type: a state selected on
/// it, or the type's default state or a base's. The type's lines are evaluated in that type's scope (#9073).
/// </summary>
/// <param name="Element">The element whose state holds the list.</param>
/// <param name="State">The state holding the list.</param>
/// <param name="List">The list.</param>
/// <param name="IsInstanceType">True when <see cref="Element"/> is the instance's type or a base of it.</param>
public record ReferenceListDeclaration(ElementSave Element, StateSave State, VariableListSave List, bool IsInstanceType)
{
    /// <summary>
    /// The variables, by their name on the instance or element, that keep the value of a state applied after this list,
    /// so its lines do not set them.
    /// </summary>
    public IReadOnlyCollection<string> OverriddenNames { get; init; } = Array.Empty<string>();

    /// <summary>
    /// Every list that sets variables in <paramref name="state"/>, the one that wins first. The lists of different states
    /// and elements add up: no list hides another, an empty one included, as on the canvas and in a running game.
    /// </summary>
    /// <param name="state">The selected state.</param>
    /// <param name="instanceName">The selected instance, or null for the element itself.</param>
    /// <param name="instanceType">The type of that instance.</param>
    /// <param name="objectFinder">Finds base elements.</param>
    public static List<ReferenceListDeclaration> FindAll(StateSave state, string? instanceName, ElementSave? instanceType, IObjectFinder objectFinder)
    {
        List<ReferenceListDeclaration> found = new List<ReferenceListDeclaration>();
        if (state.ParentContainer is not { } owner)
        {
            return found;
        }

        string listName = instanceName == null ? "VariableReferences" : instanceName + ".VariableReferences";
        // What a category state sets and the lines below it (on the element, in the type) do not set again.
        HashSet<string> keptFromElement = new HashSet<string>();
        HashSet<string> keptFromType = new HashSet<string>();
        // The states selected on the instance and the values stored on it, nearest first, so far.
        HashSet<string> readSelectors = new HashSet<string>();
        HashSet<string> storedNearer = new HashSet<string>();

        AddLayer(state, owner, readsSelectors: true);
        if (state != owner.DefaultState && owner.DefaultState is { } defaultState)
        {
            FindNamesKeptByCategoryState(state, defaultState);
            // A state that Default selects does not lock the variables it sets in a category state, which can override them.
            AddLayer(defaultState, owner, readsSelectors: false);
        }
        foreach (ElementSave baseElement in objectFinder.GetBaseElements(owner))
        {
            if (baseElement.DefaultState is { } baseState)
            {
                AddLayer(baseState, baseElement, readsSelectors: true);
            }
        }
        if (instanceName != null && instanceType != null)
        {
            AddDefaultStates(instanceType);
        }
        return found;

        void AddLayer(StateSave layer, ElementSave element, bool readsSelectors)
        {
            Add(layer, element, listName, isInstanceType: false, keptFromElement);
            if (instanceName == null || instanceType == null)
            {
                return;
            }
            storedNearer.UnionWith(layer.Variables.Where(variable => variable.SetsValue && variable.SourceObject == instanceName)
                .Select(variable => variable.GetRootName()));
            // The last selector in a state is applied last. A selector hides the same one in the states below.
            foreach (VariableSave variable in Enumerable.Reverse(layer.Variables))
            {
                if (variable.SetsValue && variable.Value is string stateName && variable.SourceObject == instanceName &&
                    instanceType.GetStateSelectedBy(variable.GetRootName(), stateName) is { } selected &&
                    readSelectors.Add(variable.GetRootName()))
                {
                    if (readsSelectors)
                    {
                        Add(selected, selected.ParentContainer ?? instanceType, "VariableReferences", isInstanceType: true,
                            new HashSet<string>(storedNearer));
                    }
                    storedNearer.UnionWith(selected.Variables.Where(item => item.SetsValue).Select(item => item.Name));
                }
            }
        }

        void AddDefaultStates(ElementSave type)
        {
            foreach (ElementSave element in objectFinder.GetBaseElements(type).Prepend(type))
            {
                if (element.DefaultState is { } typeState)
                {
                    Add(typeState, element, "VariableReferences", isInstanceType: true, keptFromType);
                }
            }
        }

        void Add(StateSave declaring, ElementSave element, string name, bool isInstanceType, IReadOnlyCollection<string> overridden)
        {
            if (declaring.GetVariableListSave(name) is { ValueAsIList.Count: > 0 } list && !found.Any(item => item.List == list))
            {
                found.Add(new ReferenceListDeclaration(element, declaring, list, isInstanceType) { OverriddenNames = overridden });
            }
        }

        // A value the category state stores beats a line below it, unless the state also changes what the line reads: the
        // canvas and a running game then evaluate the line again.
        void FindNamesKeptByCategoryState(StateSave categoryState, StateSave defaultState)
        {
            HashSet<string> set = SelectedStateReferenceMerger.GetVariablesSetBy(categoryState, defaultState);
            HashSet<string> changed = new HashSet<string>(set);
            foreach (VariableSave variable in categoryState.Variables)
            {
                if (variable.SetsValue && variable.Value is string stateName && variable.SourceObject is { Length: > 0 } sourceObject &&
                    owner.GetInstance(sourceObject) is { } instance && objectFinder.GetElementSave(instance) is { } type &&
                    type.GetStateSelectedBy(variable.GetRootName(), stateName) is { } selected)
                {
                    changed.UnionWith(SelectedStateReferenceMerger.GetVariablesSetBy(selected).Select(name => sourceObject + "." + name));
                }
            }

            List<ReferenceRow> evaluatedAgain = new List<ReferenceRow>();
            VariableReferenceGraph.GetFor(owner).FindAffectedRows(changed, evaluatedAgain);
            keptFromElement = GetNamesInInstance(set.Except(evaluatedAgain.Select(row => row.WrittenName)));
            if (instanceName != null && instanceType != null)
            {
                VariableReferenceGraph.GetFor(instanceType).FindAffectedRows(GetNamesInInstance(changed), evaluatedAgain);
                keptFromType = GetNamesInInstance(set);
                keptFromType.ExceptWith(evaluatedAgain.Select(row => row.WrittenName));
            }
        }

        HashSet<string> GetNamesInInstance(IEnumerable<string> names) => instanceName == null ? names.ToHashSet()
            : names.Where(name => VariableSave.GetSourceObject(name) == instanceName).Select(VariableSave.GetRootName).ToHashSet();
    }

    /// <summary>
    /// The variables that reference lines set in <paramref name="state"/>, by their name on the instance or element, each
    /// with the line that wins.
    /// </summary>
    /// <param name="state">The selected state.</param>
    /// <param name="instanceName">The selected instance, or null for the element itself.</param>
    /// <param name="channelOwner">The type of that instance, or the element: what has the channels of a composite line.</param>
    /// <param name="objectFinder">Finds base elements.</param>
    public static Dictionary<string, ReferenceSetter> FindSetters(StateSave state, string? instanceName, ElementSave? channelOwner, IObjectFinder objectFinder)
    {
        Dictionary<string, ReferenceSetter> setters = new Dictionary<string, ReferenceSetter>();
        List<ReferenceListDeclaration> declarations = FindAll(state, instanceName, instanceName == null ? null : channelOwner, objectFinder);
        foreach (ReferenceListDeclaration declaration in declarations)
        {
            Dictionary<string, ReferenceSetter> inList = new Dictionary<string, ReferenceSetter>();
            foreach (string line in declaration.List.ValueAsIList.OfType<string>())
            {
                if (line.TrimStart().StartsWith("//"))
                {
                    continue;
                }
                foreach (string expanded in ElementSaveExtensions.ExpandCompositeReferenceLine(line, channelOwner, declaration.List.ValueAsIList))
                {
                    int equalsIndex = expanded.IndexOf('=');
                    if (equalsIndex > 0)
                    {
                        inList[expanded.Substring(0, equalsIndex).Trim()] = new ReferenceSetter(declaration, line, expanded);
                    }
                }
            }
            foreach ((string name, ReferenceSetter setter) in inList)
            {
                if (!declaration.OverriddenNames.Contains(name))
                {
                    setters.TryAdd(name, setter);
                }
            }
        }
        return setters;
    }

    /// <summary>The line that sets <paramref name="variableName"/> on the row of an instance or element, or null.</summary>
    public static ReferenceSetter? FindSetter(InstanceSave? instance, ElementSave owner, StateSave state, string variableName, IObjectFinder objectFinder) =>
        FindSetters(state, instance?.Name, instance == null ? owner : objectFinder.GetElementSave(instance), objectFinder)
            .GetValueOrDefault(variableName);
}

/// <summary>A reference line that sets a variable.</summary>
/// <param name="Declaration">Where the line is written.</param>
/// <param name="Line">The line as written.</param>
/// <param name="Expanded">The part of it that sets the variable, which differs for a composite such as <c>Color</c>.</param>
public record ReferenceSetter(ReferenceListDeclaration Declaration, string Line, string Expanded);
