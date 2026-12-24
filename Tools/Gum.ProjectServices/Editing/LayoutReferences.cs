using System;
using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Wireframe;
using GumRuntime;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// The reference rows of one state that read a layout result (<c>AbsoluteWidth</c>, <c>Box.AbsoluteRight</c>), and the rows
/// that read their results. What they write can move what they read, so one evaluation is not enough to store what the
/// finished layout gives.
/// </summary>
public sealed class LayoutReferences
{
    private sealed class Line
    {
        public Line(ReferenceRow row)
        {
            Row = row;
            NeedsEvaluation = true;
        }

        public ReferenceRow Row { get; }
        public string Name => Row.WrittenName;
        public object? Value { get; set; }
        public bool NeedsEvaluation { get; set; }
        public bool IsQueued { get; set; }
        public VariableSave? StoredBefore { get; set; }
    }

    private readonly ElementSave _element;
    private readonly StateSave _state;
    private readonly VariableReferenceCascade _cascade;
    private readonly List<Line> _lines;
    private readonly Queue<Line> _queue;

    // The lines that read each name, a variable or a layout result.
    private readonly Dictionary<string, List<Line>> _readers;

    // The layout results the lines read, as they were when last looked at, and where the tree has them.
    private readonly Dictionary<string, float> _layoutValues;
    private readonly List<(string Name, GraphicalUiElement Target, Func<GraphicalUiElement, float> Selector)> _layoutSources;

    private LayoutReferences(ElementSave element, StateSave state, List<ReferenceRow> rows)
    {
        _element = element;
        _state = state;
        _cascade = new VariableReferenceCascade();
        _lines = rows.Select(row => new Line(row)).ToList();
        _queue = new Queue<Line>();
        _readers = new Dictionary<string, List<Line>>();
        _layoutValues = new Dictionary<string, float>();
        _layoutSources = new List<(string, GraphicalUiElement, Func<GraphicalUiElement, float>)>();
        foreach (Line line in _lines)
        {
            foreach (string read in line.Row.Reads.Distinct())
            {
                if (!_readers.TryGetValue(read, out List<Line>? readers))
                {
                    _readers[read] = readers = new List<Line>();
                }
                readers.Add(line);
            }
        }
    }

    /// <summary>The rows of <paramref name="state"/>, inherited ones included for a Default state. Null when none reads the layout.</summary>
    public static LayoutReferences? Find(ElementSave element, StateSave state)
    {
        // Only the graph of the default state is cached.
        VariableReferenceGraph graph = state == element.DefaultState
            ? VariableReferenceGraph.GetFor(element)
            : VariableReferenceGraph.GetForState(element, state);
        if (!graph.OrderedRows.Any(row => row.ReadsLiveLayout))
        {
            return null;
        }
        List<ReferenceRow> rows = new List<ReferenceRow>();
        VariableReferenceGraph.GetForApply(element, state).FindAffectedRows(Array.Empty<string>(), rows);
        // A standard element's rows are styling, which only an explicit call applies.
        rows.RemoveAll(row => row.DeclaredIn is StandardElementSave);
        return new LayoutReferences(element, state, rows);
    }

    /// <summary>Whether one of the rows writes the variable.</summary>
    public bool Writes(string variableName) => _lines.Any(line => line.Row.Writes(variableName));

    /// <summary>
    /// Call it right before every row is evaluated on <paramref name="root"/>: <see cref="Settle"/> then evaluates again only
    /// the rows whose layout results changed since.
    /// </summary>
    public void BeforeEvaluation(GraphicalUiElement root)
    {
        FindLayoutSources(root);
        ReadLayout();
        _lines.ForEach(line => line.NeedsEvaluation = false);
    }

