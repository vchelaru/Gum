using Gum.Managers;
using System;
using System.CodeDom;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Reflection.Emit;
using System.Security.Cryptography.X509Certificates;
using ToolsUtilities;
//using Gum.Wireframe;


//using Gum.Reflection;


namespace Gum.DataTypes.Variables;

public static class StateSaveExtensionMethods
{
    /// <summary>
    /// Fixes enumeration values and sorts all variables alphabetically.
    /// </summary>
    /// <param name="stateSave">The state to initialize.</param>
    /// <remarks>
    /// <see cref="VariableSaveExtensionMethods.FixEnumerations"/> only coerces the in-memory
    /// representation (int -&gt; enum) so reflection/property-grid code sees the right CLR type;
    /// the persisted value is unchanged either way. That coercion must NOT count toward "this
    /// project was modified and needs a re-save" — doing so would force a re-save on every load
    /// of any project containing enum variables for no real content change.
    /// </remarks>
    public static void Initialize(this StateSave stateSave)
    {
        foreach (VariableSave variable in stateSave.Variables)
        {
            variable.FixEnumerations();
        }
        stateSave.SortVariablesByName();
    }

    /// <summary>
    /// Sorts the state's variables by name (<see cref="GumProjectSave.CompareNames"/>). Entries with the same name
    /// keep their order, because the last one is the value that applies.
    /// </summary>
    public static void SortVariablesByName(this StateSave stateSave) =>
        StableSort(stateSave.Variables, (first, second) => GumProjectSave.CompareNames(first.Name, second.Name));

    // List.Sort may reorder entries that compare equal.
    internal static void StableSort(List<VariableSave> variables, Comparison<VariableSave> comparison)
    {
        bool isSorted = true;
        for (int i = 1; i < variables.Count && isSorted; i++)
        {
            isSorted = comparison(variables[i - 1], variables[i]) <= 0;
        }
        if (isSorted)
        {
            return;
        }

        VariableSave[] sorted = variables.OrderBy(variable => variable, Comparer<VariableSave>.Create(comparison)).ToArray();
        for (int i = 0; i < sorted.Length; i++)
        {
            variables[i] = sorted[i];
        }
    }

    /// <summary>
    /// Returns the value of the variable name from this state. If not found, will follow inheritance to find
    /// the value from the base.
    /// </summary>
    /// <remarks>
    /// Resolution is anchored on <paramref name="stateSave"/>'s <c>ParentContainer</c>, which is
    /// dereferenced for inheritance: when <paramref name="stateSave"/> is not the element's own
    /// <c>DefaultState</c>, the walk routes through <c>ParentContainer.DefaultState</c> to find the
    /// authored value. As a result an <i>empty</i> non-default state owned by a real element still
    /// returns that element's authored values — to evaluate "with nothing authored" the state must be
    /// owned by a throwaway element whose only state is its own <c>DefaultState</c>. See
    /// <c>EvaluatedSyntax.FromSyntaxNodeUsingDefaultsOnly</c> (issue #3082).
    /// </remarks>
    /// <param name="stateSave">The state in the current element.</param>
    /// <param name="variableName">The variable name</param>
    /// <param name="ignoreOwnValue">
    /// When true, skips <paramref name="stateSave"/>'s own directly-set value and starts the walk as if
    /// it were absent - used by the "Make Default" preview (#4893) to find what a variable would resolve
    /// to if this state stopped authoring it explicitly, even when it currently does.
    /// </param>
    /// <returns>The value found recursively, where the most-derived value has priority.</returns>
    public static object? GetValueRecursive(this StateSave stateSave, string variableName, bool ignoreOwnValue = false)
    {
        // First we check if this state sets the value directly...
        object? value = ignoreOwnValue ? null : stateSave.GetValue(variableName);

        ElementSave? elementContainingState = stateSave.ParentContainer;
        if (value == null && elementContainingState != null)
        {
            // See if variableName is an alias from exposing:
            //var variable = elementContainingState.GetVariableFromThisOrBase(variableName);
            var variable = stateSave.GetVariableRecursive(variableName);

            // in case it is an exposed variable:
            if (variable != null && variableName.Contains(".") == false && variableName != variable.Name)
            {
                value = stateSave.GetValue(variable.Name);
            }
        }

