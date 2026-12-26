using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Logic;
using Gum.Managers;
using Gum.Services;
using Gum.Wireframe;
using GumRuntime;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using ToolsUtilities;

namespace Gum.ProjectServices.Editing;

/// <summary>A copied state and its category, because two categories can have a state of the same name.</summary>
/// <param name="State">The state, with only the values of the copied instances.</param>
/// <param name="CategoryName">The state's category; null for an uncategorized state.</param>
public record CopiedState(StateSave State, string? CategoryName);

/// <summary>What <see cref="IInstanceCopyLogic.Capture"/> took. Everything but <see cref="Originals"/> is a copy.</summary>
public class CapturedInstances
{
    /// <summary>The captured instances and their children, in the element's order.</summary>
    public List<InstanceSave> Originals { get; init; } = new List<InstanceSave>();

    /// <summary>Copies of <see cref="Originals"/>.</summary>
    public List<InstanceSave> Instances { get; init; } = new List<InstanceSave>();

    /// <summary>The captured states, with only the values of <see cref="Instances"/>.</summary>
    public List<StateSave> States { get; init; } = new List<StateSave>();

    /// <summary>The category of the first of <see cref="States"/>. Another category can have a state of the same name.</summary>
    public string? FirstStateCategoryName { get; init; }

    /// <summary>The element's states that are not in <see cref="States"/>.</summary>
    public List<CopiedState> OtherStates { get; init; } = new List<CopiedState>();

    /// <summary>The Default states of the elements the source inherits from, the furthest first.</summary>
    public List<StateSave> BaseElementDefaultStates { get; init; } = new List<StateSave>();

    /// <summary>See <see cref="ElementSaveExtensions.GetItemNamesOwnedByReachableCategorizedStates"/>, read in the first state.</summary>
    public HashSet<string> NamesOwnedByReachableStates { get; init; } = new HashSet<string>(StringComparer.Ordinal);
}

/// <summary>What to paste, and where.</summary>
public class InstancePasteRequest
{
    /// <summary>The instances to add copies of. A child in the list stays with its parent when that is in it too.</summary>
    public required List<InstanceSave> Instances { get; init; }

    /// <summary>The states with the values of <see cref="Instances"/>.</summary>
    public required List<StateSave> States { get; init; }

    /// <summary>See <see cref="CapturedInstances.FirstStateCategoryName"/>.</summary>
    public string? FirstStateCategoryName { get; init; }

    /// <summary>
    /// See <see cref="CapturedInstances.OtherStates"/>. Only a paste into the source element takes their values, into the
    /// same states, and leaves out a state that is gone.
    /// </summary>
    public List<CopiedState> OtherStates { get; init; } = new List<CopiedState>();

    /// <summary>See <see cref="CapturedInstances.BaseElementDefaultStates"/>.</summary>
    public List<StateSave> BaseElementDefaultStates { get; init; } = new List<StateSave>();

    /// <summary>The names in <see cref="BaseElementDefaultStates"/> that are not pasted.</summary>
    public HashSet<string> NamesOwnedByReachableStates { get; init; } = new HashSet<string>();

    /// <summary>The element that gets the copies.</summary>
    public required ElementSave Target { get; init; }

    /// <summary>The instance or element the copies go in; null for the parent each source has.</summary>
    public object? Destination { get; init; }

    /// <summary>The Parent value for a <see cref="Destination"/> instance when it is not that instance's Default Slot.</summary>
    public string? DestinationPath { get; init; }

    /// <summary>
    /// Whether <see cref="Destination"/> was picked for this paste, which puts the copies behind its other children.
    /// Otherwise they go behind their sources.
    /// </summary>
    public bool IsDestinationNew { get; init; }

    /// <summary>The selection, which the copies go behind when it has the same parent.</summary>
    public List<InstanceSave> SelectedInstances { get; init; } = new List<InstanceSave>();

