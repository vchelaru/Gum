using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Gum;

#if !IOS && !ANDROID

/// <summary>
/// The value a fresh build of a project leaves in every variable of a live tree, worked out from the save data in one
/// walk without setting anything. The layers apply in the order a build applies them: an element's bases, the element,
/// the category states each of them picks (before the values next to the pick), then the containers around it. A reload
/// compares the values of the project the tree was built from with those of the new one (#9609).
/// Standard elements' own values are left out, as a reload does not apply an edit to those.
/// </summary>
internal sealed class HotReloadBuildValues
{
    /// <summary>What a build writes on one visual.</summary>
    private sealed class VisualValues
    {
        public readonly GraphicalUiElement Visual;
        public readonly Dictionary<string, VisualValues> Instances;
        public readonly Dictionary<string, WrittenValue> Written = new Dictionary<string, WrittenValue>(StringComparer.Ordinal);

        // The state the project picks per category, and the states the visual is in that the project did not pick.
        public Dictionary<string, string>? Picks;
        public List<AppliedState>? OtherStates;

        // What the states code picked set. They are over every layer, unless code set the variable again later.
        public Dictionary<string, VariableSave>? FromCodePicks;

        // Variables a variable reference line writes, whose live value the files alone do not decide.
        public HashSet<string>? LineTargets;

        // Writes after this one come from the containers.
        public int LastOwnWrite;

        private static readonly Dictionary<string, VisualValues> _noInstances = new Dictionary<string, VisualValues>();

        public VisualValues(GraphicalUiElement visual)
        {
            Visual = visual;
            Instances = visual.ContainedElements.Count == 0 ? _noInstances
                : new Dictionary<string, VisualValues>(visual.ContainedElements.Count, StringComparer.Ordinal);
        }
    }

    // A variable and its name, split at the first dot.
    private readonly struct SplitVariable
    {
        public readonly VariableSave Variable;
        public readonly string? Instance;
        public readonly string Name;

        public SplitVariable(VariableSave variable)
        {
            Variable = variable;
            int dot = variable.Name.IndexOf('.');
            Instance = dot < 0 ? null : variable.Name.Substring(0, dot);
            Name = variable.Name.Substring(dot + 1);
        }
    }

    private readonly struct WrittenValue
    {
        public readonly VariableSave Variable;
        public readonly int Order;

        public WrittenValue(VariableSave variable, int order)
        {
            Variable = variable;
            Order = order;
        }
    }

    private readonly struct AppliedState
    {
        public readonly string Category;
        public readonly string State;
        // Applied while the visual was built (a ScrollBar's orientation), so under the containers' values.
        public readonly bool IsBuildTime;

        public AppliedState(string category, string state, bool isBuildTime)
        {
            Category = category;
            State = state;
            IsBuildTime = isBuildTime;
        }
    }

    // How a state's variables reach the visual they belong to: over what is there, under the containers' values, or apart.
    private enum WriteMode
    {
        InOrder,
        UnderContainers,
        FromCodePick
    }

    private readonly Dictionary<GraphicalUiElement, VisualValues> _byVisual = new Dictionary<GraphicalUiElement, VisualValues>();
    private readonly List<VisualValues> _inBuildOrder = new List<VisualValues>();

    // Many visuals share an element, so what is worked out from the save data is kept per state.
    private readonly Dictionary<(StateSave, ElementSave), SplitVariable[]> _orderedVariables = new Dictionary<(StateSave, ElementSave), SplitVariable[]>();
    private readonly Dictionary<StateSave, List<string>> _lineTargets = new Dictionary<StateSave, List<string>>();
    private readonly Dictionary<ElementSave, List<StateSave>> _defaultStates = new Dictionary<ElementSave, List<StateSave>>();

    private readonly Dictionary<ElementSave, Dictionary<string, string>?> _exposedVariables = new Dictionary<ElementSave, Dictionary<string, string>?>();

    private readonly HashSet<StateSave> _applying = new HashSet<StateSave>();
    private int _order;

    private HotReloadBuildValues()
    {
    }

    /// <summary>
    /// Reads the trees in <paramref name="roots"/>. <paramref name="project"/> is the project their visuals' elements
    /// belong to, and <paramref name="before"/> the values read before the reload, which tell the states code picked.
    /// </summary>
    public static HotReloadBuildValues Read(IEnumerable<GraphicalUiElement> roots, GumProjectSave? project, HotReloadBuildValues? before)
    {
        // Base types and instance types resolve through ObjectFinder.
        GumProjectSave? previousProject = ObjectFinder.Self.GumProjectSave;
        ObjectFinder.Self.GumProjectSave = project ?? previousProject;
        try
        {
            HotReloadBuildValues values = new HotReloadBuildValues();
            foreach (GraphicalUiElement root in roots)
            {
                values.Build(root);
            }
            foreach (VisualValues visual in values._inBuildOrder)
            {
                values.AddStatesTheProjectDidNotPick(visual, before);
            }
            return values;
        }
        finally
        {
            ObjectFinder.Self.GumProjectSave = previousProject;
        }
    }

