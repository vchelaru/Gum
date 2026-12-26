using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;

namespace Gum.ProjectServices.Editing;

// copyInstance and moveInstanceToElement: the tool's Duplicate, Copy, Cut and Paste of instances.
public partial class ProjectEditService
{
    private static readonly EditField NewName = new EditField("newName", EditFieldType.StringOrArray);

    private readonly List<string> _copyNotes = new List<string>();

    private void CopyInstance(GumProjectSave project, JsonElement operation)
    {
        ElementSave source = GetElement(project, operation);
        ElementSave target = GetTargetElement(project, operation) ?? source;
        CapturedInstances captured = CaptureInstances(source, operation, canTakeChild: null, out List<InstanceSave> listed);

        InstancePasteResult result = PasteInstances(project, source, target, captured, listed, operation);

        _copyNotes.Add($"Copied {DescribeNewNames(result)} in \"{target.Name}\".");
        _copyNotes.AddRange(FindNotCopied(source, target, captured).Select(item => $"  Not copied: {item}"));
        AddLeftParentNotes(source, target, captured, listed, result, operation);
    }

    private void MoveInstanceToElement(GumProjectSave project, JsonElement operation)
    {
        ElementSave source = GetElement(project, operation);
        ElementSave target = GetTargetElement(project, operation)!;
        if (target == source)
        {
            throw new EditException($"\"{source.Name}\" already has the instance. Use setVariable on Parent to put it in another instance, or moveInstance to change its order.");
        }

        InstanceRemovalRule removalRule = new InstanceRemovalRule();
        bool CanRemove(InstanceSave instance) => removalRule.GetWhyCannotRemove(instance) == null;
        CapturedInstances captured = CaptureInstances(source, operation, CanRemove, out List<InstanceSave> listed);
        if (listed.FirstOrDefault(item => !CanRemove(item)) is { } inherited)
        {
            throw new EditException($"\"{inherited.Name}\" is defined in a base of \"{source.Name}\", so it can't be moved out. Use copyInstance to copy it.");
        }
        List<InstanceSave> staying = source.GetInstancesAndChildrenOf(listed, includeInheritedParents: true).Except(captured.Originals).ToList();
        // Read while the values are still in the source.
        List<string> notCopied = FindNotCopied(source, target, captured);

        IReadOnlyDictionary<ElementSave, ElementSave> before = SiblingDependentReferences.CopyBeforeEdit(source);
        List<RemovedVariable> removed = new List<RemovedVariable>();
        foreach (InstanceSave original in captured.Originals)
        {
            removed.AddRange(_instanceRemoval.RemoveInstanceKeepingInheritingValues(original, source));
            _inheritanceSync.RemoveInstance(source, original);
        }
        DeriveMovedInstances(source, before);

        InstancePasteResult result = PasteInstances(project, source, target, captured, listed, operation);

        _copyNotes.Add($"Moved {DescribeNewNames(result)} from \"{source.Name}\" to \"{target.Name}\".");
        _copyNotes.AddRange(notCopied.Select(item => $"  Not moved: {item}"));
        _copyNotes.AddRange(staying.Select(item => $"  \"{item.Name}\" stays in \"{source.Name}\", because a base defines it."));
        _copyNotes.AddRange(removed.Select(item =>
            $"  Removed \"{item.Variable.Name}\" from \"{item.Container.Name}\", which set a value on a moved instance."));
        AddLeftParentNotes(source, target, captured, listed, result, operation);
    }

    private static ElementSave? GetTargetElement(GumProjectSave project, JsonElement operation)
    {
        if (GetOptionalString(operation, "toElement") is not { } name)
        {
            return null;
        }
        return ProjectElementFinder.Find(project, name)
            ?? throw new EditException($"The project has no Screen or Component named \"{name}\" for \"toElement\".");
    }

    // The state stands for the one selected in the tool, which takes the Default state along with a category's state.
    private CapturedInstances CaptureInstances(ElementSave source, JsonElement operation, Func<InstanceSave, bool>? canTakeChild,
        out List<InstanceSave> listed)
    {
        listed = GetStrings(operation, Instances).Select(name => source.GetInstance(name)
            ?? throw new EditException($"\"{source.Name}\" has no instance named \"{name}\".")).ToList();
        (StateSave state, StateSaveCategory? category) = GetState(source, operation);
        List<StateSave> states = new List<StateSave> { state };
        if (category != null)
        {
            states.Add(source.GetDefaultStateOrThrow());
        }
        return _instanceCopy.Capture(source, states, listed, canTakeChild);
    }