    /// <summary>The names for the copies, by source name. The other copies get their source's name, numbered when it is taken.</summary>
    public IReadOnlyDictionary<string, string> NewNames { get; init; } = new Dictionary<string, string>();

    /// <summary>Whether the project does not allow instances of an element; null when it allows all.</summary>
    public Func<ElementSave, bool>? IsTypeBlocked { get; init; }

    /// <summary>Whether the project does not allow a Parent on an instance; null when it allows all.</summary>
    public Func<InstanceSave, bool>? IsParentHidden { get; init; }

    /// <summary>
    /// Gets why an instance is left out, with its children, because its new parent's Contained Type refuses it. Called
    /// before anything changes.
    /// </summary>
    public Action<string>? InstanceRefused { get; init; }

    /// <summary>Gets a message when the source has uncategorized states whose values another element does not take.</summary>
    public Action<string>? StatesLeftOut { get; init; }

    /// <summary>Called for each copy once it has its values. All copies are in the target by then.</summary>
    public Action<InstanceSave>? InstanceAdded { get; init; }
}

/// <summary>What <see cref="IInstanceCopyLogic.Paste"/> did.</summary>
public class InstancePasteResult
{
    /// <summary>Why nothing was pasted; null when the paste was not refused as a whole.</summary>
    public string? WhyCannotPaste { get; init; }

    /// <summary>The copies, in the order of their sources.</summary>
    public List<InstanceSave> NewInstances { get; init; } = new List<InstanceSave>();

    /// <summary>Each copy's name by its source's name.</summary>
    public IReadOnlyDictionary<string, string> NewNames { get; init; } = new Dictionary<string, string>();
}

/// <summary>
/// Copies instances with their children, values and references, in one element or into another: the data change behind
/// the tool's Copy, Cut, Paste and Duplicate and <c>gumcli edit</c>'s <c>copyInstance</c>. The caller then re-applies the
/// reference lines <see cref="PastedReferenceFinder"/> returns.
/// </summary>
public interface IInstanceCopyLogic
{
    /// <summary>Takes copies of <paramref name="instances"/>, their children and their values.</summary>
    /// <param name="element">The element that has the instances, or null for a behavior's.</param>
    /// <param name="states">The selected state, then the Default state when a category's state is selected.</param>
    /// <param name="instances">The instances to copy.</param>
    /// <param name="canTakeChild">Which of their children come along; null for all.</param>
    CapturedInstances Capture(ElementSave? element, IReadOnlyList<StateSave> states, IReadOnlyList<InstanceSave> instances,
        Func<InstanceSave, bool>? canTakeChild = null);

    /// <summary>Adds copies of the captured instances to an element.</summary>
    InstancePasteResult Paste(InstancePasteRequest request);
}

/// <inheritdoc/>
public class InstanceCopyLogic : IInstanceCopyLogic
{
    private readonly ICircularReferenceManager _circularReferenceManager;
    private readonly DefaultSlotRule _defaultSlotRule;
    private readonly ContainedTypeRule _containedTypeRule;

    public InstanceCopyLogic(ICircularReferenceManager circularReferenceManager)
    {
        _circularReferenceManager = circularReferenceManager;
        _defaultSlotRule = new DefaultSlotRule();
        _containedTypeRule = new ContainedTypeRule();
    }

    #region Capture

