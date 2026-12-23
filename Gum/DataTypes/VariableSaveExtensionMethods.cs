using System;
using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes.Variables;
using System.ComponentModel;

using Gum.Managers;
using ToolsUtilities;

namespace Gum.DataTypes
{
    public static class VariableSaveExtensionMethods
    {

        public static Type? GetPrimitiveType(string typeAsString)
        {
            Type? foundType = null;
            switch (typeAsString)
            {
                case "string":
                    foundType = typeof(string);
                    break;
                case "int":
                    foundType = typeof(int);
                    break;
                case "int?":
                    foundType = typeof(int?);
                    break;
                case "float":
                    foundType = typeof(float);
                    break;
                case "float?":
                    foundType = typeof(float?);
                    break;
                case "decimal":
                    foundType = typeof(decimal);
                    break;
                case "decimal?":
                    foundType = typeof(decimal?);
                    break;
                case "bool":
                    foundType = typeof(bool);
                    break;
                case "bool?":
                    foundType = typeof(bool?);
                    break;
            }
            return foundType;
        }

        /// <summary>
        /// Whether applying <paramref name="state"/>, which contains this variable, sets its value at runtime: it sets
        /// a value and either holds one or is an explicit null of a nullable type in a state that is not a standard
        /// element's. Every other null is skipped, so it keeps what an earlier layer or code set. A standard element's
        /// nulls are the baseline a constructed runtime already holds, never an override (#7662). An element's own empty
        /// Parent is skipped too (see <see cref="IsOwnEmptyParent"/>).
        /// </summary>
        public static bool IsAppliedWhenStateApplies(this VariableSave variable, StateSave state) =>
            variable.SetsValue && !IsOwnEmptyParent(variable.Name, variable.Value) && (variable.Value != null ||
                (IsNullableTypeName(variable.Type) && state.ParentContainer is not StandardElementSave));

        /// <summary>
        /// Whether a state's variable is the element's own Parent, not an instance's, with no parent picked. Where the
        /// element sits is up to whatever holds it, so applying the state leaves it there (#9574).
        /// </summary>
        internal static bool IsOwnEmptyParent(string name, object? value) =>
            name == "Parent" && value is string { Length: 0 };

        /// <summary>
        /// Whether this variable is an explicit null of a nullable type ("float?") that sets a value. Applying it
        /// clears the property, unless it belongs to a standard element's state (see
        /// <see cref="IsAppliedWhenStateApplies"/>).
        /// </summary>
        public static bool IsAppliedNull(this VariableSave variable) =>
            variable.SetsValue && variable.Value == null && IsNullableTypeName(variable.Type);

        private static bool IsNullableTypeName(string? type) =>
            type != null && type.Length > 1 && type[type.Length - 1] == '?';

        public static bool IsState(this VariableSave variableSave, ElementSave container)
        {
            ElementSave? throwaway1;
            StateSaveCategory? throwaway2;
            return variableSave.IsState(container, out throwaway1, out throwaway2);
        }

        public static bool IsState(this VariableSave variableSave, ElementSave container, out ElementSave? categoryContainer, out StateSaveCategory? category, bool recursive = true)
        {
            if(container == null)
            {
                throw new ArgumentNullException(nameof(container));
            }
            category = null;
            categoryContainer = null;

            var variableName = variableSave.GetRootName();
            bool endsWithState = EndsWithState(variableName);

            ///////////////Early Out
            if (endsWithState == false && string.IsNullOrEmpty(variableSave.SourceObject))
            {
                return false;
            }
            /////////////End early out

            // what about uncategorized

            string? categoryName = null;

            if (endsWithState)
            {
                categoryName = variableName.Substring(0, variableName.Length - "State".Length);
            }

            if (string.IsNullOrEmpty(variableSave.SourceObject) == false)
            {
                var instanceSave = container.GetInstance(variableSave.SourceObject);

                if (instanceSave != null)
                {
                    var element = ObjectFinder.Self.GetElementSave(instanceSave);

                    if (element != null)
                    {
                        return IsStateOnInstanceElement(variableName, element, scanExposedVariables: true,
                            out categoryContainer, out category, recursive);
                    }
                }
            }
            else
            {
                if (variableName == "State")
                {
                    return true;
                }
                else
                {

                    category = container.GetStateSaveCategoryRecursively(categoryName, out IStateContainer? foundCategoryContainer);
                    categoryContainer = foundCategoryContainer as ElementSave;

                    return category != null;
                }
            }

            return false;
        }