    // ---- Reading ----

    private VisualValues? Build(GraphicalUiElement visual)
    {
        if (_byVisual.ContainsKey(visual))
        {
            return null;
        }
        VisualValues values = new VisualValues(visual);
        _byVisual[visual] = values;

        IList<GraphicalUiElement> contained = visual.ContainedElements;
        for (int i = 0; i < contained.Count; i++)
        {
            if (Build(contained[i]) is { } instance && contained[i].Name is { } name)
            {
                values.Instances[name] = instance;
            }
        }
        if (visual.Children != null)
        {
            // Added in code: a tree of its own. An instance parented here from outside belongs to the element that holds it.
            for (int i = 0; i < visual.Children.Count; i++)
            {
                if (visual.Children[i].Tag is not InstanceSave)
                {
                    Build(visual.Children[i]);
                }
            }
        }

        if (visual.ElementSave is { } element)
        {
            foreach (StateSave state in GetDefaultStates(element))
            {
                Apply(values, state, WriteMode.InOrder, 0);
            }
        }
        values.LastOwnWrite = _order;
        _inBuildOrder.Add(values);
        return values;
    }

    // Base first. A standard element's state counts only when it picks a category state.
    private List<StateSave> GetDefaultStates(ElementSave element)
    {
        if (!_defaultStates.TryGetValue(element, out List<StateSave>? states))
        {
            states = new List<StateSave>();
            HashSet<ElementSave> visited = new HashSet<ElementSave>();
            for (ElementSave? current = element; current != null && visited.Add(current); current = ObjectFinder.Self.GetBaseElement(current))
            {
                if (current.DefaultState is { } state
                    && (current is not StandardElementSave
                        || state.Variables.Exists(variable => variable.Value is string && variable.IsState(current))))
                {
                    states.Insert(0, state);
                }
            }
            _defaultStates[element] = states;
        }
        return states;
    }

    private void Apply(VisualValues visual, StateSave state, WriteMode mode, int limit)
    {
        // A state that picks itself applies once, as in a build. The same state can be on two visuals at a time only when
        // one of them holds the other, which a build skips.
        if (visual.Visual.ElementSave is not { } element || !_applying.Add(state))
        {
            return;
        }
        foreach (SplitVariable variable in GetOrderedVariables(state, element))
        {
            if (variable.Instance == null)
            {
                Write(visual, null, variable.Name, variable.Variable, mode, limit);
            }
            else if (visual.Instances.TryGetValue(variable.Instance, out VisualValues? instance))
            {
                Write(instance, visual, variable.Name, variable.Variable, mode, limit);
            }
        }
        foreach (string target in GetLineTargets(state))
        {
            Write(visual, null, target, null, mode, limit);
        }
        _applying.Remove(state);
    }

    private SplitVariable[] GetOrderedVariables(StateSave state, ElementSave element)
    {
        if (!_orderedVariables.TryGetValue((state, element), out SplitVariable[]? variables))
        {
            // A standard element's own value is what a variable holds that nothing sets, so it only matters over a state the
            // same default state picks.
            StandardElementSave? standard = state.ParentContainer is StandardElementSave owner && owner.DefaultState == state ? owner : null;
            HashSet<string>? setByStates = standard == null ? null : new HashSet<string>(
                standard.Categories.SelectMany(category => category.States).SelectMany(other => other.Variables).Select(variable => variable.Name));

            StateApplyOrder order = StateApplyOrder.Rent();
            try
            {
                order.Fill(state, element);
                variables = order.Ordered.FindAll(variable => variable.IsAppliedWhenStateApplies(state)
                        && (standard == null || variable.IsState(standard) || setByStates!.Contains(variable.Name)))
                    .ConvertAll(variable => new SplitVariable(variable)).ToArray();
            }
            finally
            {
                StateApplyOrder.Return(order);
            }
            _orderedVariables[(state, element)] = variables;
        }
        return variables;
    }

    // A generated visual exposes its names as C# properties and keeps no list, so its names come from the element.
    private Dictionary<string, string>? GetExposedVariables(GraphicalUiElement visual)
    {
        if (visual.OwnExposedVariables is { } own)
        {
            return own;
        }
        if (visual.ElementSave is not { } element || element is StandardElementSave)
        {
            return null;
        }
        if (!_exposedVariables.TryGetValue(element, out Dictionary<string, string>? exposed))
        {
            foreach (StateSave state in GetDefaultStates(element))
            {
                foreach (VariableSave variable in state.Variables)
                {
                    if (!string.IsNullOrEmpty(variable.ExposedAsName))
                    {
                        (exposed ??= new Dictionary<string, string>(StringComparer.Ordinal))[variable.ExposedAsName!] = variable.Name;
                    }
                }
            }
            _exposedVariables[element] = exposed;
        }
        return exposed;
    }

