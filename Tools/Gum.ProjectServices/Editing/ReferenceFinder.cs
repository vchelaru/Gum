using System;
using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices.Editing;

namespace Gum.Logic;

public class ReferenceFinder : IReferenceFinder
{
    private readonly IReferenceFinderProjectProvider _projectProvider;
    private readonly IReferenceLineParser _lineParser;

    public ReferenceFinder(IReferenceFinderProjectProvider projectProvider)
    {
        _projectProvider = projectProvider;
        _lineParser = new ReferenceLineParser();
    }

    // Every line of the elements that the find function picks names out of. Lines without the text are not parsed.
    private List<VariableReferenceChange> FindLines(IEnumerable<ElementSave> elements, string text, IReferenceNameScope scope,
        Func<ParsedReferenceLine, IEnumerable<ReferenceLineName>> find, Action<ElementSave, StateSave, VariableListSave, ParsedReferenceLine>? onFound = null)
    {
        List<VariableReferenceChange> changes = new List<VariableReferenceChange>();
        foreach (ElementSave element in elements)
        {
            foreach (StateSave state in element.AllStates)
            {
                foreach (VariableListSave list in state.VariableLists)
                {
                    if (list.GetRootName() != "VariableReferences")
                    {
                        continue;
                    }
                    for (int i = 0; i < list.ValueAsIList.Count; i++)
                    {
                        if (list.ValueAsIList[i] is not string line || !line.Contains(text)
                            || _lineParser.Parse(element, state, list, line, scope) is not { } parsed)
                        {
                            continue;
                        }
                        List<ReferenceLineName> names = find(parsed).ToList();
                        if (names.Count > 0)
                        {
                            changes.Add(VariableReferenceChange.Create(element, list, i, names.Select(item => (item.Start, item.Text))));
                            onFound?.Invoke(element, state, list, parsed);
                        }
                    }
                }
            }
        }
        return changes;
    }

    private static IEnumerable<ReferenceLineName> FindVariable(ParsedReferenceLine line, ICollection<ElementSave> owners, string name) =>
        line.Paths.Select(path => path.Variable).OfType<ReferenceLineName>()
            .Where(item => item.Text == name && item.Owner != null && owners.Contains(item.Owner));

    public ElementReferences GetReferencesToElement(ElementSave element, string elementName)
    {
        var changes = new ElementReferences();
        // No project means nothing can reference the element.
        if (_projectProvider.GumProjectSave is not { } project)
        {
            return changes;
        }

        // Standards hold no instances or base types, but they can hold a ContainedType variable
        // and variable reference lines, so they are scanned like any other element.
        foreach (var projectElement in project.AllElements)
        {
            CollectChangesInElement(projectElement, elementName, changes);
        }

        // Only the last folder or name, because the global:: form writes the slashes differently.
        changes.VariableReferenceChanges.AddRange(FindLines(project.AllElements, elementName.Substring(elementName.LastIndexOf('/') + 1),
            new ReferenceNameScope(element, elementName),
            line => line.Right.Select(path => path.ElementName).OfType<ReferenceLineName>().Where(item => item.Owner == element)));

        // A default implementation names a component, never a screen that happens to share the name.
        if (element is ComponentSave)
        {
            foreach (BehaviorSave behavior in project.Behaviors)
            {
                BehaviorReference? reference = project.BehaviorReferences.FirstOrDefault(item => item.Name == behavior.Name);
                if (behavior.DefaultImplementation == elementName || reference?.DefaultImplementationOverride == elementName)
                {
                    changes.BehaviorsWithDefaultImplementation.Add((behavior, reference));
                }
            }
        }

        return changes;
    }

