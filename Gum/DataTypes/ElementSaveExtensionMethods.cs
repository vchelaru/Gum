using System;
using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes.Variables;
using Gum.Managers;
using ToolsUtilities;

namespace Gum.DataTypes
{
    public class VariableSaveSorter : IComparer<VariableSave>
    {
        private List<VariableSave> _listOrderToMatch = new List<VariableSave>();
        private Dictionary<string, int> _firstIndexByName = new Dictionary<string, int>();

        /// <summary>
        /// The list whose order is matched. Setting it snapshots name-to-first-index once, so
        /// later changes to the list (including sorting it in place) do not change the keys.
        /// </summary>
        public List<VariableSave> ListOrderToMatch
        {
            get => _listOrderToMatch;
            set
            {
                _listOrderToMatch = value;
                _firstIndexByName = new Dictionary<string, int>();
                for (int i = 0; i < value.Count; i++)
                {
                    _firstIndexByName.TryAdd(value[i].Name, i);
                }
            }
        }

        public int Compare(VariableSave? x, VariableSave? y)
        {
            System.Diagnostics.Debug.Assert(x != null, "x should not be null");
            System.Diagnostics.Debug.Assert(y != null, "y should not be null");

            int indexOfX = _firstIndexByName.TryGetValue(x.Name, out int ix) ? ix : -1;
            int indexOfY = _firstIndexByName.TryGetValue(y.Name, out int iy) ? iy : -1;

            return indexOfX.CompareTo(indexOfY);
        }

        /// <summary>
        /// Sorts <paramref name="listToSort"/> to match the name order of <paramref name="orderToMatch"/>.
        /// Sorting a list against itself leaves it unchanged, because the keys are snapshotted
        /// before the sort starts.
        /// </summary>
        public static void SortToMatch(List<VariableSave> listToSort, List<VariableSave> orderToMatch)
        {
            listToSort.Sort(new VariableSaveSorter { ListOrderToMatch = orderToMatch });
        }