        if (value == null)
        {

            var foundVariable = stateSave.GetVariableRecursive(variableName);

            bool wasFound = false;
            if (elementContainingState != null && stateSave != elementContainingState.DefaultState)
            {
                // try to get it from the stateSave recursively since it's not set directly on the state...
                if (foundVariable != null && foundVariable.SetsValue && foundVariable.Value != null)
                {
                    // Why do we early out here?
                    //return foundVariable.Value;
                    value = foundVariable.Value;
                    wasFound = true;
                }
            }

            // VariableList inheritance walks for both default and non-default states.
            // Without this, an inspector asking for, say, TextInstance.VariableReferences
            // on a derived component's DefaultState short-circuits before reaching
            // GetVariableListRecursive and silently returns null — even though the
            // base component sets the list.
            //
            // foundVariable == null is a perf short-circuit (#4868): a variable name is
            // either a scalar VariableSave or a VariableListSave, never both (they're
            // stored in separate StateSave collections and correspond to a single
            // reflected CLR property — see StandardElementsManager.AddVariableReferenceList,
            // which always adds "VariableReferences" as a list, never a scalar). So once
            // GetVariableRecursive already found a scalar definition for this exact name,
            // a VariableListSave with the same name cannot exist, and the expensive
            // GetVariableListRecursive walk (which loops every variable in the state
            // calling IsState) can be skipped.
            if (!wasFound && foundVariable == null && elementContainingState != null)
            {
                var foundVariableList = stateSave.GetVariableListRecursive(variableName);
                if (foundVariableList?.ValueAsIList != null)
                {
                    value = foundVariableList.ValueAsIList;
                    wasFound = true;
                }
            }

            // The variable could be "LabelVisible", but the rest of this method expects
            // the name to include '.' and not have the exposed alias:
            if (variableName.Contains(".") == false && foundVariable?.ExposedAsName != null)
            {
                variableName = foundVariable.Name;
            }

            string nameInBase = variableName;

            if (StringFunctions.ContainsNoAlloc(variableName, '.'))
            {
                // this variable is set on an instance, but we're going into the
                // base type, so we want to get the raw variable and not the variable
                // as tied to an instance.
                nameInBase = variableName.Substring(nameInBase.IndexOf('.') + 1);
            }
            if (!wasFound)
            {
                // it hasn't been found on this state directly or recursively, but maybe there is a variable
                // set on the instance which then sets the value, so we need to follow those
                var sourceObjectName = VariableSave.GetSourceObject(variableName);
                InstanceSave? instance = elementContainingState == null ? null : FirstInstanceNamed(elementContainingState, sourceObjectName);
                if (instance != null && elementContainingState != null)
                {

                    var instanceType = ObjectFinder.Self.GetElementSave(instance);

                    if (instanceType != null)
                    {
                        // Calling matchingState.GetValueRecursive will always return a value, so the first state will return true.
                        // Therefore, we shouldn't do a recrusive call here, at least not initially. We should do non-recursive. If we 
                        // don't find something in the non-recursive, then we should do a recursive call.

                        for (int i = 0; i < stateSave.Variables.Count; i++)
                        {
                            var instanceStateVariable = stateSave.Variables[i];
                            if (instanceStateVariable.SourceObject == sourceObjectName && instanceStateVariable.SetsValue &&
                                // check this last since it's the slowest:
                                instanceStateVariable.IsState(elementContainingState))
                            {
                                // GetStateSaveRecursively walks the instance type's BaseType
                                // chain so categories inherited from a base component are found.
                                var matchingState = instanceType.GetStateSaveRecursively((string?)instanceStateVariable.Value);

                                if (matchingState != null)
                                {
                                    value = matchingState.GetValue(nameInBase);
                                    wasFound = value != null;
                                    if (wasFound)
                                    {
                                        break;
                                    }
                                }
                            }
                        }

                        // The non-recursive pass already handled "categorized state sets
                        // the variable directly." If none did, the right fallback is the
                        // *instance type's* own default chain (e.g. BigButton → Button),
                        // NOT matchingState.GetValueRecursive — that would walk the chain
                        // of whichever element defines the state (often a base of the
                        // instance type), silently bypassing overrides on the instance
                        // type itself. The outer fallback at line ~216 already walks
                        // instanceType.DefaultState via GetBaseElementFromVariable, so we
                        // intentionally leave wasFound=false here and let that path run.
                    }
                }
                else
                {
                    for (int i = 0; i < stateSave.Variables.Count; i++)
                    {
                        var stateVariable = stateSave.Variables[i];
                        ElementSave? categoryOwner = null;
                        StateSaveCategory? category = null;
                        // A state with no ParentContainer has no categories to look through, and
                        // IsState throws on a null container.
                        if (elementContainingState != null &&
                            string.IsNullOrEmpty(stateVariable.SourceObject) && stateVariable.SetsValue &&
                            stateVariable.Value is string stateName &&
                            // check this last since it's the slowest:
                            stateVariable.IsState(elementContainingState, out categoryOwner, out category) && category != null)
                        {
                            StateSave? foundBaseDefinedState = null;
                            foreach (StateSave categoryState in category.States)
                            {
                                if (categoryState.Name == stateName)
                                {
                                    foundBaseDefinedState = categoryState;
                                    break;
                                }
                            }
                            value = foundBaseDefinedState?.GetValue(nameInBase);
                            wasFound = value != null;
                            if (wasFound)
                            {
                                break;
                            }
                        }
                    }
                }
            }

            if (!wasFound && elementContainingState != null)
            {
                if (!string.IsNullOrEmpty(elementContainingState.BaseType))
                {
                    // eventually pass the state, but for now use default
                    value = TryToGetValueFromInheritance(variableName, ObjectFinder.Self.GetBaseElement(elementContainingState));
                }

                if (value == null)
                {
                    ElementSave? baseElement = GetBaseElementFromVariable(variableName, elementContainingState);

                    if (baseElement != null)
                    {


                        value = baseElement.DefaultState!.GetValueRecursive(nameInBase);
                    }
                }


                if (value == null && elementContainingState is ComponentSave)
                {
                    StateSave? defaultStateForComponent = StandardElementsManager.Self.GetDefaultStateFor("Component");
                    if (defaultStateForComponent != null)
                    {
                        value = defaultStateForComponent.GetValueRecursive(variableName);
                    }
                }
            }
        }


        return value;
    }


    private static object? TryToGetValueFromInheritance(string variableName, ElementSave? baseElement)
    {
        object? foundValue = null;

        if (baseElement?.DefaultState != null)
        {
            var variable = baseElement.DefaultState.GetVariableSave(variableName);

            if (variable?.SetsValue == true)
            {
                foundValue = variable.Value;
            }
        }

        if (foundValue == null && baseElement != null && !string.IsNullOrEmpty(baseElement.BaseType))
        {
            foundValue = TryToGetValueFromInheritance(variableName, ObjectFinder.Self.GetBaseElement(baseElement));
        }

        return foundValue;
    }

    private static ElementSave? GetBaseElementFromVariable(string variableName, ElementSave parent)
    {
        // this thing is the default state
        // But it's null, so we have to look
        // to the parent
        ElementSave? baseElement = null;

        if (StringFunctions.ContainsNoAlloc(variableName, '.'))
        {
            string instanceToSearchFor = variableName.Substring(0, variableName.IndexOf('.'));

            InstanceSave? instanceSave = parent.GetInstance(instanceToSearchFor);

            if (instanceSave != null)
            {
                baseElement = ObjectFinder.Self.GetElementSave(instanceSave);
            }
        }
        else
        {
            baseElement = ObjectFinder.Self.GetBaseElement(parent);
        }
        return baseElement;
    }