    private static void CollectChangesInElement(ElementSave element, string oldName, ElementReferences changes)
    {
        if (element.BaseType == oldName)
        {
            changes.ElementsWithBaseTypeReference.Add(element);
        }

        foreach (var instance in element.Instances)
        {
            if (instance.BaseType == oldName)
            {
                changes.InstancesWithBaseTypeReference.Add((element, instance));
            }
        }

        foreach (var variable in element.GetDefaultStateOrThrow().Variables.Where(v => v.GetRootName() == "ContainedType"))
        {
            if (variable.Value as string == oldName)
            {
                changes.ContainedTypeVariableReferences.Add((element, variable));
            }
        }

        // Any state, since a template can be authored in a category state.
        foreach (var state in element.AllStates)
        {
            foreach (var variable in state.Variables)
            {
                if (variable.Value as string == oldName && Gum.ProjectServices.ComponentVariableType.IsComponentVariable(element, variable))
                {
                    changes.ComponentVariableReferences.Add((element, variable));
                }
            }
        }
    }

    public InstanceReferences GetReferencesToInstance(ElementSave containerElement, InstanceSave instance, string oldName)
    {
        var changes = new InstanceReferences();

        // Variables across all states that reference this instance by name
        foreach (var state in containerElement.AllStates)
        {
            foreach (var variable in state.Variables)
            {
                if (variable.SourceObject == oldName)
                {
                    changes.VariablesToRename.Add((containerElement, variable));
                }
            }
        }

        // Events in the containing element
        foreach (var evt in containerElement.Events)
        {
            if (evt.GetSourceObject() == oldName)
            {
                changes.EventsToRename.Add(evt);
            }
        }

        // DefaultChildContainer in any state of the containing element
        foreach (var state in containerElement.AllStates)
        {
            if (state.Variables.Any(v => v.Name == "DefaultChildContainer" && (string?)v.Value == oldName))
            {
                changes.DefaultChildContainerWillChange = true;
                break;
            }
        }

        HashSet<ElementSave> elementsWithInstance = new HashSet<ElementSave> { containerElement };
        // One with its own instance of that name means its own.
        elementsWithInstance.UnionWith(ObjectFinder.Self.GetElementsInheritingFrom(containerElement)
            .Where(item => item.InheritsInstance(containerElement, oldName)));

        CollectPathReferences(elementsWithInstance, oldName, changes);

        IEnumerable<ElementSave> elements = (_projectProvider.GumProjectSave?.AllElements ?? Enumerable.Empty<ElementSave>()).Union(elementsWithInstance);
        changes.VariableReferenceChanges.AddRange(FindLines(elements, oldName, new ReferenceNameScope(instance, elementsWithInstance, oldName),
            line => line.Paths.SelectMany(path => path.Names)
                .Where(item => item.IsInstance && item.Text == oldName && item.Owner != null && elementsWithInstance.Contains(item.Owner))));

        return changes;
    }

    /// <summary>
    /// Finds the variables anywhere in the project that reach the instance through a chain of instances: a stored
    /// value such as Outer1.Inner.Pic.X, and a Parent value such as MyDialog.Body. A path names the instance when a
    /// segment after the first is its name and the segments before it resolve to an element that defines or inherits
    /// it. The first segment is the element's own instance, which the container and its inheriting elements rename
    /// themselves.
    /// </summary>
    private void CollectPathReferences(HashSet<ElementSave> elementsWithInstance, string oldName, InstanceReferences changes)
    {
        if (_projectProvider.GumProjectSave is not { } project)
        {
            return;
        }

        foreach (ElementSave element in project.AllElements)
        {
            foreach (StateSave state in element.AllStates)
            {
                foreach (VariableSave variable in state.Variables)
                {
                    // The last segment of a name is the variable, so it cannot be the instance.
                    string[] nameSegments = variable.Name.Split('.');
                    int nameIndex = FindSegmentNamingInstance(element, nameSegments, nameSegments.Length - 1, elementsWithInstance, oldName);
                    if (nameIndex >= 0)
                    {
                        changes.PathReferences.Add(new InstancePathReference(element, state, variable, nameIndex, IsInValue: false));
                    }

                    if (variable.GetRootName() == "Parent" && variable.Value is string value)
                    {
                        string[] valueSegments = value.Split('.');
                        int valueIndex = FindSegmentNamingInstance(element, valueSegments, valueSegments.Length, elementsWithInstance, oldName);
                        if (valueIndex >= 0)
                        {
                            changes.PathReferences.Add(new InstancePathReference(element, state, variable, valueIndex, IsInValue: true));
                            changes.ParentVariablesInOtherElements.Add((element, variable));
                        }
                    }
                }
            }
        }
    }