    /// <summary>
    /// Evaluates the rows whose inputs changed and puts what they give on the displayed tree, until nothing changes.
    /// </summary>
    /// <param name="getLiveRoot">The element's displayed tree, which already shows the edit. A plugin can rebuild it meanwhile.</param>
    /// <param name="isFullCommit">False for a step of a drag.</param>
    /// <returns>The names of the stored values that changed.</returns>
    public IReadOnlyCollection<string> Settle(Func<GraphicalUiElement?> getLiveRoot, bool isFullCommit)
    {
        foreach (Line line in _lines)
        {
            line.Value = _state.GetValueRecursive(line.Name);
            line.StoredBefore = _state.GetVariableSave(line.Name)?.Clone();
        }

        GraphicalUiElement? root = null;
        try
        {
            for (int visits = 0; visits <= _lines.Count * (_lines.Count + 2) && getLiveRoot() is { } current; visits++)
            {
                if (current != root)
                {
                    Pause(root, false);
                    root = current;
                    Pause(root, true);
                    FindLayoutSources(root);
                    FollowLayout();
                    _lines.ForEach(Enqueue);
                }
                if (_queue.Count == 0)
                {
                    return _lines.Where(item => !VariableReferenceCascade.IsSameValue(item.StoredBefore?.Value, _state.GetValue(item.Name)))
                        .Select(item => item.Name).ToList();
                }
                Line line = _queue.Dequeue();
                line.IsQueued = false;
                if (line.NeedsEvaluation)
                {
                    Evaluate(line, root, isFullCommit);
                }
                if (Show(line, root))
                {
                    FollowLayout();
                }
            }

            foreach (Line line in _lines)
            {
                Restore(line, root);
            }
            return Array.Empty<string>();
        }
        finally
        {
            Pause(root, false);
        }
    }

    // The tree would evaluate all its rows after each layout. The default rows under a category state are not among _lines,
    // so there it has to.
    private void Pause(GraphicalUiElement? root, bool isPaused)
    {
        if (root != null && _state == _element.DefaultState)
        {
            root.IsLiveLayoutPaused = isPaused;
        }
    }

    private void Enqueue(Line line)
    {
        if (!line.IsQueued)
        {
            line.IsQueued = true;
            _queue.Enqueue(line);
        }
    }

    private void EnqueueReaders(string name)
    {
        if (_readers.TryGetValue(name, out List<Line>? readers))
        {
            foreach (Line reader in readers)
            {
                reader.NeedsEvaluation = true;
                Enqueue(reader);
            }
        }
    }

    private void Evaluate(Line line, GraphicalUiElement root, bool isFullCommit)
    {
        line.NeedsEvaluation = false;
        _cascade.ApplyRow(_element, _state, line.Row, root, isFullCommit);
        object? value = _state.GetValueRecursive(line.Name);
        if (!VariableReferenceCascade.IsSameValue(line.Value, value))
        {
            line.Value = value;
            EnqueueReaders(line.Name);
            Array.ForEach(line.Row.WrittenAliases, EnqueueReaders);
        }
    }

    // Puts the line's value on the tree. False when the tree has it already.
    private bool Show(Line line, GraphicalUiElement root)
    {
        ReferenceRow row = line.Row;
        // A line of a category state applied on top of the Default state sets it instead.
        if (line.Value == null || (_state == _element.DefaultState && root.IsWrittenByPickedState(row.SourceObject, row.Left)))
        {
            return false;
        }
        GraphicalUiElement? owner = string.IsNullOrEmpty(row.SourceObject) ? root : root.GetGraphicalUiElementByName(row.SourceObject!);
        if (owner == null || (owner.TryGetPropertyExact(row.Left, out object? shown) && VariableReferenceCascade.IsSameValue(shown, line.Value)))
        {
            return false;
        }
        owner.SetProperty(row.Left, line.Value);
        return true;
    }

    private void Restore(Line line, GraphicalUiElement? root)
    {
        // In its old place, so the saved file is the same as before.
        int index = _state.Variables.FindIndex(item => item.Name == line.Name);
        if (index >= 0)
        {
            _state.Variables.RemoveAt(index);
        }
        if (line.StoredBefore != null)
        {
            _state.Variables.Insert(index >= 0 ? index : _state.Variables.Count, line.StoredBefore);
        }
        line.Value = _state.GetValueRecursive(line.Name);
        if (root != null)
        {
            Show(line, root);
        }
    }

    private void FindLayoutSources(GraphicalUiElement root)
    {
        _layoutSources.Clear();
        foreach (string name in _readers.Keys)
        {
            if (LiveReferenceNames.FindAbsoluteValue(root, name) is { } source)
            {
                _layoutSources.Add((name, source.Target, source.Selector));
            }
        }
    }

    private void FollowLayout() => ReadLayout().ForEach(EnqueueReaders);

    // Returns the names of the layout results that changed.
    private List<string> ReadLayout()
    {
        List<string> changed = new List<string>();
        foreach ((string name, GraphicalUiElement target, Func<GraphicalUiElement, float> selector) in _layoutSources)
        {
            float value = selector(target);
            if (!_layoutValues.TryGetValue(name, out float last) || !last.Equals(value))
            {
                _layoutValues[name] = value;
                changed.Add(name);
            }
        }
        return changed;
    }
}