    // A loop, not FirstOrDefault with a lambda capturing the name: GetVariableRecursive runs for every
    // VariableReferences list of a state applied at run time (#8218). Unlike ElementSave.GetInstance this
    // returns the first match and matches a null name, as the FirstOrDefault it replaces did.
    private static InstanceSave? FirstInstanceNamed(ElementSave element, string? instanceName)
    {
        List<InstanceSave> instances = element.Instances;
        for (int i = 0; i < instances.Count; i++)
        {
            if (instances[i].Name == instanceName)
            {
                return instances[i];
            }
        }
        return null;
    }

    /// <summary>
    /// Returns the first instance of an existing VariableSave recursively. Returns null if not found.
    /// </summary>
    /// <param name="stateSave">The possible state that contains the variable.
    /// If it doesn't, then the code will recursively go to base types.</param>
    /// <param name="variableName"></param>
    /// <returns></returns>
    public static VariableSave? GetVariableRecursive(this StateSave stateSave, string variableName)
    {
        VariableSave? variableSave = stateSave.GetVariableSave(variableName);

        if (variableSave == null)
        {
            // 1. Go to the default state if it's not a default
            bool shouldGoToDefaultState = false;
            // 2. Go to the base type if the variable is on the container itself, or if the instance is DefinedByBase
            bool shouldGoToBaseType = false;
            // 3. Go to the instance if it's on an instance and we're not going to the default state or base type
            bool shouldGoToInstanceComponent = false;

            // Is this thing the default?
            ElementSave? elementContainingState = stateSave.ParentContainer;

            if (elementContainingState != null)
            {
                if (stateSave != elementContainingState.DefaultState)
                {
                    shouldGoToDefaultState = true;
                }

                var isVariableOnInstance = variableName.Contains('.');
                InstanceSave? instance = null;
                bool canGoToBase = false;

                var hasBaseType = !string.IsNullOrEmpty(elementContainingState.BaseType);
                var isVariableDefinedOnThisInheritanceLevel = false;

                var instanceName = VariableSave.GetSourceObject(variableName);
                instance = FirstInstanceNamed(elementContainingState, instanceName);

                if (isVariableOnInstance && hasBaseType)
                {
                    if (instance != null && instance.DefinedByBase == false)
                    {
                        isVariableDefinedOnThisInheritanceLevel = true;
                    }
                }
                else if (!hasBaseType)
                {
                    isVariableDefinedOnThisInheritanceLevel = true;
                }

                canGoToBase = isVariableOnInstance == false ||
                    isVariableDefinedOnThisInheritanceLevel == false;

                if (!shouldGoToDefaultState)
                {
                    shouldGoToBaseType = canGoToBase;
                }

                if (!shouldGoToDefaultState && !shouldGoToBaseType)
                {
                    shouldGoToInstanceComponent = isVariableOnInstance;
                }


                if (shouldGoToDefaultState)
                {
                    variableSave = elementContainingState.DefaultState!.GetVariableSave(variableName);
                    if (variableSave == null)
                    {
                        shouldGoToBaseType = canGoToBase;
                    }
                }

                if (shouldGoToBaseType)
                {
                    var baseElement = ObjectFinder.Self.GetBaseElement(elementContainingState);

                    if (baseElement != null)
                    {
                        variableSave = baseElement.DefaultState!.GetVariableRecursive(variableName);
                    }
                }
                else if (shouldGoToInstanceComponent)
                {
                    ElementSave? instanceElement = null;
                    if (instance != null)
                    {
                        instanceElement = ObjectFinder.Self.GetElementSave(instance);
                    }

                    if (instanceElement != null)
                    {
                        variableSave = instanceElement.DefaultState!.GetVariableRecursive(VariableSave.GetRootName(variableName));
                    }
                }

            }
        }

        return variableSave;
    }

