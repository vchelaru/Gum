using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Wireframe;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// The category states a game's Forms controls apply only from a property setter (a TextBox's line mode, a ScrollBar's
/// orientation), and what the control places after that state (a Slider's thumb). The canvas has no controls, so this
/// applies them at the moment the same walk sets the property, and a state stored before or after it ends up under or over
/// it as in a game.
/// </summary>
public sealed class FormsSetterStates : IFormsPropertyObserver
{
    private readonly Dictionary<ComponentSave, IReadOnlyList<(BehaviorToolOnlyReferencesApplier.SetterLine Line, object? Value)>> _lines =
        new Dictionary<ComponentSave, IReadOnlyList<(BehaviorToolOnlyReferencesApplier.SetterLine, object?)>>();
    // Evaluating a line is slow, and the controls of a screen mostly share their values.
    private readonly Dictionary<(BehaviorToolOnlyReferencesApplier.SetterLine Line, string Values), object?> _states =
        new Dictionary<(BehaviorToolOnlyReferencesApplier.SetterLine, string), object?>();
    private string _storedAtBuild = "";
    private readonly Dictionary<GraphicalUiElement, List<SetterCategory>> _controls = new Dictionary<GraphicalUiElement, List<SetterCategory>>();

    /// <summary>
    /// Runs <paramref name="build"/> with the states applied as it goes. What each control ends up with is kept for
    /// <see cref="Reapply"/>.
    /// </summary>
    public void Follow(Action build)
    {
        IFormsPropertyObserver? previous = GraphicalUiElement.FormsPropertyObserver;
        GraphicalUiElement.FormsPropertyObserver = this;
        try
        {
            build();
        }
        finally
        {
            GraphicalUiElement.FormsPropertyObserver = previous;
        }

        foreach ((GraphicalUiElement visual, List<SetterCategory> categories) in _controls)
        {
            foreach (SetterCategory category in categories)
            {
                if (category.Line.Category != null)
                {
                    category.Final = visual.GetAppliedState(category.Line.Category.Name);
                }
            }
        }
    }

    /// <summary>Keeps what <paramref name="element"/>, just built, stores now for <see cref="IsOutdated"/>.</summary>
    public void Remember(ElementSave element) => _storedAtBuild = GetStored(element);

    /// <summary>
    /// Whether <paramref name="element"/> stores something else now that can change what <see cref="Follow"/> ended with, so
    /// that <see cref="Reapply"/> would put back an old state. Editing one variable can remove another.
    /// </summary>
    public bool IsOutdated(ElementSave element) => _storedAtBuild != GetStored(element);

    // The states and the properties the setters read, under an exposed name too, which keeps the type.
    private string GetStored(ElementSave element)
    {
        List<BehaviorToolOnlyReferencesApplier.SetterLine> lines = _lines.Values.SelectMany(item => item.Select(line => line.Line)).ToList();
        if (lines.Count == 0)
        {
            return "";
        }
        HashSet<string> names = _controls.Values.SelectMany(categories => categories)
            .SelectMany(category => BehaviorToolOnlyReferencesApplier.GetPropertiesInUse(category.Line, category.GivesValue)).ToHashSet();
        HashSet<string> types = lines.Select(line => line.Category?.Name).OfType<string>().ToHashSet();
        IEnumerable<string> stored = element.AllStates.SelectMany(state => state.Variables
            .Where(item => item.SetsValue && item.Value != null)
            .Where(item => item.Name.EndsWith("State", StringComparison.Ordinal) || names.Contains(item.GetRootName()) || types.Contains(item.Type))
            .Select(item => $"{state.Name}.{item.Name}={item.Value}"));
        return string.Join("\n", stored);
    }

    /// <summary>Puts back the states <see cref="Follow"/> ended with on every control inside <paramref name="root"/>.</summary>
    public void Reapply(GraphicalUiElement root)
    {
        foreach ((GraphicalUiElement visual, List<SetterCategory> categories) in _controls)
        {
            bool isStateChanged = false;
            foreach (SetterCategory category in categories)
            {
                // The state sets what the control places after it, so that is put back with it.
                isStateChanged = category.Line.Category == null
                    ? isStateChanged
                    : visual.GetAppliedState(category.Line.Category.Name) != category.Final as string;
                if (visual != root && category.Final != null && isStateChanged)
                {
                    visual.SetProperty(category.Line.Left, category.Final);
                }
            }
        }
    }

