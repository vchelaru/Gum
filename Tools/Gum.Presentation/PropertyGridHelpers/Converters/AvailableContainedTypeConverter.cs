using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Services;
using Gum.ToolStates;
using System;
using System.Collections.Generic;
using System.ComponentModel;

namespace Gum.PropertyGridHelpers.Converters
{
    public class AvailableContainedTypeConverter : TypeConverter, IPerRowTypeConverter
    {
        private readonly ISelectedState _selectedState;
        private readonly IProjectManager _projectManager;
        private readonly ElementSave? _rowElement;
        private readonly InstanceSave? _rowInstance;

        public AvailableContainedTypeConverter()
        {
            _selectedState = Locator.GetRequiredService<ISelectedState>();
            _projectManager = Locator.GetRequiredService<IProjectManager>();
        }

        private AvailableContainedTypeConverter(AvailableContainedTypeConverter shared, ElementSave rowElement, InstanceSave? rowInstance)
        {
            _selectedState = shared._selectedState;
            _projectManager = shared._projectManager;
            _rowElement = rowElement;
            _rowInstance = rowInstance;
        }

        /// <inheritdoc/>
        public TypeConverter ForRow(ElementSave element, InstanceSave? instance) =>
            new AvailableContainedTypeConverter(this, element, instance);
        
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
            List<string> values = new List<string>();

            values.Add("");

            values.AddRange(Enum.GetNames(typeof(StandardElementTypes)));

            foreach (ComponentSave componentSave in _projectManager.GumProjectSave?.Components ?? new List<ComponentSave>())
            {
                // Currently we allow any type. We may want to make sure we don't include the current type....or do we?
                //if (element == null || element.IsOfType(componentSave.Name) == false || element.Name == instance?.BaseType)
                {
                    values.Add(componentSave.Name);
                }
            }

            var instance = _rowElement == null ? _selectedState.SelectedInstance : _rowInstance;
            var currentElement = _rowElement ?? _selectedState.SelectedElement;
            // During a project load/refresh the grid can rebuild while selection is transiently
            // inconsistent: SelectedInstance non-null while SelectedElement is null (the element
            // was cleared but a stale instance reference remains). Guard both (see issue #3196).
            if (instance != null && currentElement != null)
            {
                var instanceName = instance.Name;

                foreach(var otherInstance in currentElement.Instances)
                {
                    var parentVariableName = $"{otherInstance.Name}.Parent";

                    if (currentElement.GetDefaultStateOrThrow().GetValueRecursive(parentVariableName) as string == instanceName)
                    {
                        // this instance is a child of the current instance, so let's get that type:
                        var otherInstanceElement = ObjectFinder.Self.GetElementSave(otherInstance);

                        if(otherInstanceElement != null && values.Contains(otherInstanceElement.Name))
                        {
                            values.Remove(otherInstanceElement.Name);
                            values.Insert(0, otherInstanceElement.Name);
                        }
                    }
                }
            }

            return new StandardValuesCollection(values);
        }
    }
}
