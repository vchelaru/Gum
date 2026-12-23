using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Logic;
using Gum.Managers;
using System.Collections.Generic;
using System.Linq;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// Reads the value a variable of an instance inside nested component instances ends up with. The states are applied in
/// the order the runtime applies them, so exposed values and category states set at any level count.
/// </summary>
public class InnerInstanceValueReader
{
    /// <param name="element">The element to start in.</param>
    /// <param name="state">The state of <paramref name="element"/> that is shown.</param>
    /// <param name="instancePath">The instances from <paramref name="element"/> inward; the last one has the variable.</param>
    /// <param name="rootName">The variable's own name on the last instance, such as "ContainedType".</param>
    public object? GetValue(ElementSave element, StateSave state, IReadOnlyList<string> instancePath, string rootName)
    {
        Reading reading = new Reading(instancePath, rootName);
        reading.ApplyDefaults(element, depth: 0);
        if (state != element.DefaultState)
        {
            reading.Apply(state, element, depth: 0);
        }
        return reading.Value;
    }

    private sealed class Reading
    {
        private readonly IReadOnlyList<string> _path;
        private readonly string _rootName;
        // A state that selects itself in a hand-edited file would be applied forever.
        private readonly HashSet<StateSave> _applying = new HashSet<StateSave>();

        public object? Value { get; private set; }

        public Reading(IReadOnlyList<string> path, string rootName)
        {
            _path = path;
            _rootName = rootName;
        }

        /// <summary>Applies what the instance has before anything sets a value on it, from the innermost type outward.</summary>
        public void ApplyDefaults(ElementSave type, int depth)
        {
            if (GetInnerType(type, depth) is { } innerType)
            {
                ApplyDefaults(innerType, depth + 1);
            }
            foreach (ElementSave element in Enumerable.Reverse(ObjectFinder.Self.GetBaseElements(type)).Append(type))
            {
                if (element.DefaultState != null)
                {
                    Apply(element.DefaultState, type, depth);
                }
            }
        }

        public void Apply(StateSave state, ElementSave type, int depth)
        {
            if (!_applying.Add(state))
            {
                return;
            }
            // A value set next to a state selection wins over the state's.
            foreach (VariableSave variable in state.Variables.Where(item => item.SetsValue && item.Value != null)
                .OrderBy(item => item.IsState(type) ? 0 : 1).ToList())
            {
                if (string.IsNullOrEmpty(variable.SourceObject))
                {
                    Set(type, depth, variable.Name, variable.Value!);
                }
                else if (depth < _path.Count && variable.SourceObject == _path[depth])
                {
                    SetOnInner(type, depth, variable.GetRootName(), variable.Value!);
                }
            }
            _applying.Remove(state);
        }

        // A variable set on an object of the type: its own, one it exposes, or a state it selects.
        private void Set(ElementSave type, int depth, string name, object value)
        {
            // The last instance's own type has the value as its default.
            if (depth == _path.Count && name == _rootName)
            {
                Value = value;
            }
            else if (ExposedVariableLookup.GetExposures(type).FirstOrDefault(item => item.ExposedAsName == name) is { } exposure)
            {
                if (depth < _path.Count && exposure.SourceObject == _path[depth])
                {
                    SetOnInner(type, depth, exposure.GetRootName(), value);
                }
            }
            else if (value is string stateName && type.GetStateSelectedBy(name, stateName) is { } selected)
            {
                Apply(selected, type, depth);
            }
        }

        private void SetOnInner(ElementSave type, int depth, string name, object value)
        {
            // Without this an instance of a missing type would show no value.
            if (depth + 1 == _path.Count && name == _rootName)
            {
                Value = value;
            }
            else if (GetInnerType(type, depth) is { } innerType)
            {
                Set(innerType, depth + 1, name, value);
            }
        }

        private ElementSave? GetInnerType(ElementSave type, int depth) =>
            depth < _path.Count && VariableBehindName.FindInstance(type, _path[depth]) is { } inner
                ? ObjectFinder.Self.GetElementSave(inner)
                : null;
    }
}
