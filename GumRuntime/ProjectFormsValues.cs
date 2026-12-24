using System;
using System.Collections.Generic;
using System.Linq;
#if FRB
using InteractiveGue = Gum.Wireframe.GraphicalUiElement;
#endif

namespace Gum.Wireframe;

/// <summary>
/// What the project last gave each property of one visual's Forms control. It tells a value the control holds because of
/// the project from one that code or the player set.
/// </summary>
internal sealed class ProjectFormsValues
{
    private sealed class Entry
    {
        // The value of the outermost element that gives one, and that element's name ("" for the visual's own).
        public object? Given;
        public string Source = "";

        // What the control held after the project's writes. It can differ from Given: a Maximum limits a Value.
        public object? Settled;
        public bool IsSettled;

        public bool IsCodeValue;
    }

    private readonly Dictionary<string, Entry> _entries = new Dictionary<string, Entry>();
    private int _changeDepth;

    public bool IsChangeRunning => _changeDepth > 0;

    public ProjectFormsValues Clone()
    {
        ProjectFormsValues clone = new ProjectFormsValues();
        foreach (KeyValuePair<string, Entry> pair in _entries)
        {
            clone._entries[pair.Key] = new Entry
            {
                Given = pair.Value.Given,
                Source = pair.Value.Source,
                Settled = pair.Value.Settled,
                IsSettled = pair.Value.IsSettled
            };
        }
        return clone;
    }

    public void Record(string property, string source, object? value)
    {
        if (!_entries.TryGetValue(property, out Entry? entry))
        {
            entry = new Entry();
            _entries[property] = entry;
        }
        entry.Given = value;
        entry.Source = source;
        // The write that follows replaces a code value.
        entry.IsSettled = false;
        entry.IsCodeValue = false;
    }

    /// <summary>
    /// Starts a change the project or the control itself makes. A value it moves is not a code value, unless it already
    /// was one. Each call is paired with <see cref="EndChange"/>.
    /// </summary>
    public void BeginChange(object? formsControl)
    {
        _changeDepth++;
        if (_changeDepth > 1)
        {
            return;
        }
        foreach (KeyValuePair<string, Entry> pair in _entries)
        {
            pair.Value.IsCodeValue = formsControl != null && pair.Value.IsSettled &&
                !Equals(GraphicalUiElement.ReadFormsProperty(formsControl, pair.Key), pair.Value.Settled);
        }
    }

    public void EndChange(object? formsControl)
    {
        _changeDepth--;
        if (_changeDepth > 0 || formsControl == null)
        {
            return;
        }
        foreach (KeyValuePair<string, Entry> pair in _entries)
        {
            if (!pair.Value.IsCodeValue)
            {
                pair.Value.Settled = GraphicalUiElement.ReadFormsProperty(formsControl, pair.Key);
                pair.Value.IsSettled = true;
            }
        }
    }

    /// <summary>Forgets what the previous control held, for a visual that gets another one.</summary>
    public void ForgetSettled()
    {
        foreach (Entry entry in _entries.Values)
        {
            entry.IsSettled = false;
        }
    }

    public bool IsCodeValue(string property) => _entries.TryGetValue(property, out Entry? entry) && entry.IsCodeValue;

    public bool IsGiven(string property, object? value) =>
        _entries.TryGetValue(property, out Entry? entry) && Equals(entry.Given, value);

    public string? GetSource(string property) => _entries.TryGetValue(property, out Entry? entry) ? entry.Source : null;
}

/// <summary>A running change made by the project or the control itself. See <see cref="ProjectFormsValues.BeginChange"/>.</summary>
internal readonly struct ProjectFormsChange : IDisposable
{
    private readonly GraphicalUiElement? _visual;
    private readonly ProjectFormsValues? _values;

    public ProjectFormsChange(GraphicalUiElement visual, ProjectFormsValues? values)
    {
        _visual = visual;
        _values = values;
        values?.BeginChange((visual as InteractiveGue)?.FormsControlAsObject);
    }

    public void Dispose() => _values?.EndChange((_visual as InteractiveGue)?.FormsControlAsObject);
}

/// <summary>
/// The Forms properties one RefreshStyles is about to write. The default states are applied first, which only collects
/// the writes, so each control can be compared with what the project gave it before.
/// </summary>
internal sealed class ProjectFormsRefresh
{
    private sealed class Write
    {
        public Write(InteractiveGue visual, string property, string source, object? value)
        {
            Visual = visual;
            Property = property;
            Source = source;
            Value = value;
        }

