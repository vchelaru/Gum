using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using GumRuntime;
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
    /// Every list that sets variables in <paramref name="state"/>, the one that wins first. The lists of different states
    /// and elements add up; an own list hides no other.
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
        VariableListSave? ownList = state.GetVariableListSave(listName);
        bool isDefault = state == owner.DefaultState;
        // An empty list in a category state says that it does not have the lines of the states below it.
        bool readsStatesBelow = isDefault || ownList == null || ownList.ValueAsIList.Count > 0;

        AddLayer(state, owner, readsSelectors: true);
        if (readsStatesBelow)
        {
            if (!isDefault && owner.DefaultState is { } defaultState)
            {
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
        }
        if (instanceName != null && instanceType != null)
        {
            AddDefaultStates(instanceType);
        }
        return found;

        void AddLayer(StateSave layer, ElementSave element, bool readsSelectors)
        {
            Add(layer, element, listName, isInstanceType: false);
            if (!readsSelectors || instanceName == null || instanceType == null)
            {
                return;
            }
            foreach (VariableSave variable in layer.Variables)
            {
                if (variable.SetsValue && variable.Value is string stateName && variable.SourceObject == instanceName &&
                    instanceType.GetStateSelectedBy(variable.GetRootName(), stateName) is { } selected)
                {
                    Add(selected, selected.ParentContainer ?? instanceType, "VariableReferences", isInstanceType: true);
                }
            }
        }

        void AddDefaultStates(ElementSave type)
        {
            foreach (ElementSave element in objectFinder.GetBaseElements(type).Prepend(type))
            {
                if (element.DefaultState is { } typeState)
                {
                    Add(typeState, element, "VariableReferences", isInstanceType: true);
                }
            }
        }

        void Add(StateSave declaring, ElementSave element, string name, bool isInstanceType)
        {
            if (declaring.GetVariableListSave(name) is { ValueAsIList.Count: > 0 } list && !found.Any(item => item.List == list))
            {
                found.Add(new ReferenceListDeclaration(element, declaring, list, isInstanceType));
            }
        }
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
        bool hasOwnLines = declarations.Any(IsOwn);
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
                if (hasOwnLines && !IsOwn(declaration) && IsBeatenByOwnValue(declaration, name))
                {
                    continue;
                }
                setters.TryAdd(name, setter);
            }
        }
        return setters;

        bool IsOwn(ReferenceListDeclaration declaration) => declaration.State == state && !declaration.IsInstanceType;

        // A value the state stores beats the lines of the states below a category state, and of a state selected on the
        // instance. The live lines of a base's or the type's default state run again over a value in Default.
        bool IsBeatenByOwnValue(ReferenceListDeclaration declaration, string name)
        {
            bool isBelowCategoryState = !declaration.IsInstanceType && state != state.ParentContainer?.DefaultState;
            bool isSelectedOnInstance = declaration.IsInstanceType && declaration.State != declaration.Element.DefaultState;
            return (isBelowCategoryState || isSelectedOnInstance) &&
                state.GetVariableSave(instanceName == null ? name : instanceName + "." + name)?.SetsValue == true;
        }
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