    /// <inheritdoc/>
    public CapturedInstances Capture(ElementSave? element, IReadOnlyList<StateSave> states, IReadOnlyList<InstanceSave> instances,
        Func<InstanceSave, bool>? canTakeChild = null)
    {
        // Paste filters the bases' states by the names a selected state owns, so the source's base-level values don't
        // become explicit overrides on the copy.
        List<ElementSave> baseElementsDerivedFirst = element != null ? ObjectFinder.Self.GetBaseElements(element) : new List<ElementSave>();
        HashSet<string> namesOwnedByReachableStates = new HashSet<string>(StringComparer.Ordinal);
        StateSave? firstState = states.FirstOrDefault();
        if (firstState != null)
        {
            foreach (InstanceSave instance in instances)
            {
                namesOwnedByReachableStates.UnionWith(firstState.GetItemNamesOwnedByReachableCategorizedStates(instance));
            }
        }

        // In the order they have in their container, so they are pasted in that order.
        List<InstanceSave> originals = instances.FirstOrDefault()?.ParentContainer is { } container
            ? container.GetInstancesAndChildrenOf(instances, includeInheritedParents: true, canTakeChild)
                .OrderBy(item => element?.Instances.IndexOf(item) ?? 0)
                .ToList()
            : instances.ToList();

        CapturedInstances captured = new CapturedInstances
        {
            Originals = originals,
            // A behavior's instances are not cloned.
            Instances = instances.FirstOrDefault()?.ParentContainer == null
                ? originals.ToList()
                : originals.Select(item => item.Clone()).ToList(),
            States = states.Select(item => item.Clone()).ToList(),
            FirstStateCategoryName = firstState == null
                ? null
                : element?.Categories.FirstOrDefault(item => item.States.Contains(firstState))?.Name,
            OtherStates = element == null
                ? new List<CopiedState>()
                : element.States.Select(item => (State: item, CategoryName: (string?)null))
                    .Concat(element.Categories.SelectMany(category => category.States.Select(item => (State: item, CategoryName: (string?)category.Name))))
                    .Where(item => !states.Contains(item.State))
                    .Select(item => new CopiedState(item.State.Clone(), item.CategoryName)).ToList(),
            BaseElementDefaultStates = Enumerable.Reverse(baseElementsDerivedFirst)
                .Select(item => item.GetDefaultStateOrThrow().Clone()).ToList(),
            NamesOwnedByReachableStates = namesOwnedByReachableStates,
        };

        // Clear out any variables that don't pertain to the captured instances:
        foreach (StateSave state in captured.States.Concat(captured.OtherStates.Select(item => item.State)))
        {
            state.Variables.RemoveAll(variable => !captured.Instances.Any(item => item.Name == variable.SourceObject));
            state.VariableLists.RemoveAll(list => !captured.Instances.Any(item => item.Name == list.SourceObject));
        }
        return captured;
    }

    #endregion

    #region Paste

    /// <inheritdoc/>
    public InstancePasteResult Paste(InstancePasteRequest request)
    {
        if (GetWhyCannotPaste(request) is { } whyNot)
        {
            return new InstancePasteResult { WhyCannotPaste = whyNot };
        }

        Dictionary<string, string> copiedParentMap = GetCopiedParentMap(request.States);
        List<InstanceSave> instancesToCopy = RemoveRefusedByContainedType(request, copiedParentMap);
        if (instancesToCopy.Count == 0)
        {
            return new InstancePasteResult();
        }

        Dictionary<string, string> newNames = new Dictionary<string, string>();
        Dictionary<InstanceSave, PasteParent> parents = new Dictionary<InstanceSave, PasteParent>();
        List<InstanceSave> newInstances = AddInstances(request, instancesToCopy, copiedParentMap, newNames, parents);

        foreach (InstanceSave sourceInstance in instancesToCopy)
        {
            InstanceSave newInstance = newInstances.First(item => item.Name == newNames[sourceInstance.Name]);
            PasteBaseElementValues(request, sourceInstance, newInstance, newNames);
            PasteValues(request, sourceInstance, newInstance, parents[newInstance], copiedParentMap, newNames);
            request.InstanceAdded?.Invoke(newInstance);
        }

        return new InstancePasteResult { NewInstances = newInstances, NewNames = newNames };
    }