        public InteractiveGue Visual { get; }
        public string Property { get; }
        public string Source { get; }
        public object? Value { get; }
    }

    private readonly List<Write> _writes = new List<Write>();

    private readonly HashSet<GraphicalUiElement> _appliedElements = new HashSet<GraphicalUiElement>();

    public void MarkApplied(GraphicalUiElement element) => _appliedElements.Add(element);

    public void Add(InteractiveGue visual, string property, string source, object? value) =>
        _writes.Add(new Write(visual, property, source, value));

    /// <summary>
    /// Writes the collected values in order. A value code or the player set stays unless the project now gives another one.
    /// </summary>
    public void Apply()
    {
        List<InteractiveGue> visuals = _writes.Select(write => write.Visual).Distinct().ToList();
        foreach (InteractiveGue visual in visuals)
        {
            visual.GetOrCreateProjectFormsValues().BeginChange(visual.FormsControlAsObject);
        }
        try
        {
            ApplyWrites();
        }
        finally
        {
            foreach (InteractiveGue visual in visuals)
            {
                visual.GetOrCreateProjectFormsValues().EndChange(visual.FormsControlAsObject);
            }
        }
    }

    private void ApplyWrites()
    {
        List<Write> lastWrites = _writes.GroupBy(write => (write.Visual, write.Property)).Select(group => group.Last()).ToList();
        HashSet<Write> kept = new HashSet<Write>(lastWrites.Where(IsCodeValueKept));
        List<Write> toWrite = _writes;
        if (kept.Count > 0)
        {
            // An outer element's value can follow an inner one's. Writing both would move what is kept for a moment: a
            // Maximum limits a Value, a checked radio button unchecks the others. So only the last ones are written.
            HashSet<InteractiveGue> changing = new HashSet<InteractiveGue>(
                lastWrites.Where(write => !kept.Contains(write) && !IsHeld(write)).Select(write => write.Visual));
            HashSet<Write> last = new HashSet<Write>(lastWrites);
            toWrite = _writes.Where(write => last.Contains(write) && !kept.Contains(write) && changing.Contains(write.Visual)).ToList();
        }

        foreach (Write write in toWrite)
        {
            write.Visual.SetProperty(write.Property, write.Value);
        }

#if !FRB
        // Applying the default states reported the project's value to the references that read these.
        foreach (Write write in lastWrites)
        {
            write.Visual.ReportFormsPropertyChanged(write.Property);
        }
#endif
    }

    // Also records what the project gives now, if it does not keep the value.
    private bool IsCodeValueKept(Write write)
    {
        ProjectFormsValues values = write.Visual.GetOrCreateProjectFormsValues();
        bool isOuterElementLeftOut = IsGivenByElementLeftOut(write.Visual, values.GetSource(write.Property), write.Source);
        if (values.IsCodeValue(write.Property) && (isOuterElementLeftOut || values.IsGiven(write.Property, write.Value)))
        {
            return true;
        }
        if (!isOuterElementLeftOut)
        {
            values.Record(write.Property, write.Source, write.Value);
        }
        return false;
    }

    // Whether an element around the refreshed part gives the property. It is not applied now, but still gives its value.
    private bool IsGivenByElementLeftOut(GraphicalUiElement visual, string? lastSource, string source)
    {
        if (string.IsNullOrEmpty(lastSource) || lastSource == source)
        {
            return false;
        }

        GraphicalUiElement? container = visual.ElementGueContainingThis;
        while (container != null && container.ElementSave?.Name != lastSource)
        {
            container = container.ElementGueContainingThis;
        }
        return container != null && !_appliedElements.Contains(container);
    }

    private static bool IsHeld(Write write)
    {
        object? current = GraphicalUiElement.ReadFormsProperty(write.Visual.FormsControlAsObject!, write.Property);
        if (Equals(current, write.Value))
        {
            return true;
        }
        if (current == null || write.Value is not IConvertible || current.GetType().IsEnum)
        {
            return false;
        }
        try
        {
            return Equals(current, Convert.ChangeType(write.Value, current.GetType()));
        }
        catch (Exception)
        {
            // The property cannot take the value; the write finds that out and leaves it.
            return false;
        }
    }
}