    public static VariableListSave? GetVariableListRecursive(this StateSave stateSave, string variableName)
    {
        VariableListSave? variableListSave = stateSave.GetVariableListSave(variableName);

        if (variableListSave == null)
        {
            ElementSave? elementContainingState = stateSave.ParentContainer;

            // Most-specific-wins: if the variable is on an instance and the
            // instance has a categorized state set in this state (e.g.
            // TextInstance.TextCategoryState = "H1"), and that state on the
            // instance's BaseType has the list, prefer it over the containing
            // element's BaseType chain. This mirrors the precedence
            // GetValueRecursive already applies for scalar Variables and lets
            // VariableReferences cascade through categorized states.
            if (elementContainingState != null && variableName.Contains('.'))
            {
                var sourceObjectName = VariableSave.GetSourceObject(variableName);
                InstanceSave? instanceForStateWalk = FirstInstanceNamed(elementContainingState, sourceObjectName);
                if (instanceForStateWalk != null)
                {
                    var instanceType = ObjectFinder.Self.GetElementSave(instanceForStateWalk);
                    if (instanceType != null)
                    {
                        var nameInBase = VariableSave.GetRootName(variableName);
                        for (int i = 0; i < stateSave.Variables.Count; i++)
                        {
                            var instanceStateVariable = stateSave.Variables[i];
                            if (instanceStateVariable.SourceObject == sourceObjectName &&
                                instanceStateVariable.SetsValue &&
                                // check this last since it's the slowest:
                                instanceStateVariable.IsState(elementContainingState))
                            {
                                // GetStateSaveRecursively walks the instance type's BaseType
                                // chain so categories inherited from a base component are found.
                                var matchingState = instanceType.GetStateSaveRecursively(
                                    (string?)instanceStateVariable.Value);
                                if (matchingState != null)
                                {
                                    variableListSave = matchingState.GetVariableListRecursive(nameInBase);
                                    if (variableListSave != null) break;
                                }
                            }
                        }
                    }
                }

                if (variableListSave != null)
                {
                    return variableListSave;
                }
            }

            // 1. Go to the default state if it's not a default
            bool shouldGoToDefaultState = false;
            // 2. Go to the base type if the variable is on the container itself, or if the instance is DefinedByBase
            bool shouldGoToBaseType = false;
            // 3. Go to the instance if it's on an instance and we're not going to the default state or base type
            bool shouldGoToInstanceComponent = false;



            if (elementContainingState != null)
            {
                if (stateSave != elementContainingState.DefaultState)
                {
                    shouldGoToDefaultState = true;
                }

                var isVariableOnInstance = variableName.Contains('.');
                InstanceSave? instance = null;
                bool canGoToBase = false;


                var hasBaseType = !string.IsNullOrEmpty(elementContainingState.BaseType);
                var isVariableDefinedOnThisInheritanceLevel = false;

                var instanceName = VariableSave.GetSourceObject(variableName);
                instance = FirstInstanceNamed(elementContainingState, instanceName);

                if (isVariableOnInstance && hasBaseType)
                {
                    if (instance != null && instance.DefinedByBase == false)
                    {
                        isVariableDefinedOnThisInheritanceLevel = true;
                    }
                }
                else if (!hasBaseType)
                {
                    isVariableDefinedOnThisInheritanceLevel = true;
                }

                canGoToBase = isVariableOnInstance == false ||
                    isVariableDefinedOnThisInheritanceLevel == false;

                if (!shouldGoToDefaultState)
                {
                    shouldGoToBaseType = canGoToBase;
                }

                if (!shouldGoToDefaultState && !shouldGoToBaseType)
                {
                    shouldGoToInstanceComponent = isVariableOnInstance;
                }



                if (shouldGoToDefaultState)
                {
                    variableListSave = elementContainingState.DefaultState!.GetVariableListSave(variableName);
                    if (variableListSave == null)
                    {
                        shouldGoToBaseType = canGoToBase;
                    }
                }


                if (shouldGoToBaseType)
                {
                    var baseElement = ObjectFinder.Self.GetBaseElement(elementContainingState);

                    if (baseElement != null)
                    {
                        variableListSave = baseElement.DefaultState!.GetVariableListRecursive(variableName);
                    }
                }
                else if (shouldGoToInstanceComponent)
                {
                    ElementSave? instanceType = null;
                    if (instance != null)
                    {
                        instanceType = ObjectFinder.Self.GetElementSave(instance);
                    }

                    if (instanceType != null)
                    {
                        var nameInBase = VariableSave.GetRootName(variableName);
                        var wasFound = false;
                        for (int i = 0; i < stateSave.Variables.Count; i++)
                        //foreach (var instanceStateVariable in statesSetOnThisInstance)
                        {
                            var instanceStateVariable = stateSave.Variables[i];
                            if (instanceStateVariable.SourceObject == instanceName && instanceStateVariable.SetsValue &&
                                // check this last since it's the slowest:
                                instanceStateVariable.IsState(elementContainingState))
                            {
                                var matchingState = instanceType.GetStateSaveRecursively(
                                    (string?)instanceStateVariable.Value);

                                if (matchingState != null)
                                {
                                    variableListSave = matchingState.GetVariableListRecursive(nameInBase);
                                    wasFound = variableListSave != null;
                                    if (wasFound)
                                    {
                                        break;
                                    }
                                }
                            }
                        }

                        if (!wasFound)
                        {
                            variableListSave = instanceType.DefaultState!.GetVariableListRecursive(nameInBase);
                        }
                    }
                }
            }
        }
        return variableListSave;
    }




    /// <summary>
    /// Sets the value on the argument instance save, determining internally if it is a VariableSave or VariableListSave.
    /// </summary>
    /// <param name="stateSave">The StateSave which contains the variable, or which will be given the new variable.</param>
    /// <param name="variableName">The name of the variable</param>
    /// <param name="value">The value of the variable</param>
    /// <param name="instanceSave">The instance modified by the variable.</param>
    /// <param name="variableType">The type of the variable. If this is a VariableList, then the type of the items inside the list (like int)</param>
    public static void SetValue(this StateSave stateSave, string variableName, object? value,
        InstanceSave? instanceSave = null, string? variableType = null)
    {
        bool isReservedName = TrySetReservedValues(stateSave, variableName, value, instanceSave);


        if (!isReservedName)
        {
            VariableSave? variableSave = stateSave.GetVariableSave(variableName);
            var coreVariableDefinition = stateSave.GetVariableRecursive(variableName);
            VariableSave? rootVariable = null;
            var element = instanceSave?.ParentContainer ?? stateSave.ParentContainer;
            if (element != null)
            {
                rootVariable = ObjectFinder.Self.GetRootVariable(variableName, element);
            }

            if (rootVariable == null && instanceSave != null && stateSave.ParentContainer != null)
            {
                // The state's element can derive from the instance's and have saved the shader parameter entry.
                rootVariable = ObjectFinder.Self.GetRootVariable(variableName, instanceSave, stateSave.ParentContainer);
            }

            string? exposedVariableSourceName = null;
            if (!string.IsNullOrEmpty(coreVariableDefinition?.ExposedAsName) && instanceSave == null)
            {
                exposedVariableSourceName = coreVariableDefinition.Name;
            }
            bool isFile = DetermineIfIsFile(stateSave, variableName, instanceSave, variableSave);

            // Every route that writes a file reference (picker, drop-down, typed value, canvas drop,
            // gumcli) lands here, so store it the one way a project spells paths. A project that was
            // never saved has no file name, so an absolute path stays absolute.
            if (isFile && value is string fileValue)
            {
                string? projectDirectory = ObjectFinder.Self.GumProjectSave?.FullFileName is { Length: > 0 } projectFileName
                    ? FileManager.GetDirectory(projectFileName)
                    : null;
                value = FileManager.ToStoredFilePath(fileValue, projectDirectory);
            }

            if (value is IList valueAsList)
            {
                // This should already be the type
                // in the list like "int" and not "List<int>"
                string? typeInList = variableType;

                stateSave.AssignVariableListSave(variableName, valueAsList, instanceSave, typeInList);
            }
            else
            {

                variableSave = stateSave.AssignVariableSave(variableName, value, instanceSave, variableType, rootVariable?.Value);

                variableSave.IsFont = rootVariable?.IsFont == true;
                variableSave.IsFile = isFile;

                // Only a definition saved by a shader parameter row carries the marker.
                if (string.IsNullOrEmpty(variableSave.ShaderParameter)
                    && global::RenderingLibrary.Graphics.ShaderParameterMarker.TryParse(rootVariable?.ShaderParameter, out global::RenderingLibrary.Graphics.ShaderParameterMarker marker))
                {
                    variableSave.ShaderParameter = marker.Format();
                }

                if (!string.IsNullOrEmpty(exposedVariableSourceName))
                {
                    variableSave.ExposedAsName = variableName;
                    variableSave.Name = exposedVariableSourceName;
                }

                stateSave.SortVariablesByName();
            }
        }

    }