    private string? GetWhyCannotPaste(InstancePasteRequest request)
    {
        ElementSave target = request.Target;
        if (target is StandardElementSave)
        {
            return $"Cannot create an instance in \"{target}\" because it is a standard element";
        }
        // An instance of the target (or of anything containing it) would make the element contain itself.
        if (request.Instances.FirstOrDefault(instance =>
            !_circularReferenceManager.CanTypeBeAddedToElement(target, instance.BaseType)) is { } circular)
        {
            return $"Cannot paste \"{circular.Name}\" ({circular.BaseType}) into \"{target.Name}\" because it would create a circular reference";
        }
        if (request.Instances.FirstOrDefault(instance => ObjectFinder.Self.GetElementSave(instance) is { } type &&
            request.IsTypeBlocked?.Invoke(type) == true) is { } blocked)
        {
            return $"The project does not support {blocked.BaseType} objects, so \"{blocked.Name}\" cannot be pasted";
        }
        return null;
    }

    // The source of truth for the sources' parents: after a cut their element no longer has them.
    private static Dictionary<string, string> GetCopiedParentMap(List<StateSave> copiedStates)
    {
        Dictionary<string, string> copiedParentMap = new Dictionary<string, string>();
        foreach (VariableSave variable in copiedStates.SelectMany(state => state.Variables))
        {
            // A Parent variable is always on an instance, so it has a source object.
            if (variable.GetRootName() == "Parent" && variable.Value is string parentValue && variable.SourceObject is { } sourceObject)
            {
                copiedParentMap[sourceObject] = parentValue;
            }
        }
        return copiedParentMap;
    }

    private List<InstanceSave> AddInstances(InstancePasteRequest request, List<InstanceSave> instancesToCopy,
        Dictionary<string, string> copiedParentMap, Dictionary<string, string> newNames, Dictionary<InstanceSave, PasteParent> parents)
    {
        ElementSave target = request.Target;
        List<InstanceSave> newInstances = new List<InstanceSave>();
        Dictionary<object, int> lastIndexByParent = new Dictionary<object, int>();
        foreach (InstanceSave sourceInstance in instancesToCopy)
        {
            // This could be an instance in a behavior, so we can't clone. The source may be defined in a base component; the
            // copy is not.
            InstanceSave newInstance = new InstanceSave
            {
                Name = GetNewName(request, sourceInstance.Name),
                BaseType = sourceInstance.BaseType,
                Locked = sourceInstance.Locked,
                DefinedByBase = false,
                ParentContainer = target,
            };
            newInstances.Add(newInstance);
            newNames[sourceInstance.Name] = newInstance.Name;

            PasteParent pasteParent = ChooseParent(sourceInstance, request, copiedParentMap, instancesToCopy);
            parents[newInstance] = pasteParent;

            if (!lastIndexByParent.TryGetValue(pasteParent.Parent, out int lastIndex))
            {
                lastIndex = GetIndexToPasteBehind(request, pasteParent.Parent, copiedParentMap, instancesToCopy);
            }
            if (lastIndex != -1)
            {
                target.Instances.Insert(lastIndex + 1, newInstance);
                lastIndexByParent[pasteParent.Parent] = lastIndex + 1;
            }
            else
            {
                target.Instances.Add(newInstance);
                lastIndexByParent[pasteParent.Parent] = target.Instances.Count - 1;
            }
        }
        return newInstances;
    }

    private static string GetNewName(InstancePasteRequest request, string sourceName)
    {
        if (request.NewNames.TryGetValue(sourceName, out string? requested))
        {
            return requested;
        }
        string name = request.Target.GetUniqueInstanceName(sourceName);
        // Another copy gets that name later.
        while (request.NewNames.Values.Contains(name))
        {
            name = request.Target.GetUniqueInstanceName(StringFunctions.IncrementNumberAtEnd(name));
        }
        return name;
    }