        // Deeper than any real nesting; a component that contains itself and exposes a name through itself ends here.
        private const int MaxExposureDepth = 256;

        // Whether a variable named rootName, set on an instance whose element is instanceElement, is a state.
        // scanExposedVariables false skips looking for an exposed variable of that name; pass it only when neither the
        // element nor a base of it exposes anything. nullNamedCategoryFound, when given, is whether the element (or a base)
        // has a category with a null name; the category outs are then left null for a name not ending in "State".
        internal static bool IsStateOnInstanceElement(string rootName, ElementSave instanceElement, bool scanExposedVariables,
            out ElementSave? categoryContainer, out StateSaveCategory? category, bool recursive, bool? nullNamedCategoryFound = null)
        {
            category = null;
            categoryContainer = null;

            ThrowIfNoDefaultState(instanceElement);

            // An exposed name is a state when the variable behind it is one, which can be exposed in turn by the inner
            // instance's own component.
            for (int depth = 0; scanExposedVariables && recursive; depth++)
            {
                VariableSave? exposed = ElementSaveExtensionMethods.FindExposedVariable(instanceElement, rootName, out ElementSave? owner);
                if (exposed == null || owner == null)
                {
                    break;
                }
                if (string.IsNullOrEmpty(exposed.SourceObject))
                {
                    return exposed.IsState(owner, out categoryContainer, out category);
                }
                InstanceSave? inner = owner.GetInstance(exposed.SourceObject);
                ElementSave? innerElement = inner == null ? null : ObjectFinder.Self.GetElementSave(inner);
                if (innerElement == null || depth == MaxExposureDepth)
                {
                    return false;
                }
                ThrowIfNoDefaultState(innerElement);
                instanceElement = innerElement;
                rootName = exposed.GetRootName();
                nullNamedCategoryFound = null;
            }

            if (rootName == "State")
            {
                categoryContainer = instanceElement;
                return true;
            }

            // A name not ending in "State" looks up a category with a null name, which matches only a category whose
            // Name was set to null. That answer is the same for every such name on the element, so a caller can pass it.
            bool endsWithState = EndsWithState(rootName);
            if (!endsWithState && nullNamedCategoryFound != null)
            {
                return nullNamedCategoryFound.Value;
            }

            string? categoryName = endsWithState ? rootName.Substring(0, rootName.Length - "State".Length) : null;
            category = instanceElement.GetStateSaveCategoryRecursively(categoryName, out IStateContainer? foundCategoryContainer);
            categoryContainer = foundCategoryContainer as ElementSave;
            return category != null;
        }

        private static void ThrowIfNoDefaultState(ElementSave element)
        {
            if (element.DefaultState == null)
            {
                throw new NullReferenceException(
                    $"Could not find a default state for {element} - this happens if the element wasn't initialized, or if its file was not loaded properly.");
            }
        }

        internal static bool EndsWithState(string variableName) =>
            variableName.Length >= 5 &&
            variableName[variableName.Length - 1] == 'e' &&
            variableName[variableName.Length - 2] == 't' &&
            variableName[variableName.Length - 3] == 'a' &&
            variableName[variableName.Length - 4] == 't' &&
            variableName[variableName.Length - 5] == 'S';

        public static bool IsEnumeration(this VariableSave variableSave)
        {
            string type = variableSave.Type;

            switch (type)
            {
                case "string":
                case "int":
                case "int?":
                case "float":
                case "float?":
                case "bool":
                case "Boolean":
                case "bool?":
                case "decimal":
                case "double":
                case "double?":

                    return false;
                    //break;
            }

            return true;
        }