    private InstancePasteResult PasteInstances(GumProjectSave project, ElementSave source, ElementSave target, CapturedInstances captured,
        List<InstanceSave> listed, JsonElement operation)
    {
        string? parentPath = GetOptionalString(operation, "parent");
        object? destination = target == source ? null : target;
        if (parentPath == "")
        {
            destination = target;
        }
        else if (parentPath != null)
        {
            destination = target.GetInstance(parentPath.Split('.')[0])
                ?? throw new EditException($"\"{target.Name}\" has no instance named \"{parentPath.Split('.')[0]}\" for \"parent\". Name one it has, or use \"\" for no parent.");
        }

        IReadOnlyDictionary<ElementSave, ElementSave> before = SiblingDependentReferences.CopyBeforeEdit(target);
        ElementSave beforeCategoryEdits = CopyForCategoryEdits(target);
        InstancePasteResult result = _instanceCopy.Paste(new InstancePasteRequest
        {
            Instances = captured.Instances,
            States = captured.States,
            FirstStateCategoryName = captured.FirstStateCategoryName,
            BaseElementDefaultStates = captured.BaseElementDefaultStates,
            NamesOwnedByReachableStates = captured.NamesOwnedByReachableStates,
            Target = target,
            Destination = destination,
            DestinationPath = parentPath?.Contains('.') == true ? parentPath : null,
            IsDestinationNew = parentPath != null,
            SelectedInstances = target == source ? listed : new List<InstanceSave>(),
            NewNames = GetNewNames(target, listed, operation),
            // The tool pastes the other instances. Here nothing is saved, as when addInstance is refused.
            InstanceRefused = whyNot => throw new EditException($"{whyNot}. Use another \"parent\"."),
            InstanceAdded = instance => _inheritanceSync.AddInstance(target, instance),
        });
        if (result.WhyCannotPaste is { } whyCannotPaste)
        {
            throw new EditException($"{whyCannotPaste}. Use another Screen or Component as \"toElement\".");
        }

        DeriveMovedInstances(target, before);
        foreach (StateSave state in target.AllStates.ToList())
        {
            List<EditedMember> edits = _pastedReferences.Find(target, state, result.NewInstances);
            if (edits.Count > 0)
            {
                ReactToEdit(target, state, VariableReferenceCascade.SnapshotValues(state), edits.ToArray());
            }
        }

        // As in setVariables, the values go in the named state. Another element does not have it.
        (StateSave valueState, StateSaveCategory? valueCategory) = target == source
            ? GetState(target, operation)
            : (target.GetDefaultStateOrThrow(), null);
        foreach (InstanceSave instance in listed)
        {
            SetValues(project, target, valueState, valueCategory, result.NewNames[instance.Name], operation);
        }
        if (target != source)
        {
            // ApplyAndCompleteCategories does this for the operation's "element" only.
            _propagator.CompleteEditedCategories(target, beforeCategoryEdits);
        }
        return result;
    }

    private Dictionary<string, string> GetNewNames(ElementSave target, List<InstanceSave> listed, JsonElement operation)
    {
        Dictionary<string, string> newNames = new Dictionary<string, string>();
        List<string> requested = GetStrings(operation, NewName);
        if (requested.Count == 0)
        {
            return newNames;
        }
        if (requested.Count != listed.Count)
        {
            throw new EditException($"\"newName\" has {requested.Count} names for {listed.Count} instances. Give one name for each \"instance\", in the same order.");
        }
        for (int i = 0; i < listed.Count; i++)
        {
            if (!_nameValidator.IsInstanceNameValid(requested[i], null, target, out string? whyNotValid))
            {
                throw new EditException($"\"newName\" \"{requested[i]}\" can't be used: {whyNotValid}");
            }
            newNames[listed[i].Name] = requested[i];
        }
        return newNames;
    }