    // -1 when there is nothing to go behind.
    private static int GetIndexToPasteBehind(InstancePasteRequest request, object parent,
        Dictionary<string, string> copiedParentMap, List<InstanceSave> instancesToCopy)
    {
        ElementSave target = request.Target;
        int index = -1;
        if (parent is ElementSave parentElement)
        {
            // Since instances can change, we need to use name, but only consider same-named instances if they both came
            // from the same element. Otherwise the user could be copying an instance from one element to another, and
            // both elements could have instances named the same thing.
            index = instancesToCopy.Max(item => parent == item.ParentContainer ? GetIndexOfInstanceByName(parentElement, item) : -1);
        }

        IEnumerable<InstanceSave> siblings = parent is InstanceSave
            ? request.IsDestinationNew ? target.Instances : instancesToCopy.Concat(request.SelectedInstances)
            : request.SelectedInstances;
        foreach (InstanceSave item in siblings)
        {
            if (GetParentElementOrInstanceFor(item, copiedParentMap, instancesToCopy) == parent)
            {
                index = Math.Max(index, GetIndexOfInstanceByName(target, item));
            }
        }
        return index;
    }

    // The fallbacks for the values below, which overwrite any of these that the source sets itself.
    private static void PasteBaseElementValues(InstancePasteRequest request, InstanceSave sourceInstance, InstanceSave newInstance,
        Dictionary<string, string> newNames)
    {
        ElementSave target = request.Target;
        foreach (StateSave baseState in request.BaseElementDefaultStates)
        {
            // When pasting into the source element, it is the selected element.
            StateSave targetState = target != sourceInstance.ParentContainer
                ? target.GetDefaultStateOrThrow()
                : target.AllStates.FirstOrDefault(item => item.Name == baseState.Name) ?? target.GetDefaultStateOrThrow();

            PasteVariables(baseState.Variables.Where(item => !request.NamesOwnedByReachableStates.Contains(item.Name)),
                sourceInstance, newInstance, targetState);

            foreach (VariableListSave sourceList in Enumerable.Reverse(baseState.VariableLists).Where(item => item.SourceObject == sourceInstance.Name))
            {
                VariableListSave copiedList = sourceList.Clone();
                // A line for a variable that a state selected on the source sets would beat that state in the copy.
                if (request.NamesOwnedByReachableStates.Contains(sourceList.Name))
                {
                    RemoveLinesSetting(copiedList, baseState, request.NamesOwnedByReachableStates);
                }
                PasteList(copiedList, newInstance, targetState, newNames);
            }
        }
    }

    private void PasteValues(InstancePasteRequest request, InstanceSave sourceInstance, InstanceSave newInstance, PasteParent parent,
        Dictionary<string, string> copiedParentMap, Dictionary<string, string> newNames)
    {
        ElementSave target = request.Target;
        ElementSave? sourceElement = sourceInstance.ParentContainer;
        foreach (StateSave state in request.States)
        {
            StateSave targetState;
            if (target != sourceElement)
            {
                // A category state of the source has no counterpart in the target, so its
                // values must not become the target's defaults.
                if (sourceElement != null && state.Name != sourceElement.GetDefaultStateOrThrow().Name)
                {
                    continue;
                }

                if (sourceElement != null && sourceElement.States.Count != 1)
                {
                    request.StatesLeftOut?.Invoke("Only the default state variables will be copied since the source and target elements differ.");
                }

                targetState = target.GetDefaultStateOrThrow();
            }
            else
            {
                // When pasting into the source element, it is the selected element.
                string? categoryName = state == request.States.FirstOrDefault() ? request.FirstStateCategoryName : null;
                targetState = target.Categories.FirstOrDefault(item => categoryName != null && item.Name == categoryName)?
                        .States.FirstOrDefault(item => item.Name == state.Name) ??
                    target.AllStates.FirstOrDefault(item => item.Name == state.Name) ??
                    target.GetDefaultStateOrThrow();
            }

            PasteStateValues(state, sourceInstance, newInstance, targetState, newNames);

            string? newParentName = null;
            if (parent.Parent is InstanceSave parentInstance)
            {
                newParentName = GetParentName(request, sourceInstance, parentInstance, parent.IsOriginal, copiedParentMap);
                // Only a child that stays with its copied parent goes in the copy; a parent the user picked is
                // the picked instance itself, even when it is copied too.
                if (parent.IsCopied)
                {
                    newParentName = newNames[parentInstance.Name] + newParentName.Substring(parentInstance.Name.Length);
                }
            }
            if (!string.IsNullOrEmpty(newParentName) && request.IsParentHidden?.Invoke(newInstance) != true)
            {
                // Parent can only be set in the default state, whichever state these values came from.
                target.GetDefaultStateOrThrow().SetValue($"{newInstance.Name}.Parent", newParentName, "string");
            }
        }

        if (target == sourceElement)
        {
            foreach (CopiedState other in request.OtherStates)
            {
                List<StateSave>? states = other.CategoryName == null
                    ? target.States
                    : target.Categories.FirstOrDefault(item => item.Name == other.CategoryName)?.States;
                if (states?.FirstOrDefault(item => item.Name == other.State.Name) is { } otherTargetState)
                {
                    PasteStateValues(other.State, sourceInstance, newInstance, otherTargetState, newNames);
                }
            }
        }
    }