        public static int IndexOfByName(List<VariableSave> list, string name)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Name == name)
                {
                    return i;
                }
            }
            return -1;

        }
    }


    public static class ElementSaveExtensionMethods
    {
        /// <summary>
        /// Initializes an element after load: ensures a default state, back-fills variables from
        /// <paramref name="defaultState"/>, fixes state-variable types, and initializes instances. Returns
        /// whether anything was changed.
        /// </summary>
        /// <param name="elementSave">The element to initialize.</param>
        /// <param name="defaultState">The default state to back-fill variables from.</param>
        /// <param name="tolerateMissingDefaultStates">Whether a missing default state is allowed.</param>
        /// <param name="modifications">
        /// Optional. When provided, the names of any variables back-filled into the element's default state
        /// are appended, so a caller can report which variables made a freshly-loaded element dirty.
        /// </param>
        public static bool Initialize(this ElementSave elementSave, StateSave? defaultState, bool tolerateMissingDefaultStates = false,
            ICollection<string>? modifications = null)
        {
            bool wasModified = false;

            if (AddAndModifyVariablesAccordingToDefault(elementSave, defaultState, modifications))
            {
                wasModified = true;
            }

            foreach (StateSave state in elementSave.AllStates)
            {
                state.ParentContainer = elementSave;
                // StateSave.Initialize only fixes enumeration in-memory representation and sorts
                // variables - neither is a persisted-content change, so it doesn't feed wasModified.
                state.Initialize();

                FixStateVariableTypes(elementSave, state, ref wasModified, modifications);
            }

            foreach (InstanceSave instance in elementSave.Instances)
            {
                instance.ParentContainer = elementSave;
                instance.Initialize(elementSave, ref wasModified, throwExceptionOnMissing : !tolerateMissingDefaultStates, modifications: modifications);
            }

            return wasModified;
        }

        private static void FixStateVariableTypes(ElementSave elementSave, StateSave state, ref bool wasModified,
            ICollection<string>? modifications = null)
        {
            foreach(var variable in state.Variables.Where(item=>item.Type == "string" && item.Name.Contains("State")))
            {
                string name = variable.Name;

                var withoutState = name.Substring(0, name.Length - "State".Length);

                if(variable.Name == "State")
                {
                    variable.Type = "State";
                    wasModified = true;
                    modifications?.Add($"StateVariableTypeFix:{variable.Name}");
                }
                else if(elementSave.Categories.Any(item=>item.Name == withoutState))
                {
                    variable.Type = withoutState;
                    wasModified = true;
                    modifications?.Add($"StateVariableTypeFix:{variable.Name}");
                }
            }
            // Feb 2, 2022
            // State variables no longer have "State" appended. This was inconsistent at best since different systems resulted in variables with different types.
            // Removing "State" simplifies things. We'll see if this causes problems anywhere...
            foreach(var variable in state.Variables.Where(item => item.Type?.EndsWith("State") == true))
            {
                string name = variable.Type;

                var withoutState = name.Substring(0, name.Length - "State".Length);
                if (elementSave.Categories.Any(item => item.Name == withoutState))
                {
                    variable.Type = withoutState;
                    wasModified = true;
                    modifications?.Add($"StateVariableTypeFix:{variable.Name}");
                }
            }
        }

        private static bool AddAndModifyVariablesAccordingToDefault(ElementSave elementSave, StateSave? defaultState,
            ICollection<string>? modifications = null)
        {
            bool wasModified = false;
            // Use States and not AllStates because we want to make sure we
            // have a default state.
            if (elementSave.States.Count == 0 && defaultState != null)
            {
                StateSave stateToAdd = defaultState.Clone();
                elementSave.States.Add(stateToAdd);
                wasModified = true;
                modifications?.Add("(created default state)");
            }
            else if (elementSave.States.Count != 0 && defaultState != null)
            {
                // Replacing the default state:
                // Update March 16, 2012
                // Used to replace but realized
                // it's better to not replace but
                // instead add variables that are not
                // already there.  That way when the user
                // switches types the old information isn't
                // lost.
                //elementSave.States[0] = replacement;
                StateSave stateForNewType = defaultState.Clone();

                // States is not empty here, so DefaultState is States[0].
                var elementDefaultState = elementSave.DefaultState!;
                foreach (VariableSave variableSave in stateForNewType.Variables)
                {
                    VariableSave? existingVariable = elementDefaultState.GetVariableSave(variableSave.Name);

                    if(existingVariable == null)
                    {
                        // todo - for now we're going to check for variables that may match if we remove their spaces.
                        // Eventually this can go away. 
                        // Added February 2, 2025. Not sure when to remove this, in a few years?
                        existingVariable = elementDefaultState.Variables.FirstOrDefault(item => item.Name.Replace(" ", "") == variableSave.Name);
                    }

                    if (existingVariable == null)
                    {
                        wasModified = true;
                        modifications?.Add(variableSave.Name);
                        elementDefaultState.Variables.Add(variableSave.Clone());
                    }
                    else
                    {

                        // All of these properties are only relevant to the
                        // editor so we don't want to mark the object as modified
                        // when these properties are set.
                        existingVariable.Category = variableSave.Category;
                        existingVariable.CustomTypeConverter = variableSave.CustomTypeConverter;
                        existingVariable.ExcludedValuesForEnum.Clear();
                        existingVariable.ExcludedValuesForEnum.AddRange(variableSave.ExcludedValuesForEnum);

                        // let's fix any values that may be incorrectly set from types
                        if(existingVariable.Type == "float" && existingVariable.Value != null && (existingVariable.Value is float) == false)
                        {
                            float asFloat = 0.0f;
                            try
                            {
                                asFloat = (float)System.Convert.ChangeType(existingVariable.Value, typeof(float));
                            }
                            catch
                            {
                                // do nothing, we'll fall back to 0
                            }

                            existingVariable.Value = asFloat;
                            wasModified = true;
                            modifications?.Add($"FloatValueFix:{existingVariable.Name}");
                        }
                    }
                }

                // We also need to add any VariableListSaves here
                foreach (VariableListSave variableList in stateForNewType.VariableLists)
                {
                    VariableListSave? existingList = elementDefaultState.GetVariableListSave(variableList.Name);

                    if (existingList == null)
                    {
                        wasModified = true;
                        modifications?.Add(variableList.Name);
                        // this type doesn't have this list yet, so let's add it
                        elementDefaultState.VariableLists.Add(variableList.Clone());
                    }
                    else
                    {
                        // See the VariableSave section on why we don't set
                        // wasModified = true here
                        existingList.Category = variableList.Category;

                        // on December 16, 2024 the Polygon class was given a
                        // new "Vector2" type. Old projects do not have this type
                        // so we should check and add it if not:
                        if(existingList.Type != variableList.Type)
                        {
                            existingList.Type = variableList.Type;
                            wasModified = true;
                            modifications?.Add($"VariableListTypeFix:{existingList.Name}");
                        }
                    }
                }

                foreach (var stateSaveCategory in elementSave.Categories)
                {
                    VariableSave? foundVariable = elementDefaultState.Variables.FirstOrDefault(item => item.Name == stateSaveCategory.Name + "State");

                    if (foundVariable == null)
                    {
                        elementDefaultState.Variables.Add(new VariableSave()
                        {
                            Name = stateSaveCategory.Name + "State",
                            Type = "string",
                            Value = null

                        });
                        // This was previously not marking the element as modified even though a new
                        // variable was added, so a category added without a re-save could silently
                        // regenerate this placeholder every load instead of persisting it.
                        wasModified = true;
                        modifications?.Add($"(added {stateSaveCategory.Name}State variable)");
                    }
                }

                VariableSaveSorter.SortToMatch(elementDefaultState.Variables, defaultState.Variables);


            }
            else
            {
                // Let's give it an empty state so that it doesn't cause runtime problems
                // Nevermind, this causes problelms in Gum, and it should be okay to pass a null state here
                //elementSave.States.Add(new StateSave());
            }

            return wasModified;
        }

        public static bool ContainsName(this List<StandardElementSave> list, string name)
        {
            foreach (StandardElementSave ses in list)
            {
                if (ses.Name == name)
                {
                    return true;
                }
            }
            return false;
        }

        public static bool IsOfType(this ElementSave elementSave, string typeToCheck)
        {
            if (elementSave is ComponentSave componentSave)
            {
                return componentSave.IsOfType(typeToCheck);
            }
            else
            {
                return elementSave.Name == typeToCheck;
            }


        }


        public static StateSave? GetStateSaveRecursively(this ElementSave element, string? stateName)
        {
            var foundState = element.AllStates.FirstOrDefault(item => item.Name == stateName);

            if (foundState != null)
            {
                return foundState;
            }

            if (!string.IsNullOrEmpty(element.BaseType))
            {
                var baseElement = ObjectFinder.Self.GetBaseElement(element);

                // The base can be missing from the project (e.g. deleted), which the tool tolerates.
                return baseElement?.GetStateSaveRecursively(stateName);
            }

            return null;
        }

        /// <summary>
        /// The state that setting <paramref name="selectorName"/> (such as "StyleState") to <paramref name="stateName"/>
        /// on this element applies: the one in the category the selector names, taken from the nearest of this element
        /// and its bases that has the category. Another category can have a state of the same name.
        /// </summary>
        /// <returns>
        /// Null when the category has no such state, and when the name is that of an exposed variable, which selects a
        /// state of an inner instance and none of this element.
        /// </returns>
        public static StateSave? GetStateSelectedBy(this ElementSave element, string selectorName, string? stateName)
        {
            if (!VariableSaveExtensionMethods.EndsWithState(selectorName))
            {
                return null;
            }

            StateSaveCategory? category = FindCategoryRecursively(element, selectorName, static (item, selector) =>
                item.Name != null && item.Name.Length == selector.Length - "State".Length &&
                selector.StartsWith(item.Name, StringComparison.Ordinal), out _);
            if (category == null || FindExposedVariable(element, selectorName, out _) != null)
            {
                return null;
            }

            List<StateSave> states = category.States;
            for (int i = 0; i < states.Count; i++)
            {
                if (states[i].Name == stateName)
                {
                    return states[i];
                }
            }
            return null;
        }

        /// <summary>
        /// The variable that <paramref name="element"/> or the nearest of its bases exposes as <paramref name="name"/>, or
        /// null. <paramref name="owner"/> is the element that exposes it. Allocates nothing.
        /// </summary>
        internal static VariableSave? FindExposedVariable(ElementSave element, string name, out ElementSave? owner)
        {
            ElementSave? current = element;
            for (int depth = 0; current != null && depth < MaxBaseTypeDepth; depth++)
            {
                if (current.DefaultState is { } defaultState)
                {
                    List<VariableSave> variables = defaultState.Variables;
                    for (int i = 0; i < variables.Count; i++)
                    {
                        if (variables[i].ExposedAsName == name)
                        {
                            owner = current;
                            return variables[i];
                        }
                    }
                }
                current = GetBaseThatCanExpose(current);
            }
            owner = null;
            return null;
        }

        /// <summary>
        /// The path of the variable that <paramref name="name"/> sets on <paramref name="element"/>, with every exposed name
        /// replaced by the variable behind it: "Card1.TitleHeight" becomes "Card1.Title.Height".
        /// </summary>
        internal static string GetPathBehindExposed(ElementSave element, string name)
        {
            string prefix = "";
            for (int depth = 0; depth < MaxBaseTypeDepth; depth++)
            {
                int dot = name.IndexOf('.');
                if (dot < 0)
                {
                    VariableSave? exposed = FindExposedVariable(element, name, out _);
                    if (exposed == null || string.IsNullOrEmpty(exposed.SourceObject))
                    {
                        break;
                    }
                    name = exposed.Name;
                    dot = name.IndexOf('.');
                }
                InstanceSave? instance = element.GetInstance(name.Substring(0, dot));
                ElementSave? type = instance == null ? null : ObjectFinder.Self.GetElementSave(instance);
                if (type == null)
                {
                    break;
                }
                prefix += name.Substring(0, dot + 1);
                name = name.Substring(dot + 1);
                element = type;
            }
            return prefix + name;
        }

        /// <summary>Whether <paramref name="element"/> or one of its bases exposes any variable.</summary>
        internal static bool ExposesAnyVariable(ElementSave element)
        {
            ElementSave? current = element;
            for (int depth = 0; current != null && depth < MaxBaseTypeDepth; depth++)
            {
                if (current.DefaultState is { } defaultState)
                {
                    List<VariableSave> variables = defaultState.Variables;
                    for (int i = 0; i < variables.Count; i++)
                    {
                        if (variables[i].ExposedAsName != null)
                        {
                            return true;
                        }
                    }
                }
                current = GetBaseThatCanExpose(current);
            }
            return false;
        }

        // A standard element has no instances whose variables it could expose, so its long variable list is not read.
        private static ElementSave? GetBaseThatCanExpose(ElementSave element)
        {
            ElementSave? baseElement = string.IsNullOrEmpty(element.BaseType) ? null : ObjectFinder.Self.GetBaseElement(element);
            return baseElement is StandardElementSave ? null : baseElement;
        }

        public static StateSaveCategory? GetStateSaveCategoryRecursively(this IStateContainer element, Func<StateSaveCategory, bool> condition) =>
            GetStateSaveCategoryRecursively(element, condition, out IStateContainer? _);
        
        public static StateSaveCategory? GetStateSaveCategoryRecursively(this IStateContainer element, string? categoryName) =>
            GetStateSaveCategoryRecursively(element, categoryName, out IStateContainer? _);

        public static StateSaveCategory? GetStateSaveCategoryRecursively(this IStateContainer element, string? categoryName, out IStateContainer? categoryContainer) =>
            FindCategoryRecursively(element, categoryName, static (category, name) => category.Name == name, out categoryContainer);

        /// <returns>
        /// The first category of this element that meets the given <paramref name="condition"/>.
        /// </returns>
        public static StateSaveCategory? GetStateSaveCategoryRecursively(this IStateContainer stateContainer, Func<StateSaveCategory, bool> condition,
            out IStateContainer? foundStateContainer) =>
            FindCategoryRecursively(stateContainer, condition, static (category, match) => match(category), out foundStateContainer);

        // Deeper than any real inheritance chain; a BaseType cycle (A : B, B : A) ends here instead of looping forever.
        internal const int MaxBaseTypeDepth = 256;

        // The match takes its argument separately so the string overload, which IsState calls for every variable of a
        // state applied at run time, passes a static lambda and allocates nothing (#8218).
        private static StateSaveCategory? FindCategoryRecursively<TArg>(IStateContainer element, TArg arg,
            Func<StateSaveCategory, TArg, bool> matches, out IStateContainer? categoryContainer)
        {
            IStateContainer? current = element;
            for (int depth = 0; current != null && depth < MaxBaseTypeDepth; depth++)
            {
                IList<StateSaveCategory> categories = current.Categories;
                for (int i = 0; i < categories.Count; i++)
                {
                    if (matches(categories[i], arg))
                    {
                        categoryContainer = current;
                        return categories[i];
                    }
                }

                current = current is ElementSave elementSave && !string.IsNullOrEmpty(elementSave.BaseType)
                    ? ObjectFinder.Self.GetBaseElement(elementSave)
                    : null;
            }

            categoryContainer = null;
            return null;
        }
    }
}
