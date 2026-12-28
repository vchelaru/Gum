using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Wireframe;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// The category states a game's Forms controls apply only from a property setter (a TextBox's line mode, a ScrollBar's
/// orientation). The canvas has no controls, so this applies the state at the moment the same walk sets the property, and a
/// state stored before or after it ends up under or over it as in a game.
/// </summary>
public sealed class FormsSetterStates : IFormsPropertyObserver
{
    private readonly Dictionary<ComponentSave, IReadOnlyList<(BehaviorToolOnlyReferencesApplier.SetterLine Line, string? State)>> _lines =
        new Dictionary<ComponentSave, IReadOnlyList<(BehaviorToolOnlyReferencesApplier.SetterLine, string?)>>();
    // Evaluating a line is slow, and the controls of a screen mostly share their values.
    private readonly Dictionary<(BehaviorToolOnlyReferencesApplier.SetterLine Line, string Values), string?> _states =
        new Dictionary<(BehaviorToolOnlyReferencesApplier.SetterLine, string), string?>();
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
                category.Final = visual.GetAppliedState(category.Line.Category.Name);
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
        HashSet<string> names = lines.SelectMany(line => line.Properties.Keys).ToHashSet();
        HashSet<string> types = lines.Select(line => line.Category.Name).ToHashSet();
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
            foreach (SetterCategory category in categories)
            {
                if (visual != root && category.Final != null && visual.GetAppliedState(category.Line.Category.Name) != category.Final)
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
        if (!_lines.TryGetValue(component, out IReadOnlyList<(BehaviorToolOnlyReferencesApplier.SetterLine Line, string? State)>? lines))
        {
            lines = BehaviorToolOnlyReferencesApplier.GetSetterLines(component)
                .Select(line => (line, GetStateOfNewControl(line))).ToList();
            _lines[component] = lines;
        }
        if (lines.Count == 0)
        {
            return;
        }

        _controls[visual] = lines.Select(item => new SetterCategory(item.Line)).ToList();
        foreach ((BehaviorToolOnlyReferencesApplier.SetterLine line, string? state) in lines)
        {
            Apply(visual, line, state);
        }
    }

    // A new control applies the state of the properties it starts with. A Slider's visual starts out horizontal, so it
    // applies only a vertical state (Slider.ReactToVisualChanged), and a size set on the component shows.
    private static string? GetStateOfNewControl(BehaviorToolOnlyReferencesApplier.SetterLine line)
    {
        string? state = BehaviorToolOnlyReferencesApplier.GetSetterState(line, line.Properties);
        bool isSlider = FormsBehaviorChain.GetBehaviors(line.Component).Any(item => item.Name == StandardFormsBehaviorNames.SliderBehaviorName);
        return isSlider && state == "Horizontal" ? null : state;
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
            if (!_states.TryGetValue(key, out string? state))
            {
                state = BehaviorToolOnlyReferencesApplier.GetSetterState(category.Line, category.Properties);
                _states[key] = state;
            }
            Apply(visual, category.Line, state);
        }
    }

    private static void Apply(GraphicalUiElement visual, BehaviorToolOnlyReferencesApplier.SetterLine line, string? state)
    {
        if (state != null)
        {
            visual.SetProperty(line.Left, state);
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
        public string? Final { get; set; }
    }
}