    /// <summary>
    /// The index of the first segment, from 1 up to <paramref name="segmentCount"/>, that is <paramref name="oldName"/>
    /// on an element in <paramref name="elementsWithInstance"/>, or -1. Segments resolve one instance at a time, the way
    /// <see cref="ObjectFinder.GetInstanceRecursively"/> does.
    /// </summary>
    private static int FindSegmentNamingInstance(ElementSave element, string[] segments, int segmentCount, HashSet<ElementSave> elementsWithInstance, string oldName)
    {
        ElementSave? current = element;
        for (int i = 0; i < segmentCount - 1 && current != null; i++)
        {
            InstanceSave? instance = current.Instances.FirstOrDefault(item => item.Name == segments[i]);
            current = instance == null ? null : ObjectFinder.Self.GetElementSave(instance);
            if (current != null && segments[i + 1] == oldName && elementsWithInstance.Contains(current))
            {
                return i + 1;
            }
        }
        return -1;
    }

    public BehaviorReferences GetReferencesToBehavior(BehaviorSave behavior, string oldName)
    {
        var changes = new BehaviorReferences();
        if (_projectProvider.GumProjectSave is not { } project)
        {
            return changes;
        }

        foreach (var element in project.AllElements)
        {
            foreach (var reference in element.Behaviors)
            {
                if (reference.BehaviorName == oldName)
                {
                    changes.ElementsWithBehaviorReference.Add((element, reference));
                }
            }
        }

        return changes;
    }

    public StateReferences GetReferencesToState(StateSave state, string oldName, IStateContainer? container, StateSaveCategory? category)
    {
        var changes = new StateReferences();

        string variableName = category != null ? category.Name + "State" : "State";

        if (container is ElementSave elementSave)
        {
            CollectValuesNamingState(elementSave, variableName, oldName, changes);
            CollectLinesNamingState(elementSave, variableName, oldName, changes);
        }

        return changes;
    }

    // Everything that sets the variable: the owner and what derives from it, instances of those at any depth, and values set
    // through a name that exposes it, however many components expose it again.
    private void CollectValuesNamingState(ElementSave owner, string variableName, string oldName, StateReferences changes)
    {
        if (_projectProvider.GumProjectSave is not { } project)
        {
            return;
        }

        List<(ElementSave Owner, string Name)> names = new List<(ElementSave, string)> { (owner, variableName) };
        HashSet<VariableSave> found = new HashSet<VariableSave>();
        for (int i = 0; i < names.Count; i++)
        {
            (ElementSave nameOwner, string name) = names[i];
            HashSet<ElementSave> family = new HashSet<ElementSave>(ObjectFinder.Self.GetElementsInheritingFrom(nameOwner)) { nameOwner };
            foreach (ElementSave element in project.AllElements)
            {
                foreach (VariableSave variable in element.AllStates.SelectMany(state => state.Variables))
                {
                    if (variable.Name.Split('.').Last() != name || FindElementHolding(element, variable) is not { } holder || !family.Contains(holder))
                    {
                        continue;
                    }
                    if (variable.Value as string == oldName && found.Add(variable))
                    {
                        changes.VariablesToUpdate.Add((element, variable));
                    }
                    if (!string.IsNullOrEmpty(variable.ExposedAsName) && !names.Contains((element, variable.ExposedAsName)))
                    {
                        names.Add((element, variable.ExposedAsName));
                    }
                }
            }
        }
    }