    void IFormsPropertyObserver.HandleBuilt(GraphicalUiElement visual)
    {
        if (visual.ElementSave is not ComponentSave component)
        {
            return;
        }
        if (!_lines.TryGetValue(component, out IReadOnlyList<(BehaviorToolOnlyReferencesApplier.SetterLine Line, object? Value)>? lines))
        {
            lines = BehaviorToolOnlyReferencesApplier.GetSetterLines(component)
                .Select(line => (line, GetValueOfNewControl(line))).ToList();
            _lines[component] = lines;
        }
        if (lines.Count == 0)
        {
            return;
        }

        _controls[visual] = lines.Select(item => new SetterCategory(item.Line)).ToList();
        for (int i = 0; i < lines.Count; i++)
        {
            Apply(visual, _controls[visual][i], lines[i].Value);
            _controls[visual][i].GivesValue = lines[i].Value != null;
        }
    }

    // A new control applies the state of the properties it starts with.
    private static object? GetValueOfNewControl(BehaviorToolOnlyReferencesApplier.SetterLine line)
    {
        object? value = BehaviorToolOnlyReferencesApplier.GetSetterValue(line, line.Properties);
        return BehaviorToolOnlyReferencesApplier.IsAppliedToNewControl(line.Component, line.Left, value) ? value : null;
    }

    void IFormsPropertyObserver.HandleContainerBuilt(GraphicalUiElement visual)
    {
        if (!_controls.TryGetValue(visual, out List<SetterCategory>? categories) ||
            (visual.ElementGueContainingThis as GraphicalUiElement)?.ElementSave is not { } container)
        {
            return;
        }

        // A game sets the values of the Default states again here, which undoes one a picked category state set.
        List<ElementSave> chain = new[] { container }.Concat(ObjectFinder.Self.GetBaseElements(container)).ToList();
        foreach (string property in categories.SelectMany(item => item.Properties.Keys).Distinct().ToList())
        {
            string name = $"{visual.Name}.{property}";
            object? value = chain.Select(element => element.DefaultState?.GetValue(name)).FirstOrDefault(item => item != null);
            Set(visual, categories, property, value);
        }
    }

    void IFormsPropertyObserver.HandlePropertySet(GraphicalUiElement visual, string propertyName, object? value)
    {
        if (_controls.TryGetValue(visual, out List<SetterCategory>? categories))
        {
            Set(visual, categories, propertyName, value);
        }
    }

    private void Set(GraphicalUiElement visual, List<SetterCategory> categories, string property, object? value)
    {
        foreach (SetterCategory category in categories)
        {
            // An enum that is still the number from the file has no name to compare; the stored state stays.
            if (value == null || value is int || !category.Properties.TryGetValue(property, out object? current) ||
                value.ToString() == current?.ToString())
            {
                continue;
            }
            category.Properties[property] = value;
            var key = (category.Line, string.Join("|", category.Properties.Values));
            if (!_states.TryGetValue(key, out object? result))
            {
                result = BehaviorToolOnlyReferencesApplier.GetSetterValue(category.Line, category.Properties);
                _states[key] = result;
            }
            // Only a value the line gave is taken back, so one the instance sets stays.
            bool isTakenBack = result == null && category.Line.Category == null && category.GivesValue;
            Apply(visual, category, isTakenBack ? BehaviorToolOnlyReferencesApplier.GetOwnValue(category.Line) : result);
            category.GivesValue = result != null;
        }
    }

    private static void Apply(GraphicalUiElement visual, SetterCategory category, object? value)
    {
        if (value != null)
        {
            category.Final = value;
            visual.SetProperty(category.Line.Left, value);
        }
    }

    private sealed class SetterCategory
    {
        public SetterCategory(BehaviorToolOnlyReferencesApplier.SetterLine line)
        {
            Line = line;
            Properties = line.Properties.ToDictionary(item => item.Key, item => item.Value);
        }

        public BehaviorToolOnlyReferencesApplier.SetterLine Line { get; }
        public Dictionary<string, object?> Properties { get; }
        public object? Final { get; set; }

        /// <summary>Whether the line itself gives a value for the current properties.</summary>
        public bool GivesValue { get; set; }
    }
}
