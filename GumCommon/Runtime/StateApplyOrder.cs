using System.Collections.Generic;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;

namespace GumRuntime;

/// <summary>
/// Orders a state's value-setting variables for ApplyState: Parent variables first, by the index of the instance
/// they move (stable), so children are added in instance order; then every other variable once (a variable object
/// listed twice applies at its first position), with category-state variables ahead of the rest (stable), so a plain
/// variable overrides what a state it is listed with sets. Instances are pooled per nesting level, because ApplyState
/// re-enters through a state variable.
/// </summary>
internal sealed class StateApplyOrder
{
    /// <summary>How many times an instance's element was looked up to decide IsState. Counts work for tests.</summary>
    internal static int InstanceElementLookups;

    public readonly List<VariableSave> Ordered;
    private readonly List<VariableSave> _plain;
    private readonly List<int> _parentKeys;
    private readonly HashSet<VariableSave> _seen;

    // The instance whose variables were last classified. A state lists an instance's variables together, so each
    // run of them looks the instance and its element up once. Reset on every Fill.
    private string? _runSourceObject;
    private ElementSave? _runElement;
    private bool _runElementExposesVariables;
    // Whether the run's element has a null-named category: the answer for every name not ending in "State".
    // Looked up on first use.
    private bool? _runNullNamedCategoryFound;

    // ThreadStatic because screens can be built on a loading thread while the game thread changes states.
    [System.ThreadStatic]
    private static List<StateApplyOrder>? _pool;
    [System.ThreadStatic]
    private static int _depth;

    private StateApplyOrder()
    {
        Ordered = new List<VariableSave>();
        _plain = new List<VariableSave>();
        _parentKeys = new List<int>();
        _seen = new HashSet<VariableSave>();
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
        order._parentKeys.Clear();
        order._seen.Clear();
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
        List<VariableSave> variables = state.Variables;

        for (int i = 0; i < variables.Count; i++)
        {
            VariableSave variable = variables[i];
            if (variable.SetsValue && variable.GetRootName() == "Parent")
            {
                // Insertion sort keeps equal keys in list order. Each key is an O(instances) scan, so it is
                // computed once and kept beside its variable.
                int key = GetOrderedIndexForParentVariable(variable, owner);
                int insertAt = Ordered.Count;
                while (insertAt > 0 && _parentKeys[insertAt - 1] > key)
                {
                    insertAt--;
                }
                Ordered.Insert(insertAt, variable);
                _parentKeys.Insert(insertAt, key);
            }
        }

        // Even though state-setting variables on the parent are allowed, states on the contained
        // objects are set too; both go before the plain variables.
        ElementSave? container = state.ParentContainer;
        for (int i = 0; i < variables.Count; i++)
        {
            VariableSave variable = variables[i];
            if (!variable.SetsValue || variable.GetRootName() == "Parent" || !_seen.Add(variable))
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
            }
        }

        for (int i = 0; i < _plain.Count; i++)
        {
            Ordered.Add(_plain[i]);
        }
    }

    // Same answer as variable.IsState(container), with the instance and its element looked up once per run.
    private bool IsState(VariableSave variable, ElementSave container)
    {
        string? sourceObject = variable.SourceObject;
        if (string.IsNullOrEmpty(sourceObject))
        {
            return variable.IsState(container);
        }
        if (sourceObject != _runSourceObject)
        {
            InstanceElementLookups++;
            _runSourceObject = sourceObject;
            InstanceSave? instance = container.GetInstance(sourceObject);
            _runElement = instance == null ? null : ObjectFinder.Self.GetElementSave(instance.BaseType);
            _runElementExposesVariables = _runElement != null && ExposesVariables(_runElement);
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

    // True when the element's default state exposes any variable, or has no default state (IsStateOnInstanceElement
    // then throws, as IsState does).
    private static bool ExposesVariables(ElementSave element)
    {
        StateSave? defaultState = element.DefaultState;
        if (defaultState == null)
        {
            return true;
        }
        List<VariableSave> variables = defaultState.Variables;
        for (int i = 0; i < variables.Count; i++)
        {
            if (variables[i].ExposedAsName != null)
            {
                return true;
            }
        }
        return false;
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