    private static void PasteStateValues(StateSave state, InstanceSave sourceInstance, InstanceSave newInstance, StateSave targetState,
        Dictionary<string, string> newNames)
    {
        PasteVariables(state.Variables, sourceInstance, newInstance, targetState);
        foreach (VariableListSave sourceList in Enumerable.Reverse(state.VariableLists).Where(item => item.SourceObject == sourceInstance.Name))
        {
            PasteList(sourceList.Clone(), newInstance, targetState, newNames);
        }
    }

    private static void PasteVariables(IEnumerable<VariableSave> variables, InstanceSave sourceInstance, InstanceSave newInstance,
        StateSave targetState)
    {
        // Parent is set separately, from the parent chosen for the copy.
        foreach (VariableSave variable in variables
            .Where(item => item.SourceObject == sourceInstance.Name && item.GetRootName() != "Parent").Reverse().ToList())
        {
            VariableSave copied = variable.Clone();
            copied.Name = newInstance.Name + "." + copied.GetRootName();
            // Two variables cannot be exposed under one name.
            copied.ExposedAsName = null;
            targetState.Variables.RemoveAll(item => item.Name == copied.Name);
            targetState.Variables.Add(copied);
        }
    }

    private static void PasteList(VariableListSave copiedList, InstanceSave newInstance, StateSave targetState, Dictionary<string, string> newNames)
    {
        copiedList.Name = newInstance.Name + "." + copiedList.GetRootName();
        RemapPastedReferenceLines(copiedList, newNames);
        AddPastedList(copiedList, targetState);
    }

    /// <param name="Parent">The element or instance the copy goes in.</param>
    /// <param name="IsCopied">Whether the parent is copied too, so the copy goes in the parent's copy.</param>
    /// <param name="IsOriginal">Whether it is the parent the source has, not one the user picked.</param>
    private readonly record struct PasteParent(object Parent, bool IsCopied, bool IsOriginal);

    private static PasteParent ChooseParent(InstanceSave sourceInstance, InstancePasteRequest request,
        Dictionary<string, string> copiedParentMap, List<InstanceSave> instancesToCopy)
    {
        object? originalParent = GetParentElementOrInstanceFor(sourceInstance, copiedParentMap, instancesToCopy);
        // A child copied with its parent stays with it.
        if (originalParent is InstanceSave originalInstance && instancesToCopy.Any(item => item.Name == originalInstance.Name))
        {
            return new PasteParent(originalInstance, IsCopied: true, IsOriginal: true);
        }

        ElementSave targetElement = request.Target;
        object parent = request.Destination ?? originalParent ?? targetElement;
        // A parent must be the target element or live in it (moving an instance into its
        // base element keeps the derived element's selection, for example).
        bool isOutsideTarget = parent switch
        {
            InstanceSave parentInstance => parentInstance.ParentContainer != targetElement,
            ElementSave parentElement => parentElement != targetElement,
            _ => false,
        };
        return new PasteParent(isOutsideTarget ? targetElement : parent, IsCopied: false, IsOriginal: request.Destination == null);
    }