    private List<string> GetLineTargets(StateSave state)
    {
        if (!_lineTargets.TryGetValue(state, out List<string>? targets))
        {
            targets = new List<string>(GumHotReloadManager.GetRowTargets(state));
            _lineTargets[state] = targets;
        }
        return targets;
    }

    // Follows the name to the visual that holds the variable, as SetProperty does. A null variable is a reference line's.
    private void Write(VisualValues visual, VisualValues? container, string name, VariableSave? variable, WriteMode mode, int limit)
    {
        while (true)
        {
            string path = GetExposedVariables(visual.Visual) is { } exposed && exposed.TryGetValue(name, out string? behind) ? behind : name;
            int dot = path.IndexOf('.');
            if (dot < 0)
            {
                if (!ReferenceEquals(path, name))
                {
                    return;
                }
                break;
            }
            if (!visual.Instances.TryGetValue(path.Substring(0, dot), out VisualValues? instance))
            {
                return;
            }
            container = visual;
            visual = instance;
            name = path.Substring(dot + 1);
        }

        if (variable == null)
        {
            (visual.LineTargets ??= new HashSet<string>(StringComparer.Ordinal)).Add(name);
            return;
        }

        const string stateSuffix = "State";
        if (variable.Value is string text)
        {
            if (name.Length > stateSuffix.Length && name.EndsWith(stateSuffix, StringComparison.Ordinal))
            {
                string categoryName = name.Substring(0, name.Length - stateSuffix.Length);
                if (visual.Visual.TryGetCategory(categoryName, out StateSaveCategory? category))
                {
                    if (category.States.FindByName(text) is { } state)
                    {
                        if (mode == WriteMode.InOrder)
                        {
                            (visual.Picks ??= new Dictionary<string, string>(StringComparer.Ordinal))[categoryName] = text;
                        }
                        Apply(visual, state, mode, limit);
                    }
                    return;
                }
            }
            // A Parent that names no instance changes nothing.
            if (name == "Parent" && text.Length > 0 && container?.Visual.GetGraphicalUiElementByName(text) == null)
            {
                return;
            }
        }

        switch (mode)
        {
            case WriteMode.FromCodePick:
                (visual.FromCodePicks ??= new Dictionary<string, VariableSave>(StringComparer.Ordinal))[name] = variable;
                break;
            case WriteMode.UnderContainers:
                if (!visual.Written.TryGetValue(name, out WrittenValue written) || written.Order <= limit)
                {
                    visual.Written[name] = new WrittenValue(variable, limit);
                }
                break;
            default:
                visual.Written[name] = new WrittenValue(variable, ++_order);
                break;
        }
    }

    private void AddStatesTheProjectDidNotPick(VisualValues visual, HotReloadBuildValues? before)
    {
        VisualValues? old = null;
        before?._byVisual.TryGetValue(visual.Visual, out old);
        if (old != null)
        {
            // The reload applied the new picks, so only the tree before it tells which states were not the project's.
            visual.OtherStates = old.OtherStates;
        }
        else if (visual.Visual.AppliedCategoryStates is { } appliedStates)
        {
            foreach (KeyValuePair<string, string> applied in appliedStates)
            {
                if (!Equals(FindPick(visual, applied.Key), applied.Value))
                {
                    (visual.OtherStates ??= new List<AppliedState>()).Add(new AppliedState(
                        applied.Key, applied.Value, visual.Visual.IsBuildTimeCategoryState(applied.Key)));
                }
            }
        }

        foreach (AppliedState applied in visual.OtherStates ?? new List<AppliedState>())
        {
            string? pick = FindPick(visual, applied.Category);
            // A pick the edit changed replaces the state code picked.
            bool isReplaced = !applied.IsBuildTime && old != null && pick != null && pick != FindPick(old, applied.Category);
            if (isReplaced || pick == applied.State
                || !visual.Visual.TryGetCategory(applied.Category, out StateSaveCategory? category)
                || category.States.FindByName(applied.State) is not { } state)
            {
                continue;
            }
            Apply(visual, state, applied.IsBuildTime ? WriteMode.UnderContainers : WriteMode.FromCodePick, visual.LastOwnWrite);
        }
    }

    private static string? FindPick(VisualValues visual, string category) =>
        visual.Picks != null && visual.Picks.TryGetValue(category, out string? state) ? state : null;

