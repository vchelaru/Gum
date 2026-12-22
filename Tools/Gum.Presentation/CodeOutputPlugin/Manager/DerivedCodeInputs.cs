using System.Collections.Generic;
using System.Linq;
using System.Text;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices.CodeGeneration;
using Newtonsoft.Json;

namespace CodeOutputPlugin.Manager;

/// <summary>
/// The parts of an element that the generated code of the elements deriving from it can depend on.
/// </summary>
public static class DerivedCodeInputs
{
    /// <summary>
    /// Text that changes whenever a derived class might. It covers the whole element except number and
    /// Text values, which a derived class does not read, so moving, resizing, recoloring or typing does not count.
    /// Xamarin and MAUI classes write positions and colors from inherited values, so there it covers those too.
    /// </summary>
    public static string Describe(ElementSave element, OutputLibrary outputLibrary)
    {
        bool readsAllValues = outputLibrary is OutputLibrary.XamarinForms or OutputLibrary.Maui;
        StringBuilder text = new StringBuilder();
        void Add(params object?[] values) => text.AppendLine(JsonConvert.SerializeObject(values));

        Add(element.Name, element.BaseType, element.Behaviors.Select(item => item.BehaviorName),
            element.VariablesHiddenFromInstances);
        foreach (InstanceSave instance in element.Instances)
        {
            Add(instance.Name, instance.BaseType, instance.DefinedByBase);
        }
        AddStates(null, element.States);
        foreach (StateSaveCategory category in element.Categories)
        {
            AddStates(category.Name, category.States);
        }
        return text.ToString();

        void AddStates(string? category, IEnumerable<StateSave> states)
        {
            Add(category);
            foreach (StateSave state in states)
            {
                Add(state.Name);
                foreach (VariableSave variable in state.Variables)
                {
                    Add(variable.Name, variable.Type, variable.ExposedAsName, variable.SetsValue, variable.IsCustomVariable,
                        variable.ShaderParameter,
                        readsAllValues || !(variable.Value is float or int || variable.GetRootName() == "Text") ? variable.Value : null);
                }
                foreach (VariableListSave list in state.VariableLists)
                {
                    Add(list.Name, list.Type, list.ValueAsIList);
                }
            }
        }
    }
}