    private static bool DetermineIfIsFile(StateSave stateSave, string variableName, InstanceSave? instanceSave, VariableSave? variableSave)
    {
        bool isFile = false;

        // Why might instanceSave be null?
        // The reason is because StateSaves
        // are used both for actual game data
        // as well as temporary variable containers.
        // If a StateSave is a temporary container then
        // instanceSave may (probably will be) null.
        if (instanceSave != null)
        {
            VariableSave temp = variableSave ?? new VariableSave { Name = variableName };
            isFile = temp.GetIsFileFromRoot(instanceSave);
        }
        else
        {
            VariableSave temp = variableSave ?? new VariableSave { Name = variableName };
            if (stateSave.ParentContainer != null)
            {
                isFile = temp.GetIsFileFromRoot(stateSave.ParentContainer);
            }
        }

        return isFile;
    }

    private static bool TrySetReservedValues(StateSave stateSave, string variableName, object? value, InstanceSave? instanceSave)
    {
        bool isReservedName = false;

        // Check for reserved names. Like StateSave.GetValue, these only apply when the state
        // belongs to an element; a detached state stores them as ordinary variables.
        if (variableName == "Name" && stateSave.ParentContainer != null)
        {
            stateSave.ParentContainer.Name = (value as string)!;
            isReservedName = true;
        }
        else if (variableName == "BaseType" && stateSave.ParentContainer != null)
        {
            if(value?.ToString() == string.Empty)
            {
                stateSave.ParentContainer.BaseType = null;
            }
            else
            {
                stateSave.ParentContainer.BaseType = value?.ToString();
            }
            isReservedName = true; // don't do anything
        }

        if (StringFunctions.ContainsNoAlloc(variableName, '.'))
        {
            string instanceName = variableName.Substring(0, variableName.IndexOf('.'));

            // The caller may pass only the qualified name, so find the instance it names.
            instanceSave ??= stateSave.ParentContainer?.GetInstance(instanceName);

            // This is a variable on an instance
            if (instanceSave == null)
            {
                // No instance to set it on, so like StateSave.GetValue, treat it as an ordinary variable.
            }
            else if (variableName.EndsWith(".Name"))
            {
                instanceSave.Name = (string)value!;
                isReservedName = true;
            }
            else if (variableName.EndsWith(".BaseType"))
            {
                instanceSave.BaseType = value!.ToString()!;
                isReservedName = true;
            }
            else if (variableName.EndsWith(".Locked"))
            {
                instanceSave.Locked = (bool)value!;
                isReservedName = true;
            }
            else if (variableName.EndsWith(".IsSlot"))
            {
                instanceSave.IsSlot = (bool)value!;
                isReservedName = true;
            }
        }
        return isReservedName;
    }


    private static void AssignVariableListSave(this StateSave stateSave, string variableName, IList value, InstanceSave? instanceSave, string? typeInList = null)
    {
        VariableListSave? variableListSave = stateSave.GetVariableListSave(variableName);

        if (variableListSave == null)
        {
            if (value is List<string>)
            {
                variableListSave = new VariableListSave<string>();
            }
            else if (value is List<System.Numerics.Vector2>)
            {
                variableListSave = new VariableListSave<System.Numerics.Vector2>();
            }
            else
            {
                throw new NotImplementedException($"Error setting List value to type {value?.GetType()} - need to add explicit support for this type");
            }
            variableListSave.Type = typeInList ?? "string";

            variableListSave.Name = variableName;

            //if (instanceSave != null)
            //{
            //    variableListSave.SourceObject = instanceSave.Name;
            //}

            stateSave.VariableLists.Add(variableListSave);
        }

        // See comments in AssignVariableSave about why we do this outside of the above if-statement.

        if (StringFunctions.ContainsNoAlloc(variableName, '.'))
        {
            string rootName = variableListSave.Name.Substring(variableListSave.Name.IndexOf('.') + 1);

            string sourceObjectName = variableListSave.Name.Substring(0, variableListSave.Name.IndexOf('.'));

            if (instanceSave == null && stateSave.ParentContainer != null)
            {
                instanceSave = stateSave.ParentContainer.GetInstance(sourceObjectName);
            }
            if (instanceSave != null)
            {
                // The root standard element is missing when the instance's base type is not in the project.
                VariableListSave? baseVariableListSave = ObjectFinder.Self.GetRootStandardElementSave(instanceSave)?.DefaultState!.GetVariableListSave(rootName);
                variableListSave.IsFile = baseVariableListSave?.IsFile == true;
            }
            variableListSave.Name = variableName;
        }

        // Don't assign the actual reference. Doing so may result in an element instance
        // sharing the same IList reference as the StandardElement:
        //variableListSave.ValueAsIList = value as IList;
        variableListSave.ValueAsIList.Clear();
        foreach(var item in value)
        {
            variableListSave.ValueAsIList.Add(item);
        }
    }