    // A path the user picked wins. Otherwise the copy keeps the slot its source is in
    // ("ComboBoxInstance.InnerPanelInstance"), and in a parent the user picked, a source that is in no slot goes in the
    // Default Slot.
    private string GetParentName(InstancePasteRequest request, InstanceSave sourceInstance, InstanceSave parent, bool isOriginalParent,
        Dictionary<string, string> copiedParentMap)
    {
        if (!isOriginalParent && request.DestinationPath != null)
        {
            return request.DestinationPath;
        }
        return GetOriginalParentPath(sourceInstance, copiedParentMap) is { } originalPath &&
            (originalPath.StartsWith(parent.Name + ".", StringComparison.Ordinal) || (isOriginalParent && originalPath == parent.Name))
                ? originalPath
                : _defaultSlotRule.GetParentName(parent);
    }

    /// <summary>
    /// The instances without those the Contained Type of their new parent refuses and without the children of those.
    /// <see cref="InstancePasteRequest.InstanceRefused"/> gets the reason.
    /// </summary>
    private List<InstanceSave> RemoveRefusedByContainedType(InstancePasteRequest request, Dictionary<string, string> copiedParentMap)
    {
        List<InstanceSave> instancesToCopy = request.Instances;
        ElementSave targetElement = request.Target;
        List<InstanceSave> kept = new List<InstanceSave>();
        Dictionary<string, string> copiedParents = new Dictionary<string, string>();
        foreach (InstanceSave instance in instancesToCopy)
        {
            PasteParent parent = ChooseParent(instance, request, copiedParentMap, instancesToCopy);
            // A child that stays with its copied parent is where it already was, which a drag does not check either.
            if (parent.IsCopied)
            {
                copiedParents[instance.Name] = ((InstanceSave)parent.Parent).Name;
            }
            else if (parent.Parent is InstanceSave parentInstance && request.IsParentHidden?.Invoke(instance) != true &&
                // Parent is written in the default state, so the restriction is read there too.
                _containedTypeRule.GetWhyCannotContain(targetElement, targetElement.GetDefaultStateOrThrow(),
                    GetParentName(request, instance, parentInstance, parent.IsOriginal, copiedParentMap), instance.Name, instance.BaseType) is { } whyNot)
            {
                request.InstanceRefused?.Invoke(whyNot);
                continue;
            }
            kept.Add(instance);
        }

        // A child can come before its parent, so this repeats until every level is out.
        int countBefore;
        do
        {
            countBefore = kept.Count;
            HashSet<string> keptNames = kept.Select(item => item.Name).ToHashSet();
            kept.RemoveAll(item => copiedParents.TryGetValue(item.Name, out string? parentName) && !keptNames.Contains(parentName));
        } while (kept.Count != countBefore);
        return kept;
    }

    // The copy does not inherit from the source's bases, so it keeps their reference lines next to the nearer ones, except
    // for a variable that a nearer line sets. Any other list replaces the one from a base.
    private static void AddPastedList(VariableListSave list, StateSave targetState)
    {
        VariableListSave? fromBase = targetState.VariableLists.FirstOrDefault(item => item.Name == list.Name);
        if (fromBase != null)
        {
            targetState.VariableLists.Remove(fromBase);
            if (list is VariableListSave<string> lines && fromBase is VariableListSave<string> baseLines && list.GetRootName() == "VariableReferences")
            {
                RemoveLinesSetting(baseLines, targetState, SelectedStateReferenceMerger.GetVariablesWrittenBy(list, targetState));
                lines.Value.InsertRange(0, baseLines.Value);
            }
        }
        targetState.VariableLists.Add(list);
    }

