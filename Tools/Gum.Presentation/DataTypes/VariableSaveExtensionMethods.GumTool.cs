using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices;
using Gum.ProjectServices.Editing;
using Gum.PropertyGridHelpers.Converters;
using Gum.Services;
using Gum.ToolStates;
using Gum.Reflection;
using Gum.Services.Fonts;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Tasks;

namespace Gum.DataTypes
{
    public static class VariableSaveExtensionMethodsGumTool
    {
        public static bool GetIsEnumeration(this VariableSave variableSave)
        {
            if (variableSave.CustomTypeConverter is EnumConverter)
            {
                return true;
            }
            if (string.IsNullOrEmpty(variableSave.Type))
            {
                return false;
            }

            Type? type = Locator.GetRequiredService<ITypeManager>().GetTypeFromString(variableSave.Type);

            if (type == null)
            {
                return false;
            }
            else
            {
                return type.IsEnum;
            }
        }

        /// <summary>The variable's CLR type, or null for an enum whose converter lists no values.</summary>
        public static Type? GetRuntimeType(this VariableSave variableSave)
        {

            string typeAsString = variableSave.Type;

            Type? foundType = VariableSaveExtensionMethods.GetPrimitiveType(typeAsString);

            if (foundType != null)
            {
                return foundType;
            }

            if (variableSave.GetIsEnumeration())
            {
                if (variableSave.CustomTypeConverter is EnumConverter enumConverter)
                {
                    var values = enumConverter.GetStandardValues();

                    if (values?.Count > 0)
                    {
                        return values.Cast<object>().First().GetType();
                    }
                    else
                    {
                        return null;
                    }
                }
                else
                {
                    return Locator.GetRequiredService<ITypeManager>().GetTypeFromString(variableSave.Type);
                }
            }
            else
            {
                return typeof(object);
            }
        }

        public static bool FixEnumerationsWithReflection(this VariableSave variableSave)
        {
            if (variableSave.GetIsEnumeration() && variableSave.Value is int intValue &&
                variableSave.GetRuntimeType() is { } runtimeType)
            {
                Array array = Enum.GetValues(runtimeType);

                // GetValue returns the value at an index, which is bad if there are
                // gaps in the index
                // variableSave.Value = array.GetValue((int)variableSave.Value);
                for (int i = 0; i < array.Length; i++)
                {
                    // Enum.GetValues never holds nulls.
                    if ((int)array.GetValue(i)! == intValue)
                    {
                        variableSave.Value = array.GetValue(i);
                        return true;
                    }
                }

                return false;
            }
            return false;
        }

        public static TypeConverter GetTypeConverter(this VariableSave variableSave, ElementSave container)
        {
            ElementSave? categoryContainer;
            StateSaveCategory? category;

            if (variableSave.CustomTypeConverter != null)
            {
                return variableSave.CustomTypeConverter;
            }
            else if (variableSave.IsFont)
            {
                return new FontTypeConverter(Locator.GetRequiredService<IInstalledFontProvider>());
            }
            else if (variableSave.Type == ComponentVariableType.Name)
            {
                return new AvailableComponentsConverter(() => ObjectFinder.Self.GumProjectSave);
            }
            else if (variableSave.Name == "Guide")
            {
                AvailableGuidesTypeConverter availableGuidesTypeConverter = new AvailableGuidesTypeConverter();
                availableGuidesTypeConverter.GumProjectSave = ObjectFinder.Self.GumProjectSave;
                availableGuidesTypeConverter.ShowNewGuide = false;
                return availableGuidesTypeConverter;
            }
            else if (variableSave.IsState(container, out categoryContainer, out category))
            {
                string? categoryName = null;

                if (category != null)
                {
                    categoryName = category.Name;
                }

                AvailableStatesConverter converter = new AvailableStatesConverter(categoryName, Locator.GetRequiredService<ISelectedState>());
                converter.ElementSave = categoryContainer;
                return converter;
            }
            else if (variableSave.GetRootName() == "CurrentChainName")
            {
                var availableChainsConverter = new AvailableAnimationNamesConverter(container);
                return availableChainsConverter;
            }
            else
            {
                // We should see if it's an exposed variable, and if so, let's look to the source object's type converters
                if (!string.IsNullOrEmpty(variableSave.SourceObject) && container != null)
                {
                    // Through any number of components that expose it.
                    VariableBehindName behind = new VariableBehindName(variableSave.GetRootName(), container.GetInstance(variableSave.SourceObject));
                    InstanceSave? instance = behind.Instance;

                    if (instance != null)
                    {
                        // see if the instance has a variable
                        var foundElementSave = ObjectFinder.Self.GetRootStandardElementSave(instance);

                        if (foundElementSave != null)
                        {
                            VariableSave? rootVariableSave = foundElementSave.GetDefaultStateOrThrow().GetVariableSave(behind.RootName);

                            if (rootVariableSave != null)
                            {
                                return rootVariableSave.GetTypeConverter((ElementSave)foundElementSave);
                            }
                        }
                    }
                }

            }
            // Without a custom converter, GetRuntimeType has a type to return.
            Type type = variableSave.GetRuntimeType()!;
            return variableSave.GetTypeConverter(type);

        }

        static TypeConverter GetTypeConverter(this VariableSave variableSave, Type type)
        {
            if (type.IsEnum)
            {
                RestrictiveEnumConverter rec = new RestrictiveEnumConverter(type);

                rec.ValuesToExclude.AddRange(variableSave.ExcludedValuesForEnum);

                return rec;

                //return new EnumConverter(type);
            }
            else
            {
                return TypeDescriptor.GetConverter(type);
            }
        }
    }
}