    /// <summary>
    /// Assigns a value to a variable.  If the variable doesn't exist then the variable is instantiated, then the value is assigned.
    /// </summary>
    /// <param name="stateSave">The StateSave that contains the variable.  The variable will be added to this StateSave if it doesn't exist.</param>
    /// <param name="variableName">The name of the variable to look for.</param>
    /// <param name="value">The value to assign to the variable.</param>
    /// <param name="instanceSave">The instance that owns this variable.  This may be null.</param>
    /// <param name="variableType">The type of the variable.  This is only needed if the value is null.</param>
    /// <param name="rootDefaultValue">The root definition's value, which tells whether a null means "inherit" (see <see cref="VariableSave.AssignValue"/>).</param>
    private static VariableSave AssignVariableSave(this StateSave stateSave, string variableName, object? value,
        InstanceSave? instanceSave, string? variableType, object? rootDefaultValue)
    {
        // Not a reserved variable, so use the State's variables
        VariableSave? variableSave = stateSave.GetVariableSave(variableName);

        if (variableSave == null)
        {
            variableSave = new VariableSave();

            // If the variableType is not null, give it priority
            if (!string.IsNullOrEmpty(variableType))
            {
                variableSave.Type = variableType;
            }

            else if (value is bool)
            {
                variableSave.Type = "bool";
            }
            else if (value is bool?)
            {
                variableSave.Type = "bool?";
            }
            else if (value is float)
            {
                variableSave.Type = "float";
            }
            else if (value is float?)
            {
                variableSave.Type = "float?";
            }
            else if (value is decimal)
            {
                variableSave.Type = "decimal";
            }
            else if (value is decimal?)
            {
                variableSave.Type = "decimal?";
            }
            else if (value is int)
            {
                variableSave.Type = "int";
            }
            else if (value is int?)
            {
                variableSave.Type = "int?";
            }
            // account for enums
            else if (value is string)
            {
                variableSave.Type = "string";
            }
            else if (value == null)
            {
                // variableType is null or empty here, and a null Type is kept as-is (see StateSave.SetValue).
                variableSave.Type = variableType!;
            }
            else
            {
                variableSave.Type = value.GetType().ToString();
            }


            variableSave.Name = variableName;

            stateSave.Variables.Add(variableSave);
        }




        // There seems to be
        // two ways to indicate
        // that a variable has a
        // source object.  One is
        // to pass a InstanceSave to
        // this method, another is to
        // include a '.' in the name.  If
        // an instanceSave is passed, then
        // a dot MUST be present.  I don't think
        // we allow a dot to exist without a variable
        // representing a variable on an instance save,
        // so I'm not sure why we even require an InstanceSave.
        // Also, it seems like code (especially plugins) may not
        // know to pass an InstanceSave and may assume that the dot
        // is all that's needed.  If so, we shouldn't be strict and require
        // a non-null InstanceSave.  
        //if (instanceSave != null)
        // Update:  We used to only check this when first creating a Variable, but
        // there's no harm in forcing the source object.  Let's do that.
        // Update:  Turns out we do need the instance so that we can get the base type
        // to find out if the variable IsFile or not.  If the InstanceSave is null, but 
        // we have a sourceObjectName that we determine by the presence of a dot, then let's
        // try to find the InstanceSave
        if (StringFunctions.ContainsNoAlloc(variableName, '.'))
        {
            string rootName = variableSave.Name.Substring(variableSave.Name.IndexOf('.') + 1);
            string sourceObjectName = variableSave.Name.Substring(0, variableSave.Name.IndexOf('.'));

            if (instanceSave == null && stateSave.ParentContainer != null)
            {
                instanceSave = stateSave.ParentContainer.GetInstance(sourceObjectName);
            }

            //ElementSave baseElement = ObjectFinder.Self.GetRootStandardElementSave(instanceSave);

            //VariableSave baseVariableSave = baseElement.DefaultState.GetVariableSave(rootName);
            if (instanceSave != null)
            {
                // can we get this from the base element?
                var instanceBase = ObjectFinder.Self.GetElementSave(instanceSave);
                bool found = false;

                if (instanceBase != null)
                {
                    VariableSave? baseVariableSave = instanceBase.DefaultState!.Variables.FirstOrDefault(item => item.ExposedAsName == rootName || item.Name == rootName);
                    if (baseVariableSave != null)
                    {
                        variableSave.IsFile = baseVariableSave.IsFile;
                        found = true;
                    }
                }

                if (!found)
                {
                    // The root standard element is missing when the instance's base type is not in the project.
                    VariableSave? baseVariableSave = ObjectFinder.Self.GetRootStandardElementSave(instanceSave)?.DefaultState!.GetVariableSave(rootName);
                    if (baseVariableSave != null)
                    {
                        variableSave.IsFile = baseVariableSave.IsFile;
                    }
                }

            }
        }

        if(!string.IsNullOrEmpty(variableType))
        {
            variableSave.Type = variableType;
        }
        variableSave.AssignValue(value, knownValue: rootDefaultValue);
        return variableSave;
    }