    // Leaves the list as written when no line sets one of the variables.
    private static void RemoveLinesSetting(VariableListSave list, StateSave state, ICollection<string> names)
    {
        if (list is not VariableListSave<string> lines ||
            !SelectedStateReferenceMerger.GetVariablesWrittenBy(list, state).Any(names.Contains))
        {
            return;
        }
        StateSave holder = new StateSave { ParentContainer = state.ParentContainer };
        holder.VariableLists.Add(list);
        SelectedStateReferenceMerger.RemoveSettersOf(holder, names);
        if (holder.VariableLists.Count == 0)
        {
            lines.Value.Clear();
        }
    }

    // A pasted reference to a sibling that was pasted with it points at that sibling's copy, which
    // may have been renamed to stay unique ("Width = Background.Width" -> "Width = Background1.Width").
    private static void RemapPastedReferenceLines(VariableListSave list, Dictionary<string, string> oldNewNameDictionary)
    {
        List<string> renamed = oldNewNameDictionary.Where(pair => pair.Key != pair.Value).Select(pair => pair.Key).ToList();
        if (list.GetRootName() != "VariableReferences" || list.ValueAsIList == null || renamed.Count == 0)
        {
            return;
        }

        // An instance name that starts a dotted path; "Components/Button.Background" names another element's instance.
        Regex instanceName = new Regex(@"(?<![\w./])(" + string.Join("|", renamed.Select(Regex.Escape)) + @")(?=\.)");
        IList lines = list.ValueAsIList;
        for (int i = 0; i < lines.Count; i++)
        {
            if (lines[i] is not string line || line.TrimStart().StartsWith("//"))
            {
                continue;
            }
            int equalsIndex = line.IndexOf('=');
            string rightSide = line.Substring(equalsIndex + 1);
            lines[i] = line.Substring(0, equalsIndex + 1) +
                instanceName.Replace(rightSide, match => oldNewNameDictionary[match.Value]);
        }
    }

    private static int GetIndexOfInstanceByName(ElementSave element, InstanceSave instance) =>
        element.Instances.FindIndex(item => item.Name == instance.Name);

    // The copied parent map comes first (source of truth for copied/cut instances). An instance that is not in it, because
    // it was not copied or its Parent is inherited, has the value its element shows.
    private static string? GetOriginalParentPath(InstanceSave instance, Dictionary<string, string> copiedParentMap) =>
        copiedParentMap.TryGetValue(instance.Name, out string? path)
            ? path
            : instance.ParentContainer?.GetDefaultStateOrThrow().GetValueRecursive($"{instance.Name}.Parent") as string;

    // Null for a behavior's instance, which has no element.
    private static object? GetParentElementOrInstanceFor(InstanceSave instance,
        Dictionary<string, string> copiedParentMap,
        List<InstanceSave> instancesToCopy)
    {
        var element = instance.ParentContainer;

        if(element == null)
        {
            return null;
        }

        string? parentName = GetOriginalParentPath(instance, copiedParentMap);

        if(string.IsNullOrEmpty(parentName))
        {
            return element;
        }

        // When the parent is a dotted path (e.g. "ComboBoxInstance.InnerPanelInstance"),
        // the root segment is the top-level instance name. The suffix is handled separately
        // when building the parent variable value during paste.
        var parentInstanceName = parentName.Contains(".")
            ? parentName.Substring(0, parentName.IndexOf('.'))
            : parentName;

        // Try element first (works for copy), then copied instances (needed for cut
        // where the parent was also removed from the element)
        return (object?)element.GetInstance(parentInstanceName)
            ?? instancesToCopy.FirstOrDefault(item => item.Name == parentInstanceName)
            ?? (object)element;
    }

    #endregion
}
