using Gum.DataTypes;
using Gum.Managers;
using Gum.Services;
using Gum.ToolStates;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using static System.ComponentModel.TypeConverter;

namespace Gum.PropertyGridHelpers.Converters;

public class AvailableParentsTypeConverter : TypeConverter, IPerRowTypeConverter
{
    private readonly ISelectedState _selectedState;
    private readonly ElementSave? _rowElement;
    private readonly InstanceSave? _rowInstance;

    public bool ExcludeCurrentInstance
    {
        get;
        set;
    }


    public override bool GetStandardValuesSupported(ITypeDescriptorContext? context)
    {
        return true;
    }

    public override bool GetStandardValuesExclusive(ITypeDescriptorContext? context)
    {
        return true;
    }

    public AvailableParentsTypeConverter(ISelectedState selectedState)
    {
        ExcludeCurrentInstance = true;
        _selectedState = selectedState ?? throw new ArgumentNullException(nameof(selectedState));
    }

    private AvailableParentsTypeConverter(ISelectedState selectedState, ElementSave rowElement, InstanceSave? rowInstance) : this(selectedState)
    {
        _rowElement = rowElement;
        _rowInstance = rowInstance;
    }

    /// <inheritdoc/>
    public TypeConverter ForRow(ElementSave element, InstanceSave? instance) =>
        new AvailableParentsTypeConverter(_selectedState, element, instance) { ExcludeCurrentInstance = ExcludeCurrentInstance };



    public override TypeConverter.StandardValuesCollection GetStandardValues(ITypeDescriptorContext? context)
    {
        List<string> values = new();

        ElementSave? element = _rowElement ?? _selectedState.SelectedElement;

        values.Add("<NONE>");

        if (element != null)
        {
            foreach(var instance in element.Instances)
            {
                if (_selectedState.IsEditedWith(_rowInstance, instance))
                {
                    // An edited instance cannot be its own parent. Each row leaves out all of them, so rows
                    // of one element offer the same choices and stay on screen.
                    continue;
                }

                var instanceComponent = ObjectFinder.Self.GetElementSave(instance) as ComponentSave;

                values.Add(instance.Name);

                // we could go many levels deep here, but lets just do one level for now for performance:
                if (instanceComponent != null)
                {
                    if (instanceComponent.DefaultState == null)
                    {
                        throw new InvalidOperationException($"Component '{instanceComponent.Name}' has a null DefaultState. All components must have a DefaultState.");
                    }

                    var defaultChildVariable =
                        instanceComponent.DefaultState.Variables.Find(item => item.Name == "DefaultChildContainer");

                    // A name inside the component addresses one instance, so list each once even when
                    // it is both the DefaultChildContainer and a slot, or is redeclared by a derived component.
                    var childNames = new HashSet<string>();

                    if(defaultChildVariable?.Value is string asString && asString != string.Empty
                        && childNames.Add(asString))
                    {
                        values.Add(instance.Name + "." + asString);
                    }

                    // Also add slot instances
                    var allSlots = GetAllSlotInstancesRecursively(instanceComponent);
                    foreach (var slotInstance in allSlots)
                    {
                        if (childNames.Add(slotInstance.Name))
                        {
                            values.Add(instance.Name + "." + slotInstance.Name);
                        }
                    }
                }
            }
        }


        return new StandardValuesCollection(values);

    }

    private List<InstanceSave> GetAllSlotInstancesRecursively(ElementSave element)
    {
        var slots = new List<InstanceSave>();

        if (element == null)
        {
            return slots;
        }

        // Get all instances from this element and its base elements
        var allInstances = GetAllInstancesFromElementAndBase(element);

        foreach (var instance in allInstances)
        {
            // Check if this instance is marked as IsSlot (checking recursively through base elements)
            if (IsInstanceMarkedAsSlot(instance, element))
            {
                slots.Add(instance);
            }
        }

        return slots;
    }

    private List<InstanceSave> GetAllInstancesFromElementAndBase(ElementSave element)
    {
        var instances = new List<InstanceSave>();

        if (element == null)
        {
            return instances;
        }

        // Add instances from this element
        instances.AddRange(element.Instances);

        // Recursively add instances from base elements
        if (!string.IsNullOrEmpty(element.BaseType))
        {
            var baseElement = ObjectFinder.Self.GetBaseElement(element);
            if (baseElement != null)
            {
                instances.AddRange(GetAllInstancesFromElementAndBase(baseElement));
            }
        }

        return instances;
    }

    private bool IsInstanceMarkedAsSlot(InstanceSave instance, ElementSave containerElement)
    {
        if (instance == null || containerElement == null)
        {
            return false;
        }

        // Check in the current element and all its base elements
        var currentElement = containerElement;
        while (currentElement != null)
        {
            // Find the instance in this element's instances
            var instanceInCurrentElement = currentElement.Instances.FirstOrDefault(i => i.Name == instance.Name);

            if (instanceInCurrentElement != null)
            {
                // Return the IsSlot value from the most derived class (don't continue searching)
                return instanceInCurrentElement.IsSlot;
            }

            // Move to base element
            if (!string.IsNullOrEmpty(currentElement.BaseType))
            {
                currentElement = ObjectFinder.Self.GetBaseElement(currentElement);
            }
            else
            {
                currentElement = null;
            }
        }

        return false;
    }
}