    public static StateSave Clone(this StateSave whatToClone)
    {
        return whatToClone.Clone<StateSave>();

    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "T is always StateSave (no subclasses exist), which GumCommon's ILLink.Descriptors.xml preserves in full (preserve=\"all\").")]
    [UnconditionalSuppressMessage("AOT", "IL3050",
        Justification = "XmlSerializer falls back to reflection-only serialization when dynamic code is unsupported (Native AOT), so no code is generated at runtime; the IL2026 suppression above covers the trimming side.")]
    public static T Clone<T>(this StateSave whatToClone) where T : StateSave
    {
        T toReturn = FileManager.CloneSaveObjectCast<StateSave, T>(whatToClone);

        toReturn.Variables.Clear();
        foreach (VariableSave vs in whatToClone.Variables)
        {
            toReturn.Variables.Add(vs.Clone());
        }



        // do we also want to clone VariableSaveLists?  Not sure at this point

        return toReturn;

    }



    public static void ConvertEnumerationValuesToInts(this StateSave stateSave)
    {
        foreach (VariableSave variable in stateSave.Variables)
        {
            variable.ConvertEnumerationValuesToInts();
        }
    }

    public static void FixEnumerations(this StateSave stateSave)
    {
        foreach (VariableSave variable in stateSave.Variables)
        {
            variable.FixEnumerations();
        }

        // Do w want to fix enums here?
        //foreach (VariableListSave variableList in otherStateSave.VariableLists)
        //{
        //    stateSave.VariableLists.Add(FileManager.CloneSaveObject(variableList));
        //}


    }
    // I wrote this for animation but it turns out it isn't going to work how I expected
    //public static StateSave CombineBaseValuesAndClone(this StateSave stateSave)
    //{
    //    StateSave cloned = new StateSave();

    //    if (stateSave.ParentContainer == null)
    //    {
    //        // This thing doesn't have a parent container so we have no idea how to get the default and follow inheritance
    //        cloned = stateSave.Clone();
    //    }
    //    else
    //    {
    //        ElementSave parent = stateSave.ParentContainer;
    //        if (parent.DefaultState == stateSave)
    //        {
    //            if (string.IsNullOrEmpty(parent.BaseType))
    //            {
    //                cloned = stateSave.Clone();
    //            }
    //            else
    //            {
    //                ElementSave baseOfParent = ObjectFinder.Self.GetElementSave(parent.BaseType);

    //                if (baseOfParent == null)
    //                {
    //                    cloned = stateSave.Clone();
    //                }
    //                else
    //                {
    //                    cloned = baseOfParent.DefaultState.CombineBaseValuesAndClone();

    //                    cloned.MergeIntoThis(stateSave);

    //                }
    //            }
    //        }
    //        else
    //        {
    //            cloned = parent.DefaultState.CombineBaseValuesAndClone();

    //            cloned.MergeIntoThis(stateSave);
    //        }
    //    }


    //    return cloned;

    //}

    /// <summary>
    /// Merges two states into a list of VariableSaveValues. This is an efficient way to perform state interpolation.
    /// </summary>
    /// <param name="firstState">The first state.</param>
    /// <param name="secondState">The second state.</param>
    /// <param name="secondRatio">The ratio of the second state. This value should be between 0 and 1.</param>
    /// <param name="mergedValues">The resulting values.</param>
    /// <exception cref="ArgumentNullException">If either of the argument states are null.</exception>
    public static void Merge(StateSave firstState, StateSave secondState, float secondRatio, List<VariableSaveValues> mergedValues)
    {
#if FULL_DIAGNOSTICS
        if (firstState == null || secondState == null)
        {
            throw new ArgumentNullException("States must not be null");
        }
#endif

        foreach (var secondVariable in secondState.Variables)
        {
            object? secondValue = secondVariable.Value;

            VariableSave? firstVariable = firstState.GetVariableSave(secondVariable.Name);

            // If this variable doesn't have a value, or if the variable doesn't set the variable
            // then we need to go recursive to see what the value is:
            bool needsValueFromBase = firstVariable == null || firstVariable.SetsValue == false;
            bool setsValue = secondVariable.SetsValue;

            object? firstValue = null;

            if (firstVariable == null)
            {
                firstValue = secondVariable.Value;

                // Get the value recursively before adding it to the list
                if (needsValueFromBase)
                {
                    var variableOnThis = firstState.GetVariableSave(secondVariable.Name);
                    if (variableOnThis != null)
                    {
                        setsValue |= variableOnThis.SetsValue;
                    }

                    firstValue = firstState.GetValueRecursive(secondVariable.Name);
                }
            }
            else
            {
                firstValue = firstVariable.Value;
            }

            if (setsValue)
            {
                object? interpolated = GetValueConsideringInterpolation(firstValue, secondValue, secondRatio);

                VariableSaveValues value = new VariableSaveValues();
                value.Name = secondVariable.Name;
                value.Value = interpolated;

                mergedValues.Add(value);
            }
        }

        // todo:  Handle lists?



    }

    private static readonly Func<VariableSave, VariableSave> CloneVariable = variable => variable.Clone();

    public static void MergeIntoThis(this StateSave thisState, StateSave other, float otherRatio = 1)
    {
        thisState.MergeIntoThis(other, otherRatio, CloneVariable);
    }

    /// <summary>
    /// Merges like <see cref="MergeIntoThis(StateSave, StateSave, float)"/>, but gets the variable it adds for a
    /// variable that <paramref name="thisState"/> lacks from <paramref name="createVariable"/> (which receives the
    /// other state's variable) instead of cloning it, so a caller that rewrites one state every tick can reuse
    /// variable objects.
    /// </summary>
    internal static void MergeIntoThis(this StateSave thisState, StateSave other, float otherRatio, Func<VariableSave, VariableSave> createVariable)
    {
#if FULL_DIAGNOSTICS
        if (other == null)
        {
            throw new ArgumentNullException("other Statesave is null and it shouldn't be");
        }
#endif

        foreach (var variableSave in other.Variables)
        {
            // The first will use its default if one doesn't exist
            VariableSave? whatToSet = thisState.GetVariableSave(variableSave.Name);

            // If this variable doesn't have a value, or if the variable doesn't set the variable
            // then we need to go recursive to see what the value is:
            bool needsValueFromBase = whatToSet == null || whatToSet.SetsValue == false;
            bool setsValue = variableSave.SetsValue;


            if (whatToSet == null)
            {
                whatToSet = createVariable(variableSave);

                // Get the value recursively before adding it to the list
                if (needsValueFromBase)
                {
                    var variableOnThis = thisState.GetVariableSave(variableSave.Name);
                    if (variableOnThis != null)
                    {
                        setsValue |= variableOnThis.SetsValue;
                    }
                    whatToSet.Value = thisState.GetValueRecursive(variableSave.Name);
                }

                thisState.Variables.Add(whatToSet);
            }


            whatToSet.SetsValue = setsValue;

            // A variable that sets a value but has none (such as a custom float never given a value) would
            // otherwise make the interpolation jump straight to the other value. Start from what it inherits,
            // or zero for a number.
            object? startingValue = whatToSet.Value;
            if (startingValue == null && variableSave.Value != null)
            {
                StateSave? defaultStateOfOwner = thisState.ParentContainer?.DefaultState;
                object? inheritedValue = defaultStateOfOwner != null && defaultStateOfOwner != thisState
                    ? defaultStateOfOwner.GetValueRecursive(variableSave.Name)
                    : null;
                startingValue = inheritedValue ?? GetZeroOfNumericType(variableSave.Value);
            }
            whatToSet.Value = GetValueConsideringInterpolation(startingValue, variableSave.Value, otherRatio);
        }

        // todo:  Handle lists?

    }

    public static void AddIntoThis(this StateSave thisState, StateSave other)
    {
        foreach (var variableSave in other.Variables)
        {
            // The first will use its default if one doesn't exist
            VariableSave? whatToSet = thisState.GetVariableSave(variableSave.Name);

            if (whatToSet != null && (whatToSet.SetsValue || variableSave.SetsValue))
            {
                whatToSet.SetsValue = true;
                whatToSet.Value = AddValue(whatToSet, variableSave);

            }
        }

        // todo:  Handle lists?

    }

    public static void SubtractFromThis(this StateSave thisState, StateSave other)
    {
        foreach (var variableSave in other.Variables)
        {
            // The first will use its default if one doesn't exist
            VariableSave? whatToSet = thisState.GetVariableSave(variableSave.Name);

            if (whatToSet != null && (whatToSet.SetsValue || variableSave.SetsValue))
            {
                whatToSet.SetsValue = true;
                whatToSet.Value = SubtractValue(whatToSet, variableSave);

            }
        }

        // todo:  Handle lists?

    }

    private static object? SubtractValue(VariableSave minuend, VariableSave subtrahend)
    {
        if (minuend.Value == null || subtrahend.Value == null)
        {
            return subtrahend.Value;
        }
        else if (minuend.Value is float && subtrahend.Value is float)
        {
            return (float)minuend.Value - (float)subtrahend.Value;
        }
        else if (minuend.Value is double && subtrahend.Value is double)
        {
            return (double)minuend.Value - (double)subtrahend.Value;
        }
        else if (minuend.Value is int)
        {
            return (int)minuend.Value - (int)subtrahend.Value;
        }
        else
        {
            // Values that can't be subtracted (bool, string, enums) keep the value being subtracted from.
            // Returning the subtrahend would, in a relative animation (end - start), yield the start value.
            return minuend.Value;
        }
    }

    private static object? AddValue(VariableSave augend, VariableSave addend)
    {
        if (augend.Value == null || addend.Value == null)
        {
            return addend.Value;
        }
        else if (augend.Value is float && addend.Value is float)
        {
            return (float)augend.Value + (float)addend.Value;
        }
        else if (augend.Value is double && addend.Value is double)
        {
            return (double)augend.Value + (double)addend.Value;
        }
        else if (augend.Value is int)
        {
            return (int)augend.Value + (int)addend.Value;
        }
        else
        {
            // Non-numeric values can't be added; the addend (for relative animations, the end-start
            // difference, which holds the end value) wins.
            return addend.Value;
        }
    }

    /// <summary>
    /// Returns a value that is the interpolation between the first and second values if the value is cast as an object. The value must ultimately be a numeric value.
    /// </summary>
    /// <param name="firstValue">The first value as a numeric value.</param>
    /// <param name="secondValue">The second value as a numeric value.</param>
    /// <param name="interpolationValue">A value between 0 and 1. A value of 0 returns the firstValue. A value of 1 returns the second value.</param>
    /// <returns>The resulting interpolated value, matching the type of the arguments.</returns>
    // Boxed once: a box is never changed, and this runs for each variable of every tick of a playing animation.
    private static readonly object BoxedZeroFloat = 0f;
    private static readonly object BoxedZeroDouble = 0.0;
    private static readonly object BoxedZeroInt = 0;

    private static object? GetZeroOfNumericType(object value)
    {
        if (value is float) return BoxedZeroFloat;
        if (value is double) return BoxedZeroDouble;
        if (value is int) return BoxedZeroInt;
        return null;
    }

    public static object? GetValueConsideringInterpolation(object? firstValue, object? secondValue, float interpolationValue)
    {
        if (firstValue == null || secondValue == null)
        {
            return secondValue;
        }
        else if (firstValue is float && secondValue is float)
        {
            float firstFloat = (float)firstValue;
            float secondFloat = (float)secondValue;

            return firstFloat + (secondFloat - firstFloat) * interpolationValue;
        }
        else if (firstValue is double && secondValue is double)
        {
            double firstFloat = (double)firstValue;
            double secondFloat = (double)secondValue;

            return firstFloat + (secondFloat - firstFloat) * interpolationValue;
        }

        else if (firstValue is int)
        {
            int firstFloat = (int)firstValue;
            int secondFloat = (int)secondValue;

            return (int)(.5f + firstFloat + (secondFloat - firstFloat) * interpolationValue);
        }
        if(firstValue is bool && secondValue is bool)
        {
            return interpolationValue >= 1 ? secondValue : firstValue;
        }
        else
        {
            return secondValue;
        }
    }



    public static void RemoveValue(this StateSave stateSave, string variableName)
    {
        var variableSave = stateSave.GetVariableSave(variableName);
        if (variableSave != null)
        {
            stateSave.Variables.Remove(variableSave);
        }
    }
}
