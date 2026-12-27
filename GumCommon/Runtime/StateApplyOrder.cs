using System.Collections.Generic;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;

namespace GumRuntime;

/// <summary>
/// Orders a state's value-setting variables for ApplyState: Parent variables first, by the index of the instance
/// they move (stable), so children are added in instance order; then every other variable once (a variable object
/// listed twice applies at its first position), with category-state variables ahead of the rest (stable), so a plain
/// variable overrides what a state it is listed with sets. An instance's Forms property whose setter applies a category
/// state (a ScrollBar's Orientation) goes ahead of the other states picked for that instance and of every plain variable,
/// so what the instance sets shows over that state (<see cref="SetterEnd"/>). Instances are pooled per nesting level, because ApplyState
/// re-enters through a state variable.
/// </summary>
internal sealed class StateApplyOrder
{
    /// <summary>How many times an instance's element was looked up to decide IsState. Counts work for tests.</summary>
    internal static int InstanceElementLookups;

    public readonly List<VariableSave> Ordered;
    private readonly List<VariableSave> _plain;
    // The properties whose setter applies a state, with the state variable each one writes.
    private readonly List<(VariableSave Variable, string StateVariable)> _setters;
    private readonly List<int> _parentKeys;
    // A 1024-bit filter over the variables already ordered, keyed by identity hash. A clear bit proves the
    // variable is new; a set bit is confirmed by scanning the lists. Cheaper than a HashSet for a state's
    // 25-65 variables, where a repeated variable object is rare.
    private readonly ulong[] _seenBits;

    // The instance whose variables were last classified. A state lists an instance's variables together, so each
    // run of them looks the instance and its element up once. Reset on every Fill.
    private string? _runSourceObject;
    private ElementSave? _runElement;
    private bool _runElementExposesVariables;
    // Whether the run's element has a null-named category: the answer for every name not ending in "State".
    // Looked up on first use.
    private bool? _runNullNamedCategoryFound;

    /// <summary>
    /// How many of <see cref="Ordered"/> come up to and including the last property whose setter applies a state; 0 when
    /// there is none.
    /// </summary>
    public int SetterEnd { get; private set; }

    // ThreadStatic because screens can be built on a loading thread while the game thread changes states.
    [System.ThreadStatic]
    private static List<StateApplyOrder>? _pool;
    [System.ThreadStatic]
    private static int _depth;

    private StateApplyOrder()
    {
        Ordered = new List<VariableSave>();
        _plain = new List<VariableSave>();
        _setters = new List<(VariableSave, string)>();
        _parentKeys = new List<int>();
        _seenBits = new ulong[16];
    }

    public static StateApplyOrder Rent()
    {
        List<StateApplyOrder> pool = _pool ??= new List<StateApplyOrder>();
        if (_depth == pool.Count)
        {
            pool.Add(new StateApplyOrder());
        }
        return pool[_depth++];
    }

    public static void Return(StateApplyOrder order)
    {
        // Cleared so the pool does not keep a removed element's variables alive.
        order.Ordered.Clear();
        order._plain.Clear();
        order._setters.Clear();
        order.SetterEnd = 0;
        order._parentKeys.Clear();
        order.ResetRun();
        _depth--;
    }

    /// <summary>
    /// Fills <see cref="Ordered"/> with <paramref name="state"/>'s value-setting variables in apply order.
    /// <paramref name="owner"/> is the element of the instance the state is applied to; its instance list orders
    /// the Parent variables.
    /// </summary>
    public void Fill(StateSave state, ElementSave? owner)
    {
        ResetRun();
        System.Array.Clear(_seenBits, 0, _seenBits.Length);
        List<VariableSave> variables = state.Variables;
        // Even though state-setting variables on the parent are allowed, states on the contained
        // objects are set too; both go before the plain variables.
        ElementSave? container = state.ParentContainer;

        // One pass: Ordered holds the Parent variables (sorted) followed by the state variables; the plain
        // variables collect in _plain and are appended at the end.
        int parentCount = 0;
        for (int i = 0; i < variables.Count; i++)
        {
            VariableSave variable = variables[i];
            if (!variable.SetsValue)
            {
                continue;
            }
            if (variable.GetRootName() == "Parent")
            {
                // Insertion sort keeps equal keys in list order. Each key is an O(instances) scan, so it is
                // computed once and kept beside its variable.
                int key = GetOrderedIndexForParentVariable(variable, owner);
                int insertAt = parentCount;
                while (insertAt > 0 && _parentKeys[insertAt - 1] > key)
                {
                    insertAt--;
                }
                Ordered.Insert(insertAt, variable);
                _parentKeys.Insert(insertAt, key);
                parentCount++;
                continue;
            }
            if (!AddSeen(variable, parentCount))
            {
                continue;
            }
            if (container != null && IsState(variable, container))
            {
                Ordered.Add(variable);
            }
            else
            {
                _plain.Add(variable);
#if !FRB
                // IsState has looked up the instance's element. The element's own variables have none: its control
                // does not exist yet when they apply.
                if (container != null && _runElement != null && variable.SourceObject == _runSourceObject &&
                    Gum.ProjectServices.FormsSetterProperties.FindStateVariable(_runElement, variable.GetRootName()) is { } stateVariable)
                {
                    _setters.Add((variable, stateVariable));
                }
#endif
            }
        }

        if (_setters.Count > 0)
        {
            MoveSettersAheadOfOtherPicks(parentCount, container!);
        }
        Ordered.AddRange(_plain);
    }