    // The type of the instance the variable is set on, at any depth, or the element itself.
    private static ElementSave? FindElementHolding(ElementSave element, VariableSave variable)
    {
        ElementSave? holder = element;
        foreach (string name in variable.Name.Split('.').SkipLast(1))
        {
            holder = holder?.GetInstance(name) is { } instance ? ObjectFinder.Self.GetElementSave(instance) : null;
        }
        return holder;
    }

    // A line names a state as the text in quotes given to, or compared with, a variable of the state's category.
    private void CollectLinesNamingState(ElementSave owner, string variableName, string oldName, StateReferences changes)
    {
        if (_projectProvider.GumProjectSave is not { } project)
        {
            return;
        }

        HashSet<ElementSave> owners = new HashSet<ElementSave>(ObjectFinder.Self.GetElementsInheritingFrom(owner)) { owner };
        ReferenceNameScope scope = new ReferenceNameScope();
        HashSet<VariableSave> updated = new HashSet<VariableSave>(changes.VariablesToUpdate.Select(item => item.Variable));

        changes.VariableReferenceChanges.AddRange(FindLines(project.AllElements, oldName, scope,
            line => line.Strings.Where(item => item.Text.Text == oldName && IsStateVariable(item.Variable)).Select(item => item.Text),
            (element, state, list, line) =>
            {
                // The line also stored the state's name as the value of the variable it sets.
                string left = string.Join(".", line.Left.Names.Select(item => item.Text));
                VariableSave? stored = state.GetVariableSave(string.IsNullOrEmpty(list.SourceObject) ? left : list.SourceObject + "." + left);
                if (stored?.Value as string == oldName && IsStateVariable(line.Left) && updated.Add(stored!))
                {
                    changes.VariablesSetByLines.Add((element, stored!));
                }
            }));

        bool IsStateVariable(ReferenceLinePath path)
        {
            if (path.Variable is not { Owner: { } element } variable)
            {
                return false;
            }
            (ElementSave found, string name) = scope.FindExposedVariable(element, variable.Text);
            return name == variableName && owners.Contains(found);
        }
    }

    public CategoryReferences GetReferencesToStateCategory(IStateContainer owner, StateSaveCategory category, string oldName)
    {
        var changes = new CategoryReferences();

        if (_projectProvider.GumProjectSave is not { } project)
        {
            return changes;
        }

        var ownerAsElement = owner as ElementSave;

        List<ElementSave> inheritingElements = new List<ElementSave>();
        if (ownerAsElement != null)
        {
            inheritingElements.Add(ownerAsElement);
            inheritingElements.AddRange(ObjectFinder.Self.GetElementsInheritingFrom(ownerAsElement));
        }

        // Standards have no instances, but a standard that owns the category holds its category state variable.
        foreach (var projectElement in project.AllElements)
        {
            CollectCategoryReferencesInElement(category, oldName, inheritingElements, projectElement, changes);
        }

        changes.VariableReferenceChanges.AddRange(FindLines(project.AllElements, oldName + "State", new ReferenceNameScope(),
            line => FindVariable(line, inheritingElements, oldName + "State")));

        return changes;
    }

    private static void CollectCategoryReferencesInElement(StateSaveCategory changedCategory, string oldName, ICollection<ElementSave> inheritingElements, ElementSave element, CategoryReferences changes)
    {
        // If the element inherits from the owner of the category and if the screen has a variable of this type, change it.
        foreach (var state in element.AllStates)
        {
            foreach (var variable in state.Variables)
            {
                bool isOfType = variable.Type == oldName;
                // The owner's own values typed <Category>State are the applier's to rename.
                bool isNamedForCategory = !variable.IsCustomVariable && variable.Name.Split('.').Last() == oldName + "State"
                    && (element != inheritingElements.FirstOrDefault() || variable.Type != oldName + "State");

                if ((isOfType || isNamedForCategory) && FindElementHolding(element, variable) is { } holder && inheritingElements.Contains(holder))
                {
                    AddVariableToList(element, isOfType ? changes.VariableChanges : changes.VariablesOfOtherType, state, variable);
                }
            }
        }

        static void AddVariableToList(ElementSave element, List<VariableChange> toReturn, StateSave state, VariableSave variable)
        {
            var category = element.Categories.FirstOrDefault(item => item.States.Contains(state));

            toReturn.Add(new VariableChange
            {
                Container = element,
                Category = category,
                State = state,
                Variable = variable
            });
        }
    }

