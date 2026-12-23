using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.StateAnimation.SaveClasses;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;

namespace Gum.Undo;

public class UndoComparison
{
    public List<VariableSave> ModifiedElementProperties = new List<VariableSave>();
    public List<VariableSave> ModifiedInstanceProperties = new List<VariableSave>();

    // Null means the comparison found nothing of that kind (or couldn't compare it).
    public List<StateSaveCategory>? AddedCategories;
    public List<StateSaveCategory>? RemovedCategories;
    public List<StateSaveCategory>? RecoloredCategories;

    public List<ElementBehaviorReference>? AddedBehaviors;
    public List<ElementBehaviorReference>? RemovedBehaviors;

    public List<InstanceSave>? AddedInstances;
    public List<InstanceSave>? RemovedInstances;
    
    public List<StateSave>? AddedStates;
    public List<StateSave>? RemovedStates;

    public List<StateSave> ModifiedStates = new List<StateSave>();
    public List<VariableSave>? ExposedVariables;
    public List<VariableSave>? UnexposedVariables;

    public List<string>? HiddenFromInstancesVariables;
    public List<string>? ShownOnInstancesVariables;

    public override string ToString()
    {
        string toReturn = "";
        const string newlinePrefix = "\n    ";

        if(ModifiedElementProperties?.Count > 0)
        {
            if (!string.IsNullOrEmpty(toReturn)) toReturn += newlinePrefix;
            toReturn += $"Modify element variables: {string.Join(", ", ModifiedElementProperties.Select(item => item.Name + "=" + item.Value?.ToString() ?? "<null>"))}";
        }

        if (AddedInstances?.Count > 0)
        {
            if (!string.IsNullOrEmpty(toReturn)) toReturn += newlinePrefix;
            toReturn += $"Add instances: {string.Join(", ", AddedInstances.Select(item => item.Name))}";
        }
        if (RemovedInstances?.Count > 0)
        {
            if (!string.IsNullOrEmpty(toReturn)) toReturn += newlinePrefix;
            toReturn += $"Remove instances: {string.Join(", ", RemovedInstances.Select(item => item.Name))}";
        }
        if(ModifiedInstanceProperties?.Count > 0)
        {
            if (!string.IsNullOrEmpty(toReturn)) toReturn += newlinePrefix;
            toReturn += $"Modify instance variables: {string.Join(", ", ModifiedInstanceProperties.Select(item => item.Name + "=" + item.Value?.ToString() ?? "<null>"))}";
        }

        if (AddedBehaviors?.Count > 0)
        {
            if (!string.IsNullOrEmpty(toReturn)) toReturn += newlinePrefix;
            toReturn += $"Add behaviors: {string.Join(", ", AddedBehaviors.Select(item => item.BehaviorName))}";
        }

        if (RemovedBehaviors?.Count > 0)
        {
            if (!string.IsNullOrEmpty(toReturn)) toReturn += newlinePrefix;
            toReturn += $"Remove behaviors: {string.Join(", ", RemovedBehaviors.Select(item => item.BehaviorName))}";
        }

        if (AddedCategories?.Count > 0)
        {
            if (!string.IsNullOrEmpty(toReturn)) toReturn += newlinePrefix;
            toReturn += $"Add categories: {string.Join(", ", AddedCategories.Select(item => item.Name))}";
        }
        if (RemovedCategories?.Count > 0)
        {
            if (!string.IsNullOrEmpty(toReturn)) toReturn += newlinePrefix;
            toReturn += $"Remove categories: {string.Join(", ", RemovedCategories.Select(item => item.Name))}";
        }
        if (RecoloredCategories?.Count > 0)
        {
            if (!string.IsNullOrEmpty(toReturn)) toReturn += newlinePrefix;
            toReturn += $"Change color of category: {string.Join(", ", RecoloredCategories.Select(item => item.Name))}";
        }

        if (AddedStates?.Count > 0)
        {
            if (!string.IsNullOrEmpty(toReturn)) toReturn += newlinePrefix;
            toReturn += $"Add states: {string.Join(", ", AddedStates.Select(item => item.Name))}";
        }
        if (RemovedStates?.Count > 0)
        {
            if (!string.IsNullOrEmpty(toReturn)) toReturn += newlinePrefix;
            toReturn += $"Remove states: {string.Join(", ", RemovedStates.Select(item => item.Name))}";
        }
        foreach(var modifiedState in ModifiedStates)
        {
            if (modifiedState.Variables?.Count > 0)
            {
                if (!string.IsNullOrEmpty(toReturn)) toReturn += newlinePrefix;
                toReturn += $"Variables in {modifiedState.Name}: {string.Join(", ", modifiedState.Variables.Select(item => item.Name + "=" + item.Value?.ToString() ?? "<null>"))}";
            }
            if(modifiedState.VariableLists?.Count > 0)
            {
                if (!string.IsNullOrEmpty(toReturn)) toReturn += newlinePrefix;
                toReturn += $"Variable lists in {modifiedState.Name}: {string.Join(", ", modifiedState.VariableLists.Select(item =>
                {
                    var rightSide = "<null>";
                    if(item.ValueAsIList != null)
                    {
                        rightSide = $"{item.ValueAsIList?.Count.ToString()} items";
                    }
                    return $"{item.Name} = {rightSide}";
                }))}";
            }

        }
        if (ExposedVariables?.Count > 0)
        {
            if (!string.IsNullOrEmpty(toReturn)) toReturn += newlinePrefix;
            toReturn += $"Exposed variables: {string.Join(", ", ExposedVariables.Select(item => item.Name))}";
        }
        if (UnexposedVariables?.Count > 0)
        {
            if (!string.IsNullOrEmpty(toReturn)) toReturn += newlinePrefix;
            toReturn += $"Un-exposed variables: {string.Join(", ", UnexposedVariables.Select(item => item.Name))}";
        }
        if (HiddenFromInstancesVariables?.Count > 0)
        {
            if (!string.IsNullOrEmpty(toReturn)) toReturn += newlinePrefix;
            toReturn += $"Hidden from instances: {string.Join(", ", HiddenFromInstancesVariables)}";
        }
        if (ShownOnInstancesVariables?.Count > 0)
        {
            if (!string.IsNullOrEmpty(toReturn)) toReturn += newlinePrefix;
            toReturn += $"Shown on instances: {string.Join(", ", ShownOnInstancesVariables)}";
        }

        return toReturn;
    }
}