    // ---- Correcting ----

    /// <summary>
    /// Records each visual as in the state the new project picks, or in none when the edit removed the pick. A state code
    /// picked stays.
    /// </summary>
    public void RecordPicks(HotReloadBuildValues before)
    {
        foreach (VisualValues visual in _inBuildOrder)
        {
            if (!before._byVisual.TryGetValue(visual.Visual, out VisualValues? old) || old.Picks == null)
            {
                continue;
            }
            foreach (string category in old.Picks.Keys)
            {
                bool isOther = visual.OtherStates?.Exists(applied => applied.Category == category) == true;
                string? pick = FindPick(visual, category);
                if (!isOther && visual.Visual.GetAppliedState(category) != pick)
                {
                    visual.Visual.RecordProjectPick(category, pick);
                }
            }
        }
    }

    /// <summary>
    /// Sets every variable whose value a build of the new project (this) and of the old one (<paramref name="before"/>)
    /// disagree on, or that the reload wrote (<paramref name="reloadWrites"/>) with another value than a build leaves.
    /// Any other variable keeps its live value, such as one set in code. A visual the reload created has no old value to keep.
    /// </summary>
    public void CorrectAfterReload(HotReloadBuildValues before, Dictionary<GraphicalUiElement, Dictionary<string, object?>> reloadWrites)
    {
        foreach (VisualValues visual in _inBuildOrder)
        {
            before._byVisual.TryGetValue(visual.Visual, out VisualValues? old);
            reloadWrites.TryGetValue(visual.Visual, out Dictionary<string, object?>? writes);
            StateSave? corrections = null;
            void Correct(string name, VariableSave? target)
            {
                if (visual.LineTargets?.Contains(name) == true || old?.LineTargets?.Contains(name) == true)
                {
                    return;
                }
                object? value = target?.Value;
                bool isWritten = false;
                object? lastWritten = null;
                if (writes != null)
                {
                    isWritten = writes.TryGetValue(name, out lastWritten);
                }
                bool isChanged = old == null || !GumHotReloadManager.ValuesMatch(GetValue(old, name), value);
                bool isWrong = isWritten ? !GumHotReloadManager.ValuesMatch(lastWritten, value) : isChanged;
                if (visual.FromCodePicks != null && visual.FromCodePicks.TryGetValue(name, out VariableSave? fromCode))
                {
                    // The state's value or the files' may stay, but not one of a layer in between. The files' value goes
                    // over the state only when the edit changed it.
                    isWrong &= isWritten && !GumHotReloadManager.ValuesMatch(lastWritten, fromCode.Value);
                    if (!isChanged)
                    {
                        target = fromCode;
                        value = fromCode.Value;
                    }
                }
                if (!isWrong || target == null)
                {
                    return;
                }
                if (name == "Parent")
                {
                    // A state skips an element's own empty Parent.
                    visual.Visual.SetProperty(name, value);
                }
                else
                {
                    corrections ??= new StateSave { ParentContainer = visual.Visual.ElementSave };
                    corrections.Variables.Add(new VariableSave { Name = name, Type = target.Type, Value = value, SetsValue = true });
                }
            }

            foreach (KeyValuePair<string, WrittenValue> written in visual.Written)
            {
                Correct(written.Key, written.Value.Variable);
            }
            if (old != null)
            {
                foreach (KeyValuePair<string, WrittenValue> written in old.Written)
                {
                    if (!visual.Written.ContainsKey(written.Key))
                    {
                        // No layer sets it any more.
                        Correct(written.Key, GetUnsetValue(visual, written.Key, written.Value.Variable));
                    }
                }
            }
            if (corrections != null)
            {
                visual.Visual.ApplyState(corrections);
            }
        }
    }

    private static object? GetValue(VisualValues visual, string name) =>
        visual.Written.TryGetValue(name, out WrittenValue written) ? written.Variable.Value : GetUnsetValue(visual, name, null)?.Value;

    // What a variable holds that no layer sets: directly in the containing element for Parent, else the standard
    // element's value (a lookup from the element itself would also read the states it picks). Null when that is not known.
    private static VariableSave? GetUnsetValue(VisualValues visual, string name, VariableSave? lastSet)
    {
        if (name == "Parent")
        {
            return new VariableSave { Name = name, Type = "string", Value = "" };
        }
        object? value = ObjectFinder.Self.GetRootStandardElementSave(visual.Visual.ElementSave)?.DefaultState?.GetValue(name);
        return value != null || lastSet?.Type?.EndsWith("?", StringComparison.Ordinal) == true
            ? new VariableSave { Name = name, Type = lastSet?.Type, Value = value }
            : null;
    }
}

#endif
