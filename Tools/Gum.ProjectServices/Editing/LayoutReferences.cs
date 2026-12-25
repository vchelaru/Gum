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
            Moved = new HashSet<Line>();
        }

        public ReferenceRow Row { get; }
        public string Name => Row.WrittenName;
        public object? Value { get; set; }
        public bool NeedsEvaluation { get; set; }
        public bool IsQueued { get; set; }
        public VariableSave? StoredBefore { get; set; }
        public object? ShownBefore { get; set; }

        /// <summary>The lines whose inputs this one changed.</summary>
        public HashSet<Line> Moved { get; }

        /// <summary>What this line does changes its own input, directly or through others.</summary>
        public bool FeedsItself { get; set; }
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
    /// <param name="element">The element that has the rows.</param>
    /// <param name="state">One of its states.</param>
    /// <param name="filter">Gives the rows to keep out of those found, or null to keep all.</param>
    public static LayoutReferences? Find(ElementSave element, StateSave state, Func<List<ReferenceRow>, List<ReferenceRow>>? filter = null)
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
        return new LayoutReferences(element, state, filter?.Invoke(rows) ?? rows);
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
    /// Evaluates the rows whose inputs changed and puts what they give on the displayed tree, until nothing changes. Rows
    /// that feed themselves, directly or through each other, have no final value and keep the one they had.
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
            // This ends: a line that comes back again and again is one that feeds itself, and that one is taken out.
            while (getLiveRoot() is { } current)
            {
                if (current != root)
                {
                    Pause(root, false);
                    if (root == null)
                    {
                        _lines.ForEach(line => line.ShownBefore = ReadShown(line, current));
                    }
                    root = current;
                    Pause(root, true);
                    FindLayoutSources(root);
                    FollowLayout(cause: null);
                    _lines.ForEach(Enqueue);
                }
                if (_queue.Count == 0)
                {
                    break;
                }
                Line line = _queue.Dequeue();
                line.IsQueued = false;
                if (line.FeedsItself)
                {
                    Show(line, line.ShownBefore, root);
                }
                else
                {
                    if (line.NeedsEvaluation)
                    {
                        Evaluate(line, root, isFullCommit);
                    }
                    Show(line, line.Value, root);
                }
                FollowLayout(line);
                TakeOutLoopThrough(line, root);
            }
            return _lines.Where(line => !VariableReferenceCascade.IsSameValue(line.StoredBefore?.Value, _state.GetValue(line.Name)))
                .Select(line => line.Name).ToList();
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

    // cause: the line that changed what the name stands for, or null.
    private void EnqueueReaders(string name, Line? cause)
    {
        if (_readers.TryGetValue(name, out List<Line>? readers))
        {
            foreach (Line reader in readers.Where(reader => !reader.FeedsItself))
            {
                reader.NeedsEvaluation = true;
                Enqueue(reader);
                if (cause?.FeedsItself == false)
                {
                    cause.Moved.Add(reader);
                }
            }
        }
    }

    private void EnqueueReadersOfResult(Line line, Line? cause)
    {
        foreach (string name in line.Row.WrittenAliases.Prepend(line.Name))
        {
            EnqueueReaders(name, cause);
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
            EnqueueReadersOfResult(line, cause: line);
        }
    }

    private void Show(Line line, object? value, GraphicalUiElement root)
    {
        ReferenceRow row = line.Row;
        // A line of a category state applied on top of the Default state sets it instead.
        if (value == null || (_state == _element.DefaultState && root.IsWrittenByPickedState(row.SourceObject, row.Left)))
        {
            return;
        }
        if (!VariableReferenceCascade.IsSameValue(ReadShown(line, root), value))
        {
            FindOwner(line, root)?.SetProperty(row.Left, value);
        }
    }

    private static object? ReadShown(Line line, GraphicalUiElement root) =>
        FindOwner(line, root) is { } owner && owner.TryGetPropertyExact(line.Row.Left, out object? shown) ? shown : null;

    private static GraphicalUiElement? FindOwner(Line line, GraphicalUiElement root) =>
        string.IsNullOrEmpty(line.Row.SourceObject) ? root : root.GetGraphicalUiElementByName(line.Row.SourceObject!);

    // When what the line changed led back to it, every line on the way gets back what it had, and the others go on.
    private void TakeOutLoopThrough(Line line, GraphicalUiElement root)
    {
        HashSet<Line> reached = FindReached(line);
        if (!reached.Contains(line))
        {
            return;
        }
        HashSet<Line> loop = reached.Where(item => FindReached(item).Contains(line)).ToHashSet();
        foreach (Line item in loop)
        {
            item.FeedsItself = true;
        }
        // In evaluation order, so a value is not replaced by a line that reads one restored after it.
        foreach (Line item in _lines.Where(loop.Contains))
        {
            RestoreStored(item);
            Show(item, item.ShownBefore, root);
            EnqueueReadersOfResult(item, cause: null);
        }
        FollowLayout(cause: null);
    }

    private static HashSet<Line> FindReached(Line start)
    {
        HashSet<Line> reached = new HashSet<Line>();
        Stack<Line> open = new Stack<Line>(start.Moved);
        while (open.Count > 0)
        {
            Line line = open.Pop();
            if (reached.Add(line))
            {
                foreach (Line moved in line.Moved)
                {
                    open.Push(moved);
                }
            }
        }
        return reached;
    }

    private void RestoreStored(Line line)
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

    private void FollowLayout(Line? cause) => ReadLayout().ForEach(name => EnqueueReaders(name, cause));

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