        public static void ConvertEnumerationValuesToInts(this VariableSave variableSave)
        {
            if(variableSave.Value != null)
            {
                switch (variableSave.Type)
                {
                    case "DimensionUnitType":
                    case "Gum.DataTypes.DimensionUnitType":
                    case "VerticalAlignment":
                    case "RenderingLibrary.Graphics.VerticalAlignment":
                    case "HorizontalAlignment":
                    case "RenderingLibrary.Graphics.HorizontalAlignment":
                    case "PositionUnitType":
                    case "Gum.Managers.PositionUnitType":
                    case "GeneralUnitType":
                    case "Gum.Converters.GeneralUnitType":
                    case "Gum.RenderingLibrary.Blend":
                    case "Blend":
                    case "RenderingLibrary.Graphics.ColorOperation":
                    case "ColorOperation":
                    case "Gum.Managers.TextureAddress":
                    case "TextureAddress":
                    case "Gum.Managers.ChildrenLayout":
                    case "ChildrenLayout":
                    case "TextOverflowHorizontalMode":
                    case "TextOverflowVerticalMode":
                    case "RenderingLibrary.Graphics.TextOverflowHorizontalMode":
                    case "RenderingLibrary.Graphics.TextOverflowVerticalMode":
                    case "ClipMode":
                    case "RenderingLibrary.ClipMode":

                        variableSave.Value = (int)variableSave.Value;
                        break;
                }
            }
        }

        public static Func<VariableSave, bool>? CustomFixEnumerations;

        /// <summary>
        /// Converts integer values to their corresponding enumeration values. This should be called
        /// after variable saves are loaded from XML.
        /// </summary>
        /// <param name="variableSave">The VariableSave to fix.</param>
        /// <returns>Whether any changes were made.</returns>
        public static bool FixEnumerations(this VariableSave variableSave)
        {
            bool toReturn = false;
            if(CustomFixEnumerations != null)
            {
                toReturn = CustomFixEnumerations(variableSave);
            }

            if(!toReturn && variableSave.Value != null)
            {
                int valueAsInt = 0;
                var isInt = false;
                if(variableSave.Value is int asInt)
                {
                    isInt = true;
                    valueAsInt = asInt;
                }
                else if(variableSave.Value is long asLong)
                {
                    isInt = true;
                    valueAsInt = (int)asLong;
                }

                if(isInt)
                {
                    // The code above ultimately relies on Gum.Reflection.TypeManager which isn't
                    // available here. variableSave types are not qualified, so this won't work
                    //var type = typeof(VariableSaveExtensionMethods).Assembly.GetType(variableSave.Type);

                    //if(type != null)
                    //{
                    //    Array array = Enum.GetValues(type);
                    //    for (int i = 0; i < array.Length; i++)
                    //    {
                    //        if ((int)array.GetValue(i) == valueAsInt)
                    //        {
                    //            variableSave.Value = array.GetValue(i);
                    //            return true;
                    //        }
                    //    }
                    //}



                    switch (variableSave.Type)
                    {
                        case "DimensionUnitType":
                        case "Gum.DataTypes.DimensionUnitType":
                            variableSave.Value = (Gum.DataTypes.DimensionUnitType)valueAsInt;

                            toReturn = true;
                            break;
                        case "VerticalAlignment":
                        case "RenderingLibrary.Graphics.VerticalAlignment":

                            variableSave.Value = (global::RenderingLibrary.Graphics.VerticalAlignment)valueAsInt;
                            toReturn = true;
                            break;
                        case "HorizontalAlignment":
                        case "RenderingLibrary.Graphics.HorizontalAlignment":
                            variableSave.Value = (global::RenderingLibrary.Graphics.HorizontalAlignment)valueAsInt;
                            toReturn = true;
                            break;
                        case "PositionUnitType":
                        case "Gum.Managers.PositionUnitType":
                            variableSave.Value = (Gum.Managers.PositionUnitType)valueAsInt;
                            toReturn = true;
                            break;
                        case "GeneralUnitType":
                        case "Gum.Converters.GeneralUnitType":
                            variableSave.Value = (Gum.Converters.GeneralUnitType)valueAsInt;
                            toReturn = true;
                            break;

                        case "Gum.RenderingLibrary.Blend":
                        case "Blend":
                            variableSave.Value = (Gum.RenderingLibrary.Blend)valueAsInt;
                            toReturn = true;
                            break;

                        case "RenderingLibrary.Graphics.ColorOperation":
                        case "ColorOperation":
                            variableSave.Value = (global::RenderingLibrary.Graphics.ColorOperation)valueAsInt;
                            toReturn = true;
                            break;

                        case "Gum.Managers.TextureAddress":
                        case "TextureAddress":
                    
                            variableSave.Value = (TextureAddress)valueAsInt;
                            toReturn = true;
                            break;
                        case "Gum.Managers.ChildrenLayout":         
                        case "ChildrenLayout":
                            variableSave.Value = (ChildrenLayout)valueAsInt;
                            toReturn = true;
                            break;
                        case "GradientType":
                        case "RenderingLibrary.Graphics.GradientType":
                            variableSave.Value = (global::RenderingLibrary.Graphics.GradientType)valueAsInt;
                            toReturn = true;
                            break;

                        case "RenderingLibrary.Graphics.TextOverflowHorizontalMode":
                        case "TextOverflowHorizontalMode":
                            variableSave.Value = (global::RenderingLibrary.Graphics.TextOverflowHorizontalMode)valueAsInt;
                            toReturn = true;
                            break;

                        case "RenderingLibrary.Graphics.TextOverflowVerticalMode":
                        case "TextOverflowVerticalMode":
                            variableSave.Value = (global::RenderingLibrary.Graphics.TextOverflowVerticalMode)valueAsInt;
                            toReturn = true;
                            break;

                        case "RenderingLibrary.ClipMode":
                        case "ClipMode":
                            variableSave.Value = (global::RenderingLibrary.ClipMode)valueAsInt;
                            toReturn = true;
                            break;

                        default:
                            toReturn = false;
                            break;
                    }
                }
            
            }

            return toReturn;

        }