public class UndoSnapshot
{
    public required ElementSave Element;

    /// <summary>
    /// Whether applying this snapshot sets the element's base type to <see cref="Element"/>'s, null
    /// included. A flag rather than the null-when-unchanged convention, because null is a real base type
    /// (none).
    /// </summary>
    public bool RestoresBaseType;

    public string? CategoryName;
    public string? StateName;

    /// <summary>
    /// On a redo snapshot, the state selected once the edit was done; null when the element was not selected.
    /// Used when nothing has <see cref="CategoryName"/> and <see cref="StateName"/> any more.
    /// </summary>
    public string? StateNameAfterEdit;

    /// <summary>The category of <see cref="StateNameAfterEdit"/>, or the category selected without a state.</summary>
    public string? CategoryNameAfterEdit;

    /// <summary>
    /// The element's animations captured alongside its element data, so an animation edit undoes
    /// atomically with the element edit it was made next to (#3406). Null means "no animation change
    /// in this snapshot" (the same null-when-unchanged convention used for <see cref="ElementSave.States"/>
    /// and <see cref="ElementSave.Instances"/>); an empty <see cref="ElementAnimationsSave"/> means
    /// "restore the element to having no animations".
    /// </summary>
    public ElementAnimationsSave? Animations;

    public override string ToString()
    {
        // It would be nice to know what differed on this undo, but the way Gum works, it just takes a snapshot
        // of the entire element. This is lazy and performance isn't great, but it's also really easy to code against
        // and handles undos accurately. In the future we may add more info here if we want deeper diagnostics.
        var toReturn = $"{Element.Name} in {StateName ?? "<default>"}";

        if(!string.IsNullOrEmpty(CategoryName) )
        {
            toReturn += $" ({CategoryName})";
        }

        return toReturn;
    }



    /// <summary>
    /// Creates an undo comparison object which includes information about what the undo will perform if applied.
    /// </summary>
    /// <param name="currentElement">The current state before the undo is applied. This could be a snapshot or it could be the actual element if
    /// there is only 1 undo.</param>
    /// <param name="snapshotToApply">The snapshot to apply.</param>
    public static UndoComparison CompareAgainst(ElementSave currentElement, ElementSave snapshotToApply) =>
        CompareAgainst(currentElement, snapshotToApply,
            comparesBaseType: currentElement.BaseType != null && snapshotToApply.BaseType != null);