    // A stored state of the setter's own category stays ahead of it, as the setter replaces that one.
    private void MoveSettersAheadOfOtherPicks(int firstState, ElementSave container)
    {
        HashSet<string> written = new HashSet<string>();
        HashSet<string> owners = new HashSet<string>();
        foreach ((VariableSave setter, string stateVariable) in _setters)
        {
            string owner = GetOwner(ElementSaveExtensionMethods.GetPathBehindExposed(container, setter.Name));
            owners.Add(owner);
            written.Add(owner + stateVariable);
        }

        List<VariableSave> otherPicks = new List<VariableSave>();
        for (int i = firstState; i < Ordered.Count; i++)
        {
            string path = ElementSaveExtensionMethods.GetPathBehindExposed(container, Ordered[i].Name);
            if (owners.Contains(GetOwner(path)) && !written.Contains(path))
            {
                otherPicks.Add(Ordered[i]);
                Ordered.RemoveAt(i--);
            }
        }

        foreach ((VariableSave setter, _) in _setters)
        {
            _plain.Remove(setter);
            Ordered.Add(setter);
        }
        SetterEnd = Ordered.Count;
        Ordered.AddRange(otherPicks);
    }

    // The path of the visual a variable is on, with the last dot.
    private static string GetOwner(string path) => path.Substring(0, path.LastIndexOf('.') + 1);

    // False when variable is already in Ordered (past the Parent variables) or _plain.
    private bool AddSeen(VariableSave variable, int parentCount)
    {
        int hash = System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(variable);
        ulong bit = 1UL << (hash & 63);
        ref ulong word = ref _seenBits[(hash >> 6) & 15];
        if ((word & bit) == 0)
        {
            word |= bit;
            return true;
        }
        for (int i = parentCount; i < Ordered.Count; i++)
        {
            if (ReferenceEquals(Ordered[i], variable))
            {
                return false;
            }
        }
        for (int i = 0; i < _plain.Count; i++)
        {
            if (ReferenceEquals(_plain[i], variable))
            {
                return false;
            }
        }
        return true;
    }

    // Same answer as variable.IsState(container), with the instance and its element looked up once per run.
    private bool IsState(VariableSave variable, ElementSave container)
    {
        string? sourceObject = variable.SourceObject;
        if (string.IsNullOrEmpty(sourceObject))
        {
            // IsState's own early out, without its out parameters and checks.
            return VariableSaveExtensionMethods.EndsWithState(variable.GetRootName()) && variable.IsState(container);
        }
        if (sourceObject != _runSourceObject)
        {
            InstanceElementLookups++;
            _runSourceObject = sourceObject;
            InstanceSave? instance = container.GetInstance(sourceObject);
            _runElement = instance == null ? null : ObjectFinder.Self.GetElementSave(instance);
            _runElementExposesVariables = _runElement != null && ElementSaveExtensionMethods.ExposesAnyVariable(_runElement);
            _runNullNamedCategoryFound = null;
        }
        if (_runElement == null)
        {
            return false;
        }
        string rootName = variable.GetRootName();
        if (_runNullNamedCategoryFound == null && !VariableSaveExtensionMethods.EndsWithState(rootName))
        {
            _runNullNamedCategoryFound = _runElement.GetStateSaveCategoryRecursively((string?)null) != null;
        }
        return VariableSaveExtensionMethods.IsStateOnInstanceElement(rootName, _runElement,
            scanExposedVariables: _runElementExposesVariables, out _, out _, recursive: true, _runNullNamedCategoryFound);
    }

    private void ResetRun()
    {
        _runSourceObject = null;
        _runElement = null;
        _runElementExposesVariables = false;
        _runNullNamedCategoryFound = null;
    }

    private static int GetOrderedIndexForParentVariable(VariableSave item, ElementSave? owner)
    {
        // An element created in code has no instances to order by.
        if (owner == null)
        {
            return -1;
        }
        string? objectName = item.SourceObject;
        List<InstanceSave> instances = owner.Instances;
        for (int i = 0; i < instances.Count; i++)
        {
            if (objectName == instances[i].Name)
            {
                return i;
            }
        }
        return -1;
    }
}
