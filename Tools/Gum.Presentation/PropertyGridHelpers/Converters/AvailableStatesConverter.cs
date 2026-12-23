using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using Gum.DataTypes;
using Gum.Managers;
using Gum.ToolStates;

namespace Gum.PropertyGridHelpers.Converters
{
    /// <summary>Lists the states of a category, or the uncategorized states when it has no category name.</summary>
    public class AvailableStatesConverter : TypeConverter, IPerRowTypeConverter
    {
        private readonly ISelectedState _selectedState;
        private readonly ElementSave? _rowElement;
        private readonly InstanceSave? _rowInstance;

        /// <summary>The category whose states are listed; null for the uncategorized states.</summary>
        public string? CategoryName { get; }

        /// <summary>Creates a converter that every row of a variable shares; it lists the states of what is selected.</summary>
        public AvailableStatesConverter(string? category, ISelectedState selectedState)
        {
            CategoryName = category;
            _selectedState = selectedState;
        }

        /// <summary>Creates a converter that lists the states of <paramref name="rowInstance"/>'s type, or of <paramref name="rowElement"/> itself.</summary>
        public AvailableStatesConverter(string? category, ISelectedState selectedState, ElementSave? rowElement, InstanceSave? rowInstance = null)
            : this(category, selectedState)
        {
            _rowElement = rowElement;
            _rowInstance = rowInstance;
        }

        /// <inheritdoc/>
        // One made for the element that declares the category already lists the right states.
        public TypeConverter ForRow(ElementSave element, InstanceSave? instance) =>
            _rowElement != null ? this : new AvailableStatesConverter(CategoryName, _selectedState, element, instance);

        public override bool GetStandardValuesSupported(ITypeDescriptorContext? context)
        {
            return true;
        }

        public override bool GetStandardValuesExclusive(ITypeDescriptorContext? context)
        {
            return true;
        }

        public override TypeConverter.StandardValuesCollection GetStandardValues(ITypeDescriptorContext? context)
        {
            InstanceSave? instance = _rowElement == null ? _selectedState.SelectedInstance : _rowInstance;
            List<string> availableStates = instance != null
                ? GetAvailableStates(instance, CategoryName)
                : GetAvailableStates(_rowElement ?? _selectedState.SelectedElement, CategoryName);

            return new StandardValuesCollection(availableStates);
        }

        public static List<string> GetAvailableStates(InstanceSave instanceSave, string? categoryName)
        {

            ElementSave? elementSave = ObjectFinder.Self.GetElementSave(instanceSave);

            List<string> toReturn = GetAvailableStates(elementSave, categoryName);

            return toReturn;
        }

        private static List<string> GetAvailableStates(ElementSave? elementSave, string? categoryName)
        {
            List<string> toReturn = new List<string>();


            if (elementSave != null)
            {
                if (string.IsNullOrEmpty(categoryName))
                {
                    toReturn = elementSave.States.Select(item => item.Name).ToList();
                }
                else
                {
                    // This could be defined in a base:
                    var category = elementSave.GetStateSaveCategoryRecursively(categoryName);

                    toReturn = category?.States.Select(item => item.Name).ToList() ?? new List<string>();
                }
            }
            return toReturn;
        }
    }
}