    /// <param name="comparesBaseType">Whether a base type difference is reported, null (no base type)
    /// included; see <see cref="RestoresBaseType"/>.</param>
    internal static UndoComparison CompareAgainst(ElementSave currentElement, ElementSave snapshotToApply, bool comparesBaseType)
    {
        var toReturn = new UndoComparison();

        AddElementRename(currentElement, snapshotToApply, comparesBaseType, toReturn);

        AddInstanceModifiations(currentElement, snapshotToApply, toReturn);

        AddBehaviorModifications(currentElement, snapshotToApply, toReturn);

        AddHiddenVariableModifications(currentElement, snapshotToApply, toReturn);

        AddCategoryModifications(currentElement, snapshotToApply, toReturn);

        toReturn.ModifiedStates = new List<StateSave>();

        {
            var newState = snapshotToApply.DefaultState;
            var oldState = currentElement.DefaultState;
            AddVariableModifications(newState, oldState, toReturn);
        }


        // loop through each category, check for states that were added or removed:
        if (currentElement.Categories != null)
        {
            toReturn.AddedStates = new List<StateSave>();
            toReturn.RemovedStates = new List<StateSave>();

            foreach (var currentCategory in currentElement.Categories)
            {
                var categoryToApply = snapshotToApply.Categories?.FirstOrDefault(otherCategory => otherCategory.Name == currentCategory.Name);

                if (categoryToApply != null)
                {
                    AddStateModificationsInCategory(toReturn, currentCategory, categoryToApply);

                    foreach (var oldState in currentCategory.States)
                    {
                        var newState = categoryToApply.States.FirstOrDefault(otherState => otherState.Name == oldState.Name);
                        if (newState != null)
                        {
                            AddVariableModifications(newState, oldState, toReturn);
                        }
                    }
                }
            }
        }

        return toReturn;
    }

    private static void AddHiddenVariableModifications(ElementSave currentElement, ElementSave snapshotToApply, UndoComparison toReturn)
    {
        var current = currentElement.VariablesHiddenFromInstances;
        var snapshot = snapshotToApply.VariablesHiddenFromInstances;

        if (current == null || snapshot == null) return;

        var hidden = snapshot.Except(current).ToList();
        var shown = current.Except(snapshot).ToList();

        if (hidden.Count > 0) toReturn.HiddenFromInstancesVariables = hidden;
        if (shown.Count > 0) toReturn.ShownOnInstancesVariables = shown;
    }

    private static void AddBehaviorModifications(ElementSave currentElement, ElementSave snapshotToApply, UndoComparison toReturn)
    {
        var currentBehaviors = currentElement.Behaviors;
        var behaviorsToApply = snapshotToApply.Behaviors;

        toReturn.AddedBehaviors = null;
        toReturn.RemovedBehaviors = null;

        if (currentBehaviors != null && behaviorsToApply != null)
        {
            var currentBehaviorNames = currentBehaviors.Select(item => item.BehaviorName).ToArray();
            var toApplyBehaviorNames = behaviorsToApply.Select(item => item.BehaviorName).ToArray();

            toReturn.AddedBehaviors = behaviorsToApply.Where(item => !currentBehaviorNames.Contains(item.BehaviorName)).ToList();

            toReturn.RemovedBehaviors = currentBehaviors.Where(item => !toApplyBehaviorNames.Contains(item.BehaviorName)).ToList();
        }
    }

    private static void AddCategoryModifications(ElementSave currentElement, ElementSave snapshotToApply, UndoComparison undoComparison)
    {
        // Check for added or removed categories
        var currentCategories = currentElement.Categories;
        var categoriesToApply = snapshotToApply.Categories;

        undoComparison.AddedCategories = null;
        undoComparison.RemovedCategories = null;
        undoComparison.RecoloredCategories = null;

        if(currentCategories != null && categoriesToApply != null)
        {
            var currentCategoryNames = currentCategories.Select(item => item.Name).ToArray();
            var toApplyCategoryNames = categoriesToApply.Select(item => item.Name).ToArray();

            undoComparison.AddedCategories = categoriesToApply.Where(item => !currentCategoryNames.Contains(item.Name)).ToList();

            undoComparison.RemovedCategories = currentCategories.Where(item => !toApplyCategoryNames.Contains(item.Name)).ToList();

            undoComparison.RecoloredCategories = categoriesToApply
                .Where(item => currentCategories.Any(current => current.Name == item.Name && (current.ColorName ?? "") != (item.ColorName ?? "")))
                .ToList();
        }
    }

