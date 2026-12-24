using System;
using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Managers;
using GumRuntime;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// The open project as it was before a batch of its files was reloaded, or before an edit: every replaced copy in its place. Answers what the
/// behaviors' tool-only lines gave then, evaluating each element once.
/// </summary>
public sealed class ProjectBeforeReload
{
    private readonly IReadOnlyDictionary<ElementSave, ElementSave> _previousElements;
    private readonly ObjectFinder _finder;
    private readonly Dictionary<ElementSave, IReadOnlyList<(string Name, object Value)>> _writtenBefore;
    private readonly Dictionary<ElementSave, IReadOnlyList<(string Name, object Value)>> _writtenNow;

    /// <param name="project">The project as it is now.</param>
    /// <param name="previousElements">The copy the batch replaced, by the reloaded element.</param>
    /// <param name="previousBehaviors">The copy the batch replaced, by the reloaded behavior.</param>
    public ProjectBeforeReload(GumProjectSave project, IReadOnlyDictionary<ElementSave, ElementSave> previousElements,
        IReadOnlyDictionary<BehaviorSave, BehaviorSave> previousBehaviors)
    {
        List<T> WithPrevious<T>(IEnumerable<T> elements) where T : ElementSave =>
            elements.Select(item => previousElements.TryGetValue(item, out ElementSave? previous) ? (T)previous : item).ToList();

        _previousElements = previousElements;
        _writtenBefore = new Dictionary<ElementSave, IReadOnlyList<(string Name, object Value)>>();
        _writtenNow = new Dictionary<ElementSave, IReadOnlyList<(string Name, object Value)>>();
        _finder = new ObjectFinder
        {
            GumProjectSave = new GumProjectSave
            {
                FullFileName = project.FullFileName,
                Screens = WithPrevious(project.Screens),
                Components = WithPrevious(project.Components),
                StandardElements = WithPrevious(project.StandardElements),
                Behaviors = project.Behaviors.Select(item => previousBehaviors.GetValueOrDefault(item, item)).ToList(),
            }
        };
        // Nothing is added to it or renamed, and it is dropped with this object.
        _finder.EnableCache();
    }

    /// <summary>The default state <paramref name="element"/> had, or null when the batch did not reload it.</summary>
    internal StateSave? GetReplacedState(ElementSave element) => _previousElements.GetValueOrDefault(element)?.DefaultState;

    /// <summary>The names the behavior lines of <paramref name="component"/> wrote.</summary>
    public ISet<string> GetDrivenVariableNames(ComponentSave component)
    {
        using IDisposable before = ObjectFinder.UseOnThisThread(_finder);
        return _previousElements.GetValueOrDefault(component, component) is ComponentSave previous
            ? BehaviorToolOnlyReferencesApplier.GetDrivenVariableNames(previous)
            : new HashSet<string>();
    }

    /// <summary>Whether a line gave <paramref name="value"/> for <paramref name="name"/> in <paramref name="element"/>.</summary>
    internal bool IsWrittenByLine(ElementSave element, string name, object? value)
    {
        if (!_writtenBefore.TryGetValue(element, out IReadOnlyList<(string Name, object Value)>? written))
        {
            using IDisposable before = ObjectFinder.UseOnThisThread(_finder);
            written = BehaviorToolOnlyReferencesApplier.GetValuesTheLinesStore(_previousElements.GetValueOrDefault(element, element));
            _writtenBefore[element] = written;
        }
        return Contains(written, name, value);
    }

    /// <summary>
    /// <see cref="IsWrittenByLine"/>, or whether a line gives that value now. <paramref name="element"/> has to be up to date.
    /// </summary>
    internal bool IsOrWasWrittenByLine(ElementSave element, string name, object? value)
    {
        if (IsWrittenByLine(element, name, value))
        {
            return true;
        }
        if (!_writtenNow.TryGetValue(element, out IReadOnlyList<(string Name, object Value)>? written))
        {
            written = BehaviorToolOnlyReferencesApplier.GetValuesTheLinesStore(element);
            _writtenNow[element] = written;
        }
        return Contains(written, name, value);
    }

    private static bool Contains(IReadOnlyList<(string Name, object Value)> written, string name, object? value) =>
        written.Any(item => item.Name == name && ElementSaveExtensions.ValueEquality(item.Value, value));
}