    private static List<string> GetStrings(JsonElement operation, EditField field)
    {
        if (!operation.TryGetProperty(field.Name, out JsonElement value))
        {
            return new List<string>();
        }
        return value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray().Select(item => item.GetString()!).ToList()
            : new List<string> { value.GetString()! };
    }

    #region Notes

    private static string DescribeNewNames(InstancePasteResult result) =>
        string.Join(", ", result.NewNames.Select(pair => pair.Key == pair.Value ? $"\"{pair.Key}\"" : $"\"{pair.Key}\" as \"{pair.Value}\""));

    // What the tool leaves behind without a word: the other states' values, exposed names, IsSlot and events.
    private static List<string> FindNotCopied(ElementSave source, ElementSave target, CapturedInstances captured)
    {
        List<string> notCopied = new List<string>();
        // Another element only takes the values of the Default state.
        HashSet<(string? Category, string State)> takenStates = captured.States
            .Select((state, index) => (Category: index == 0 ? captured.FirstStateCategoryName : null, State: state.Name))
            .Where(item => target == source || item == (null, source.GetDefaultStateOrThrow().Name))
            .ToHashSet();
        List<ElementSave> owners = new List<ElementSave> { source };
        owners.AddRange(ObjectFinder.Self.GetBaseElements(source).Where(item => item is not StandardElementSave));

        foreach (InstanceSave instance in captured.Originals)
        {
            foreach (ElementSave owner in owners)
            {
                // The states of a category set the same variables, so they share a line.
                foreach (IGrouping<string, string> states in GetStatesWithCategory(owner)
                    .Where(item => owner == source ? !takenStates.Contains((item.Category, item.State.Name)) : item.State != owner.DefaultState)
                    .GroupBy(item => DescribeValues(item.State, instance), item => (item.Category == null ? "" : item.Category + "/") + item.State.Name)
                    .Where(group => group.Key != ""))
                {
                    notCopied.Add($"{states.Key} of \"{instance.Name}\" in \"{owner.Name}\" state {string.Join(", ", states)}.");
                }
                foreach (VariableSave exposed in (owner.DefaultState?.Variables ?? new List<VariableSave>())
                    .Where(item => item.SourceObject == instance.Name && !string.IsNullOrEmpty(item.ExposedAsName)))
                {
                    notCopied.Add($"the exposed name \"{exposed.ExposedAsName}\" of \"{exposed.Name}\". Use exposeVariable to expose it under another name.");
                }
            }
            if (instance.IsSlot)
            {
                notCopied.Add($"IsSlot of \"{instance.Name}\". Use setInstanceProperty to set it.");
            }
            foreach (EventSave item in source.Events.Where(item => item.GetSourceObject() == instance.Name))
            {
                notCopied.Add($"the event \"{item.Name}\".");
            }
        }
        return notCopied;
    }

    private static string DescribeValues(StateSave state, InstanceSave instance) =>
        string.Join(", ", state.Variables.Where(item => item.SourceObject == instance.Name && item.SetsValue).Select(item => item.GetRootName())
            .Concat(state.VariableLists.Where(item => item.SourceObject == instance.Name).Select(item => item.GetRootName())));

    private static IEnumerable<(string? Category, StateSave State)> GetStatesWithCategory(ElementSave element) =>
        element.States.Select(state => ((string?)null, state))
            .Concat(element.Categories.SelectMany(category => category.States.Select(state => ((string?)category.Name, state))));

    // The parent is in the other element.
    private void AddLeftParentNotes(ElementSave source, ElementSave target, CapturedInstances captured, List<InstanceSave> listed,
        InstancePasteResult result, JsonElement operation)
    {
        if (target == source || operation.TryGetProperty("parent", out _))
        {
            return;
        }
        foreach (InstanceSave instance in listed)
        {
            string? parent = captured.States.Concat(Enumerable.Reverse(captured.BaseElementDefaultStates))
                .Select(state => state.GetVariableSave(instance.Name + ".Parent")?.Value as string).FirstOrDefault(item => item != null);
            if (!string.IsNullOrEmpty(parent) && !result.NewNames.ContainsKey(parent.Split('.')[0]))
            {
                _copyNotes.Add($"  \"{result.NewNames[instance.Name]}\" has no parent, because \"{parent}\" stays in \"{source.Name}\". Use \"parent\" to choose one.");
            }
        }
    }

    #endregion
}