    private static void AddElementRename(ElementSave currentElement, ElementSave snapshotToApply, bool comparesBaseType,
        UndoComparison toReturn)
    {
        // If it's null, no change was recorded so do not compare
        if(currentElement.Name != null && snapshotToApply.Name != null && currentElement.Name != snapshotToApply.Name)
        {
            toReturn.ModifiedElementProperties.Add(new VariableSave
            {
                Name = nameof(ElementSave.Name),
                Value = snapshotToApply.Name
            });
        }

        if (comparesBaseType && currentElement.BaseType != snapshotToApply.BaseType)
        {
            toReturn.ModifiedElementProperties.Add(new VariableSave
            {
                Name = nameof(ElementSave.BaseType),
                Value = snapshotToApply.BaseType
            });
        }
    }

    private static void AddStateModificationsInCategory(UndoComparison toReturn, StateSaveCategory currentCategory, StateSaveCategory categoryToApply)
    {
        foreach (var state in currentCategory.States)
        {
            var matchingInToApply = categoryToApply.States.FirstOrDefault(otherState => otherState.Name == state.Name);
            if (matchingInToApply == null)
            {
                (toReturn.RemovedStates ??= new List<StateSave>()).Add(state);
            }
        }
        foreach (var state in categoryToApply.States)
        {
            var matchingInCurrent = currentCategory.States.FirstOrDefault(otherState => otherState.Name == state.Name);
            if (matchingInCurrent == null)
            {
                (toReturn.AddedStates ??= new List<StateSave>()).Add(state);
            }
        }
    }

    private static void AddInstanceModifiations(ElementSave currentElement, ElementSave snapshotToApply, UndoComparison toReturn)
    {
        // check for instances that were added or removed
        var currentInstances = currentElement.Instances;
        var instancesToApply = snapshotToApply.Instances;

        var removedInstances = new List<InstanceSave>();
        var addedInstances = new List<InstanceSave>();
        toReturn.RemovedInstances = removedInstances;
        toReturn.AddedInstances = addedInstances;

        if (instancesToApply != null && currentInstances != null)
        {
            var instanceNamesToApply = instancesToApply.Select(item => item.Name).ToHashSet();
            var instanceNamesInCurrent = currentInstances.Select(item => item.Name).ToHashSet();

            foreach (var instanceToApply in instancesToApply)
            {
                var isMatchingInCurrent = instanceNamesInCurrent.Contains(instanceToApply.Name);
                if (!isMatchingInCurrent)
                {
                    addedInstances.Add(instanceToApply);
                }
                else
                {
                    // found a match, compare some values that don't get set on states:
                    // instanceNamesInCurrent holds exactly the names in currentInstances.
                    var matching = currentInstances.First(item => item.Name == instanceToApply.Name);

                    if (matching.BaseType != instanceToApply.BaseType)
                    {
                        toReturn.ModifiedInstanceProperties.Add(new VariableSave
                        {
                            Name = $"{instanceToApply.Name}.{nameof(instanceToApply.BaseType)}",
                            Value = instanceToApply.BaseType
                        });
                    }
                    if (matching.Locked != instanceToApply.Locked)
                    {
                        toReturn.ModifiedInstanceProperties.Add(new VariableSave
                        {
                            Name = $"{instanceToApply.Name}.{nameof(instanceToApply.Locked)}",
                            Value = instanceToApply.Locked
                        });
                    }
                }
            }

            // check for reorders:
            if(currentElement.Instances.Count == snapshotToApply.Instances.Count)
            {
                for (int i = 0; i < currentElement.Instances.Count; i++)
                {
                    if (currentElement.Instances[i].Name != snapshotToApply.Instances[i].Name)
                    {
                        var name = currentElement.Instances[i].Name;

                        var newIndex = snapshotToApply.Instances.FindIndex(item => item.Name == name);

                        toReturn.ModifiedInstanceProperties.Add(new VariableSave
                        {
                            Name = $"{currentElement.Instances[i].Name} Index",
                            Value = $"{newIndex + 1}"
                        });
                    }
                }
            }

            foreach (var instance in currentInstances)
            {
                var matchingInToApply = instanceNamesToApply.Contains(instance.Name);
                if (!matchingInToApply)
                {
                    removedInstances.Add(instance);
                }
            }
        }
    }