        public static bool GetIsFileFromRoot(this VariableSave variable, ElementSave element)
        {
            var variableInRoot = element.DefaultState!.Variables.FirstOrDefault(item => item.Name == variable.GetRootName());

            if (variableInRoot != null)
            {
                return variableInRoot.IsFile;
            }
            else
            {
                // unknown so assume no
                return false;
            }
        }

        public static bool GetIsFileFromRoot(this VariableSave variable, InstanceSave instance)
        {
            // The instance's base type can be missing from the project (e.g. deleted), which the tool
            // tolerates, so the lookups below can come back empty. Unknown means not a file.
            if (string.IsNullOrEmpty(variable.SourceObject))
            {
                ElementSave? root = ObjectFinder.Self.GetRootStandardElementSave(instance);

                var variableInRoot = root?.DefaultState!.Variables.FirstOrDefault(item => item.Name == variable.GetRootName());

                if (variableInRoot != null)
                {
                    return variableInRoot.IsFile;
                }
            }
            else
            {
                ElementSave? elementForInstance = ObjectFinder.Self.GetElementSave(instance);
                if (elementForInstance == null)
                {
                    return false;
                }

                string rootName = variable.GetRootName();
                VariableSave? exposedVariable = elementForInstance.DefaultState!.Variables.FirstOrDefault(item => item.ExposedAsName == rootName);

                if (exposedVariable != null)
                {
                    InstanceSave? subInstance = elementForInstance.Instances.FirstOrDefault(item => item.Name == exposedVariable.SourceObject);

                    if (subInstance != null)
                    {
                        return exposedVariable.GetIsFileFromRoot(subInstance);
                    }
                }
                else
                {
                    // it's not exposed, so let's just get to the root of it:

                    ElementSave? root = ObjectFinder.Self.GetRootStandardElementSave(instance);

                    var variableInRoot = root?.DefaultState!.Variables.FirstOrDefault(item => item.Name == variable.GetRootName());

                    if (variableInRoot != null)
                    {
                        return variableInRoot.IsFile;
                    }
                }

            }
            return false;
        }
    }

    public static class VariableSaveListExtensionMethods
    {
        public static VariableSave? GetVariableSave(this List<VariableSave> variables, string variableName)
        {
            foreach(var variableSave in variables)
            {
                if(variableSave.Name == variableName)
                {
                    return variableSave;
                }
            }
            return null;
        }


    }
}
