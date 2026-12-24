using System;
using System.Collections.Generic;

#if FRB
using InteractiveGue = Gum.Wireframe.GraphicalUiElement;
#endif

namespace Gum.Wireframe;

// The values of a Forms control that a refresh or a hot reload leaves alone while the project's value is the same.
public partial class GraphicalUiElement
{
    // Project is what the project gave last. Shown is what the control made of it: a Maximum can limit a Value, and a
    // SelectedIndex stays -1 without items. A control that still shows that was not changed by code or the player.
    private readonly struct ProjectFormsValue
    {
        public readonly object? Project;
        public readonly object? Shown;

        public ProjectFormsValue(object? project, object? shown)
        {
            Project = project;
            Shown = shown;
        }
    }

    // A refresh edits the same save objects the visuals were built from, so the previous values are recorded here.
    private Dictionary<string, ProjectFormsValue>? _projectFormsValues;

    // While the project's values are applied layer by layer: the kept properties they give, which are not written yet.
    [ThreadStatic]
    private static Dictionary<GraphicalUiElement, Dictionary<string, object?>>? _heldFormsValues;

    private object? FormsControlOfThis => (this as InteractiveGue)?.FormsControlAsObject;

    // A property a game adds to its own control always gets the project's value, as its setter can change the look.
    private static bool IsKeptFormsProperty(object formsControl, string propertyName) =>
        Array.IndexOf(ProjectValueRule.KeptFormsProperties, propertyName) >= 0 &&
        GetFormsControlType(formsControl).GetProperty(propertyName)?.DeclaringType?.Namespace is string owner &&
        (owner.StartsWith("Gum.Forms.") || owner.StartsWith("FlatRedBall.Forms."));

    private static object? ReadFormsValue(object formsControl, string propertyName) =>
        GetFormsControlType(formsControl).GetProperty(propertyName)?.GetValue(formsControl);

    private bool HoldFormsValue(string propertyName, object? value)
    {
        if (_heldFormsValues == null || BuildDepth > 0 ||
            FormsControlOfThis is not object formsControl || !IsKeptFormsProperty(formsControl, propertyName))
        {
            return false;
        }
        if (!_heldFormsValues.TryGetValue(this, out Dictionary<string, object?>? held))
        {
            _heldFormsValues[this] = held = new Dictionary<string, object?>();
        }
        held[propertyName] = value;
        return true;
    }

    // Called after a build wrote the value.
    private void RecordBuiltFormsValue(string propertyName, object? value)
    {
        if (BuildDepth > 0 && Array.IndexOf(ProjectValueRule.KeptFormsProperties, propertyName) >= 0)
        {
            RecordProjectFormsValue(propertyName, value);
        }
    }

    // InteractiveGue takes an IsEnabled before its Forms control exists.
    private void RecordProjectFormsValue(string propertyName, object? value) =>
        (_projectFormsValues ??= new Dictionary<string, ProjectFormsValue>())[propertyName] =
            new ProjectFormsValue(value, FormsControlOfThis is object formsControl ? ReadFormsValue(formsControl, propertyName) : value);

    /// <summary>
    /// Runs <paramref name="applyLayers"/>, which applies the project's values one layer at a time, and then writes each
    /// kept Forms property at most once, if <see cref="ProjectValueRule"/> says the project changed it.
    /// </summary>
    /// <param name="roots">The elements the layers are applied to.</param>
    /// <param name="applyLayers">Applies the layers.</param>
    /// <param name="appliesOnlyChanges">Whether it leaves out values that did not change, as a hot reload does.</param>
    internal static void ApplyKeepingFormsValues(
        IReadOnlyList<GraphicalUiElement?> roots, Action applyLayers, bool appliesOnlyChanges)
    {
        Dictionary<GraphicalUiElement, Dictionary<string, object?>>? outer = _heldFormsValues;
        Dictionary<GraphicalUiElement, Dictionary<string, object?>> held = new Dictionary<GraphicalUiElement, Dictionary<string, object?>>();
        _heldFormsValues = held;
        try
        {
            applyLayers();
            foreach (GraphicalUiElement? root in roots)
            {
                if (appliesOnlyChanges)
                {
                    root?.HoldUnappliedFormsValuesRecursive(held);
                }
                root?.HoldFormsValuesOfContainer();
            }
        }
        finally
        {
            _heldFormsValues = outer;
        }

        foreach (KeyValuePair<GraphicalUiElement, Dictionary<string, object?>> pair in held)
        {
            pair.Key.WriteChangedFormsValues(pair.Value);
        }
    }

    // A hot reload applies only what the files changed. The other values take part with what the project gave last.
    private void HoldUnappliedFormsValuesRecursive(Dictionary<GraphicalUiElement, Dictionary<string, object?>> held)
    {
        if (_projectFormsValues != null)
        {
            foreach (KeyValuePair<string, ProjectFormsValue> last in _projectFormsValues)
            {
                if (!held.TryGetValue(this, out Dictionary<string, object?>? values) || !values.ContainsKey(last.Key))
                {
                    HoldFormsValue(last.Key, last.Value.Project);
                }
            }
        }
        for (int i = 0; i < Children.Count; i++)
        {
            Children[i].HoldUnappliedFormsValuesRecursive(held);
        }
    }

    // An instance that is applied alone does not get the values its container gives it, which count over its own.
    private void HoldFormsValuesOfContainer()
    {
        if (_projectFormsValues == null)
        {
            return;
        }
        foreach (string propertyName in _projectFormsValues.Keys)
        {
            if (FindContainerValue(propertyName) is object value)
            {
                HoldFormsValue(propertyName, value);
            }
        }
    }

    private void WriteChangedFormsValues(Dictionary<string, object?> held)
    {
        if (FormsControlOfThis is not object formsControl)
        {
            return;
        }

        // Decided before the first write, as writing a Maximum can change the Value.
        HashSet<string>? toWrite = null;
        foreach (KeyValuePair<string, object?> pair in held)
        {
            ProjectFormsValue last = default;
            bool isKnown = _projectFormsValues != null && _projectFormsValues.TryGetValue(pair.Key, out last);
            if (!isKnown || ProjectValueRule.DidChange(last.Project, pair.Value) ||
                !ProjectValueRule.DidChange(last.Shown, ReadFormsValue(formsControl, pair.Key)))
            {
                (toWrite ??= new HashSet<string>()).Add(pair.Key);
            }
        }

        foreach (string name in ProjectValueRule.KeptFormsProperties)
        {
            if (!held.TryGetValue(name, out object? value))
            {
                continue;
            }
            if (toWrite?.Contains(name) == true)
            {
                if (ProjectValueRule.DidChange(ReadFormsValue(formsControl, name), value))
                {
                    SetProperty(name, value);
                }
                RecordProjectFormsValue(name, value);
            }
#if !FRB
            // Applying the layers reported the project's value to the references that read this.
            ReportFormsPropertyChanged(name);
#endif
        }
    }

    /// <summary>
    /// Whether the project's value of this property is recorded, so that <see cref="ApplyKeepingFormsValues"/> decides about it.
    /// </summary>
    internal bool HasProjectFormsValue(string propertyName) => _projectFormsValues?.ContainsKey(propertyName) == true;

    /// <summary>Drops the record of a property the project no longer gives a value.</summary>
    internal void ForgetProjectFormsValue(string propertyName) => _projectFormsValues?.Remove(propertyName);
}