    // An undo snapshot leaves States null when they didn't change, so either default state can be null.
    private static void AddVariableModifications(StateSave? stateToApply, StateSave? currentState, UndoComparison snapshot)
    {
        if (stateToApply == null || currentState == null) return;
        
        List<string> newVariableNameList = stateToApply.Variables.Select(item => item.Name).ToList();
        newVariableNameList.AddRange(stateToApply.VariableLists.Select(item => item.Name));
        HashSet<string> newVariableNameHash = newVariableNameList.ToHashSet();

        List<string> oldVariableNameList = currentState.Variables.Select(item => item.Name).ToList();
        oldVariableNameList.AddRange(currentState.VariableLists.Select(item => item.Name));
        HashSet<string> oldVariableNameHash = oldVariableNameList.ToHashSet();

        IEnumerable<VariableSave> addedVariables = stateToApply.Variables.Where(item => !oldVariableNameHash.Contains(item.Name));
        IEnumerable<VariableSave> removedVariables = currentState.Variables.Where(item => !newVariableNameHash.Contains(item.Name));
        IEnumerable<VariableListSave> addedVariableLists = stateToApply.VariableLists.Where(item => !oldVariableNameHash.Contains(item.Name));
        IEnumerable<VariableListSave> removedVariableLists = currentState.VariableLists.Where(item => !newVariableNameHash.Contains(item.Name));
        
        var modifiedState = new StateSave();
        modifiedState.Name = stateToApply.Name ?? "<default>";
        snapshot.ModifiedStates.Add(modifiedState);

        modifiedState.Variables.AddRange(addedVariables);
        modifiedState.VariableLists.AddRange(addedVariableLists);

        // if any variables were added, then undoing goes back to the default:
        foreach (var variable in removedVariables)
        {
            var clone = variable.Clone();
            clone.Value = null;
            modifiedState.Variables.Add(clone);
        }
        foreach(var variableList in removedVariableLists)
        {
            var clone = variableList.Clone();
            // Null marks the list as removed in the History text (see ToString). This clone is
            // display-only and never applied or saved.
            clone.ValueAsIList = null!;
            modifiedState.VariableLists.Add(clone);

        }

        foreach (var newVariable in stateToApply.Variables)
        {
            var matchingOldVariable = currentState.Variables.FirstOrDefault(otherVariable => otherVariable.Name == newVariable.Name);
            if (matchingOldVariable != null)
            {
                bool areEqual = (newVariable.Value == null && matchingOldVariable.Value == null) ||
                    (newVariable.Value != null && newVariable.Value.Equals(matchingOldVariable.Value));

                bool isNewlyExposed = matchingOldVariable.ExposedAsName == null &&
                                      newVariable.ExposedAsName != null;
                bool isNewlyUnexposed = newVariable.ExposedAsName == null &&
                                        matchingOldVariable.ExposedAsName != null;
                
                if (isNewlyExposed)
                {
                    snapshot.ExposedVariables ??= [];
                    snapshot.ExposedVariables.Add(newVariable);
                    continue;
                }
                if (isNewlyUnexposed)
                {
                    snapshot.UnexposedVariables ??= [];
                    snapshot.UnexposedVariables.Add(newVariable);
                    continue;
                }
                
                areEqual = areEqual && newVariable.ExposedAsName == matchingOldVariable.ExposedAsName;
                if (!areEqual)
                {
                    modifiedState.Variables.Add(newVariable);
                }
            }
        }

        foreach (var newVariableList in stateToApply.VariableLists)
        {
            var matchingVariableList = currentState.VariableLists.FirstOrDefault(otherVariableList => otherVariableList.Name == newVariableList.Name);
            if (matchingVariableList != null && newVariableList.ValueAsIList != matchingVariableList.ValueAsIList)
            {
                var areEqual = (newVariableList.ValueAsIList == null && matchingVariableList.ValueAsIList == null);

                if (!areEqual)
                {
                    if(newVariableList.ValueAsIList != null && matchingVariableList.ValueAsIList != null)
                    {
                        var thisList = newVariableList.ValueAsIList;
                        var otherList = matchingVariableList.ValueAsIList;

                        if (thisList.Count != otherList.Count)
                        {
                            areEqual = false;
                        }
                        else
                        {
                            areEqual = true;
                            for (int i = 0; i < thisList.Count; i++)
                            {
                                if (Equals(thisList[i], otherList[i]) == false)
                                {
                                    areEqual = false;
                                    break;
                                }
                            }
                        }
                    }
                    else
                    {
                        areEqual = false;
                    }
                }
                if(!areEqual)
                {
                    modifiedState.VariableLists.Add(newVariableList);
                }
            }
        }
    }
}