    public VariableChangeResponse GetReferencesToVariable(IStateContainer owner, string oldFullName, string oldStrippedOrExposedName)
    {
        List<VariableChange> variableChanges = new List<VariableChange>();
        List<VariableReferenceChange> variableReferenceChanges = new List<VariableReferenceChange>();

        // No project means nothing can reference the variable.
        if (_projectProvider.GumProjectSave is not { } project)
        {
            return new VariableChangeResponse();
        }

        var changedVariableOwnerElement = owner as ElementSave;

        List<ElementSave> inheritingElements = new List<ElementSave>();
        if (changedVariableOwnerElement != null)
        {
            inheritingElements.AddRange(ObjectFinder.Self.GetElementsInheritingFrom(changedVariableOwnerElement));
        }

        foreach (var item in inheritingElements)
        {
            foreach (var state in item.AllStates)
            {
                foreach (var variable in state.Variables)
                {
                    // The inheriting element's own value for the variable. The tool stores a value for an
                    // exposed variable under the base's own entry name (Label.Text exposed as LabelText),
                    // and a value for a custom variable unprefixed (Speed). An exposed entry with another
                    // name is a variable the inheriting element exposes itself, and a custom variable it
                    // declares is its own too.
                    bool isInheritingElementValue =
                        (variable.ExposedAsName == oldStrippedOrExposedName && variable.Name == oldFullName) ||
                        (string.IsNullOrEmpty(variable.ExposedAsName) && string.IsNullOrEmpty(variable.SourceObject) &&
                            variable.Name == oldStrippedOrExposedName && !variable.IsCustomVariable);

                    if (isInheritingElementValue || variable.ExposedAsName == oldStrippedOrExposedName)
                    {
                        variableChanges.Add(new VariableChange
                        {
                            Container = item,
                            Category = item.Categories.FirstOrDefault(item => item.States.Contains(state)),
                            State = state,
                            Variable = variable,
                            IsInheritingElementValue = isInheritingElementValue
                        });
                    }
                }
            }
        }

        foreach (var element in project.AllElements)
        {
            foreach (var state in element.AllStates)
            {
                foreach (var variable in state.Variables)
                {
                    if (variable.GetRootName() == oldStrippedOrExposedName && !string.IsNullOrEmpty(variable.SourceObject))
                    {
                        var instance = element.GetInstance(variable.SourceObject);
                        if (instance != null)
                        {
                            var instanceElement = ObjectFinder.Self.GetElementSave(instance);
                            if ((instanceElement != null && inheritingElements.Contains(instanceElement)) || instanceElement == changedVariableOwnerElement)
                            {
                                variableChanges.Add(new VariableChange
                                {
                                    Container = element,
                                    Category = element.Categories.FirstOrDefault(item => item.States.Contains(state)),
                                    State = state,
                                    Variable = variable
                                });
                            }
                        }
                    }
                }
            }
        }

        if (changedVariableOwnerElement != null)
        {
            HashSet<ElementSave> owners = new HashSet<ElementSave>(inheritingElements) { changedVariableOwnerElement };
            variableReferenceChanges = FindLines(project.AllElements, oldStrippedOrExposedName, new ReferenceNameScope(),
                line => FindVariable(line, owners, oldStrippedOrExposedName));
        }

        return new VariableChangeResponse
        {
            VariableChanges = variableChanges,
            VariableReferenceChanges = variableReferenceChanges
        };
    }
}
