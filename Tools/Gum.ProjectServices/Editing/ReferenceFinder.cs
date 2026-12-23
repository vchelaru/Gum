using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices.Editing;
using GumRuntime;

namespace Gum.Logic;

public class ReferenceFinder : IReferenceFinder
{
    private readonly IReferenceFinderProjectProvider _projectProvider;

    public ReferenceFinder(IReferenceFinderProjectProvider projectProvider)
    {
        _projectProvider = projectProvider;
    }

    public ElementReferences GetReferencesToElement(ElementSave element, string elementName)
    {
        var changes = new ElementReferences();
        // No project means nothing can reference the element.
        if (_projectProvider.GumProjectSave is not { } project)
        {
            return changes;
        }

        string qualifiedOldName = ElementReference.GetQualifiedName(element, elementName);

        // Standards hold no instances or base types, but they can hold a ContainedType variable
        // and variable reference lines, so they are scanned like any other element.
        foreach (var projectElement in project.AllElements)
        {
            CollectChangesInElement(projectElement, elementName, qualifiedOldName, changes);
        }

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

    private static void CollectChangesInElement(ElementSave element, string oldName, string qualifiedOldName, ElementReferences changes)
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

        foreach (var state in element.AllStates)
        {
            foreach (var variableList in state.VariableLists)
            {
                if (variableList.GetRootName() != "VariableReferences") continue;

                for (int i = 0; i < variableList.ValueAsIList.Count; i++)
                {
                    var line = variableList.ValueAsIList[i];
                    if (line is not string asString || asString.StartsWith("//") || !asString.Contains("="))
                    {
                        continue;
                    }

                    var right = asString.Substring(asString.IndexOf("=") + 1).Trim();

                    if (right.StartsWith(qualifiedOldName + "."))
                    {
                        changes.VariableReferenceChanges.Add(new VariableReferenceChange
                        {
                            Container = element,
                            VariableReferenceList = variableList,
                            LineIndex = i,
                            ChangedSide = SideOfEquals.Right
                        });
                    }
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

        // VariableReferences entries in the container element and inheriting elements that
        // reference the instance name on the left or right side of the assignment
        var relevantElements = new List<ElementSave> { containerElement };
        // One with its own instance of that name means its own.
        relevantElements.AddRange(ObjectFinder.Self.GetElementsInheritingFrom(containerElement)
            .Where(item => item.InheritsInstance(containerElement, oldName)));

        CollectPathReferences(new HashSet<ElementSave>(relevantElements), oldName, changes);

        foreach (var element in relevantElements)
        {
            foreach (var state in element.AllStates)
            {
                foreach (var variableList in state.VariableLists)
                {
                    if (variableList.GetRootName() != "VariableReferences") continue;

                    for (int i = 0; i < variableList.ValueAsIList.Count; i++)
                    {
                        var line = variableList.ValueAsIList[i];
                        if (line is not string asString || asString.StartsWith("//") ||
                            !asString.Contains("=") || !asString.Contains(oldName))
                        {
                            continue;
                        }

                        var equalIndex = asString.IndexOf("=");
                        var leftSide = asString.Substring(0, equalIndex).Trim();
                        var rightSide = asString.Substring(equalIndex + 1).Trim();

                        // Strip optional state prefix from right side (e.g. "Highlighted:OldName.X")
                        var rightForCheck = DesignTokenReferences.RemoveStatePrefix(rightSide, out _);

                        // Left side matches when the VariableReferences list is not owned by this
                        // instance itself (SourceObject != oldName), and the left side starts with
                        // "oldName." (i.e. it's an absolute reference within the element)
                        bool matchesLeft = variableList.SourceObject != oldName &&
                            leftSide.StartsWith(oldName + ".");

                        bool matchesRight = rightForCheck.StartsWith(oldName + ".");

                        if (matchesLeft || matchesRight)
                        {
                            changes.VariableReferenceChanges.Add(new VariableReferenceChange
                            {
                                Container = element,
                                VariableReferenceList = variableList,
                                LineIndex = i,
                                ChangedSide = (matchesLeft && matchesRight) ? SideOfEquals.Both
                                    : matchesLeft ? SideOfEquals.Left
                                    : SideOfEquals.Right
                            });
                        }
                    }
                }
            }
        }

        // Search all other elements for cross-component qualified references
        // e.g. "Width = Components/ComponentA.Sprite.Width" in ComponentB
        var project = _projectProvider.GumProjectSave;
        // Standard elements have no instances, so there is nothing to qualify for them.
        string? qualifiedElementPrefix = containerElement is StandardElementSave
            ? null
            : ElementReference.GetQualifiedName(containerElement, containerElement.Name);

        if (qualifiedElementPrefix != null && project != null)
        {
            var qualifiedInstancePrefix = $"{qualifiedElementPrefix}.{oldName}.";

            foreach (var element in project.AllElements)
            {
                if (relevantElements.Contains(element)) continue;

                foreach (var state in element.AllStates)
                {
                    foreach (var variableList in state.VariableLists)
                    {
                        if (variableList.GetRootName() != "VariableReferences") continue;

                        for (int i = 0; i < variableList.ValueAsIList.Count; i++)
                        {
                            var line = variableList.ValueAsIList[i];
                            if (line is not string asString || asString.StartsWith("//") || !asString.Contains("="))
                            {
                                continue;
                            }

                            var equalIndex = asString.IndexOf("=");
                            var rightSide = asString.Substring(equalIndex + 1).Trim();

                            // Strip optional state prefix (e.g. "Highlighted:Components/...")
                            var rightForCheck = DesignTokenReferences.RemoveStatePrefix(rightSide, out _);

                            if (rightForCheck.StartsWith(qualifiedInstancePrefix))
                            {
                                changes.VariableReferenceChanges.Add(new VariableReferenceChange
                                {
                                    Container = element,
                                    VariableReferenceList = variableList,
                                    LineIndex = i,
                                    ChangedSide = SideOfEquals.Right
                                });
                            }
                        }
                    }
                }
            }
        }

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

                foreach (VariableListSave variableList in state.VariableLists)
                {
                    if (variableList.GetRootName() != "VariableReferences") continue;

                    for (int i = 0; i < variableList.ValueAsIList.Count; i++)
                    {
                        if (variableList.ValueAsIList[i] is not string line || line.StartsWith("//") || !line.Contains("="))
                        {
                            continue;
                        }

                        string rightSide = DesignTokenReferences.RemoveStatePrefix(line.Substring(line.IndexOf("=") + 1).Trim(), out _);
                        // The path is the leading identifier chain; an expression may follow it.
                        int pathLength = 0;
                        while (pathLength < rightSide.Length &&
                            (char.IsLetterOrDigit(rightSide[pathLength]) || rightSide[pathLength] == '_' || rightSide[pathLength] == '.'))
                        {
                            pathLength++;
                        }
                        string[] segments = rightSide.Substring(0, pathLength).Split('.');
                        int segmentIndex = FindSegmentNamingInstance(element, segments, segments.Length - 1, elementsWithInstance, oldName);
                        if (segmentIndex >= 0)
                        {
                            changes.VariableReferenceChanges.Add(new VariableReferenceChange
                            {
                                Container = element,
                                VariableReferenceList = variableList,
                                LineIndex = i,
                                ChangedSide = SideOfEquals.Right,
                                RightSegmentIndex = segmentIndex
                            });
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
            List<InstanceSave> instances = new List<InstanceSave>();
            ObjectFinder.Self.GetElementsReferencing(elementSave, foundInstances: instances);

            foreach (var instance in instances)
            {
                var parentOfInstance = instance.ParentContainer;
                var variableNameToLookFor = $"{instance.Name}.{variableName}";

                if (parentOfInstance != null)
                {
                    var variablesToFix = parentOfInstance.AllStates
                        .SelectMany(item => item.Variables)
                        .Where(item => item.Name == variableNameToLookFor)
                        .Where(item => item.Value as string == oldName);

                    foreach (var variable in variablesToFix)
                    {
                        changes.VariablesToUpdate.Add((parentOfInstance, variable));
                    }
                }
            }

            // Elements deriving from the container can set the state on themselves.
            foreach (var derivedElement in ObjectFinder.Self.GetElementsInheritingFrom(elementSave))
            {
                var variablesToFix = derivedElement.AllStates
                    .SelectMany(item => item.Variables)
                    .Where(item => item.Name == variableName)
                    .Where(item => item.Value as string == oldName);

                foreach (var variable in variablesToFix)
                {
                    changes.VariablesToUpdate.Add((derivedElement, variable));
                }
            }
        }

        return changes;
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

        return changes;
    }

    private static void CollectCategoryReferencesInElement(StateSaveCategory changedCategory, string oldName, ICollection<ElementSave> inheritingElements, ElementSave element, CategoryReferences changes)
    {
        // If the element inherits from the owner of the category and if the screen has a variable of this type, change it.
        foreach (var state in element.AllStates)
        {
            foreach (var variable in state.Variables)
            {
                var variableType = variable.Type;

                if (variableType == oldName)
                {
                    if (string.IsNullOrEmpty(variable.SourceObject))
                    {
                        if (inheritingElements.Contains(element))
                        {
                            AddVariableToList(element, changes.VariableChanges, state, variable);
                        }
                    }
                    else
                    {
                        // only do it if the instance is in the inheritance chain
                        var instance = element.GetInstance(variable.SourceObject);
                        if (instance != null)
                        {
                            var instanceElement = ObjectFinder.Self.GetElementSave(instance);
                            if (instanceElement != null && inheritingElements.Contains(instanceElement))
                            {
                                AddVariableToList(element, changes.VariableChanges, state, variable);
                            }
                        }
                    }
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

                foreach (var variableList in state.VariableLists)
                {
                    if (variableList.GetRootName() == "VariableReferences")
                    {
                        ElementSave? rootLeftSideElement = null;
                        if (string.IsNullOrEmpty(variableList.SourceObject))
                        {
                            rootLeftSideElement = element;
                        }
                        else
                        {
                            InstanceSave? leftSideInstance = element.GetInstance(variableList.SourceObject);
                            if (leftSideInstance != null)
                            {
                                rootLeftSideElement = ObjectFinder.Self.GetElementSave(leftSideInstance);
                            }
                        }

                        // loop through the items and see if any are using this:
                        for (int i = 0; i < variableList.ValueAsIList.Count; i++)
                        {
                            var line = variableList.ValueAsIList[i];

                            if (line is not string asString || asString.StartsWith("//") || asString.Contains("=") == false || asString.Contains(oldStrippedOrExposedName) == false)
                            {
                                continue;
                            }

                            var right = asString.Substring(asString.IndexOf("=") + 1).Trim();
                            var leftSide = asString.Substring(0, asString.IndexOf("=")).Trim();

                            var matchesLeft = false;
                            if (leftSide == oldStrippedOrExposedName)
                            {
                                string? oldSourceObject = null;
                                if (oldFullName.Contains("."))
                                {
                                    oldSourceObject = oldFullName.Substring(0, oldFullName.IndexOf("."));
                                }
                                // See if the element that contains the left side variable is a match...
                                matchesLeft = changedVariableOwnerElement == rootLeftSideElement ||
                                    (rootLeftSideElement != null && inheritingElements.Contains(rootLeftSideElement)) ||
                                    // or if we are in the same instance as the one that owns the variable reference...
                                    (element == changedVariableOwnerElement && variableList.SourceObject == oldSourceObject);
                            }

                            var stateContainingRightSideVariable = state;
                            ElementSaveExtensions.GetRightSideAndState(ref right, ref stateContainingRightSideVariable);
                            var matchesRight = false;
                            if (right == oldStrippedOrExposedName || right.EndsWith("." + oldStrippedOrExposedName))
                            {
                                // see if the owner of the right side is this element or an inheriting element:
                                var rightSideOwner = stateContainingRightSideVariable.ParentContainer;

                                matchesRight = changedVariableOwnerElement == rightSideOwner ||
                                    (rightSideOwner != null && inheritingElements.Contains(rightSideOwner));
                            }

                            if (matchesLeft || matchesRight)
                            {
                                var referenceChange = new VariableReferenceChange
                                {
                                    Container = element,
                                    VariableReferenceList = variableList,
                                    LineIndex = i,
                                    ChangedSide = (matchesLeft && matchesRight) ? SideOfEquals.Both
                                        : matchesLeft ? SideOfEquals.Left
                                        : SideOfEquals.Right
                                };
                                variableReferenceChanges.Add(referenceChange);
                            }
                        }
                    }
                }
            }
        }

        return new VariableChangeResponse
        {
            VariableChanges = variableChanges,
            VariableReferenceChanges = variableReferenceChanges
        };
    }
}
