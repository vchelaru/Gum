using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Logic;
using Gum.Managers;
using GumRuntime;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Gum.ProjectServices.Editing;

/// <summary>What keeps a variable from being edited: one of the first four values.</summary>
/// <param name="Setter">The reference line that sets the variable.</param>
/// <param name="ForcedCategory">The category with a state that is always applied on top of the edited state.</param>
/// <param name="LockedInstance">The instance whose <see cref="InstanceSave.Locked"/> is on.</param>
/// <param name="InheritedInstance">The instance whose name and type come from the base element.</param>
/// <param name="CategoryOwner">The element that has <paramref name="ForcedCategory"/>.</param>
public sealed record VariableLock(ReferenceSetter? Setter = null, StateSaveCategory? ForcedCategory = null, InstanceSave? LockedInstance = null,
    InstanceSave? InheritedInstance = null, ElementSave? CategoryOwner = null)
{
    /// <summary>
    /// Whether the stored value can still be cleared (Make Default, <c>clearVariable</c>). A value under a forced category never
    /// shows, but new states of the category take it, so it can be removed (#9922).
    /// </summary>
    public bool AllowsClear => ForcedCategory != null;

    /// <summary>What locks the variable, as the end of a sentence that says it can't be set.</summary>
    public string Describe()
    {
        if (LockedInstance != null)
        {
            return $"the instance \"{LockedInstance.Name}\" is locked. Set its Locked to false first.";
        }
        if (InheritedInstance != null)
        {
            return $"\"{InheritedInstance.Name}\" is inherited from the base element.";
        }
        if (ForcedCategory != null)
        {
            return $"a \"{ForcedCategory.Name}\" state is always applied on top of this state and sets it. "
                + $"Edit it in the \"{ForcedCategory.Name}\" states{(CategoryOwner == null ? "" : $" of \"{CategoryOwner.Name}\"")}: "
                + $"{string.Join(", ", ForcedCategory.States.Select(state => state.Name))}.";
        }
        ReferenceListDeclaration declaration = Setter!.Declaration;
        string? instanceName = VariableSave.GetSourceObject(declaration.List.Name);
        string place = string.IsNullOrEmpty(instanceName) ? $"\"{declaration.Element.Name}\"" : $"\"{instanceName}\" in \"{declaration.Element.Name}\"";
        return $"the variable reference \"{Setter.Line.Trim()}\" on {place} ({declaration.State.Name} state) sets it.";
    }
}

/// <summary>
/// The variables of one instance or element that are read-only in the Variables tab while a state is edited. Every
/// edit asks this: the Variables tab, the canvas, nudges, the Alignment and Texture Coordinates tabs, and
/// <c>gumcli edit</c>.
/// </summary>
public class VariableLocks
{
    // The values the Variables tab shows in one row, which is read-only when any of them is.
    private static readonly string[][] SharedRows = new[] { "Color", "CornerRadius", "BorderScale", "CustomFrameTextureCoordinateWidth" }
        .Select(token => ElementSaveExtensions.GetCompositeChannelRootNames(token)!).ToArray();

    private readonly ElementSave _element;
    private readonly InstanceSave? _instance;
    private readonly StateSave _state;
    private readonly ElementSave? _shownElement;
    private Dictionary<string, ReferenceSetter>? _setters;
    private IReadOnlyDictionary<string, StateSaveCategory>? _forced;

    /// <param name="element">The element that is edited.</param>
    /// <param name="instance">The instance in it, or null for the element itself.</param>
    /// <param name="state">The edited state of <paramref name="element"/>.</param>
    public VariableLocks(ElementSave element, InstanceSave? instance, StateSave state)
    {
        _element = element;
        _instance = instance;
        _state = state;
        _shownElement = instance == null ? element : ObjectFinder.Self.GetElementSave(instance);
    }

    /// <summary>What locks <paramref name="variableName"/>, or null when it can be edited.</summary>
    /// <param name="variableName">The name on the instance or element, without the instance's name. An exposed variable goes
    /// by its exposed name.</param>
    public VariableLock? Find(string variableName) => FindInRow(variableName).FirstOrDefault();

    /// <summary>What keeps <paramref name="variableName"/>'s value from being cleared, or null when it can be.</summary>
    /// <param name="variableName">The name, as for <see cref="Find"/>.</param>
    public VariableLock? FindForClear(string variableName) => FindInRow(variableName).FirstOrDefault(item => !item.AllowsClear);

    /// <summary>
    /// The always applied category that sets <paramref name="variableName"/> or another value of its row, or null. A
    /// reference line in the edited state never shows under one either.
    /// </summary>
    /// <param name="variableName">The name, as for <see cref="Find"/>.</param>
    public VariableLock? FindForcedCategory(string variableName) =>
        GetRow(variableName).Select(FindOwnForcedCategory).FirstOrDefault(item => item != null);

    private IEnumerable<VariableLock> FindInRow(string variableName) => GetRow(variableName).Select(FindOwn).OfType<VariableLock>();

    private IEnumerable<string> GetRow(string variableName) => new[] { variableName }.Concat(GetOthersInRow(variableName));

    private VariableLock? FindOwn(string variableName)
    {
        if (_instance?.Locked == true && variableName != nameof(InstanceSave.Locked))
        {
            return new VariableLock(LockedInstance: _instance);
        }
        if (_instance?.DefinedByBase == true && (variableName is "Name" or "BaseType"))
        {
            return new VariableLock(InheritedInstance: _instance);
        }

        _setters ??= _shownElement == null
            ? new Dictionary<string, ReferenceSetter>()
            : FindSetters(_shownElement, _instance?.Name, _state);
        string storedName = GetStoredName(variableName);
        if (_setters.TryGetValue(storedName, out ReferenceSetter? setter))
        {
            return new VariableLock(Setter: setter);
        }
        return FindOwnForcedCategory(variableName);
    }

    private VariableLock? FindOwnForcedCategory(string variableName)
    {
        _forced ??= BehaviorToolOnlyReferencesApplier.GetVariablesSetByForcedCategories(_element, _state, _instance);
        string qualifiedName = _instance == null ? variableName : _instance.Name + "." + variableName;
        return _forced.TryGetValue(qualifiedName, out StateSaveCategory? category)
            ? new VariableLock(ForcedCategory: category, CategoryOwner: FindOwner(category))
            : null;
    }

    // An instance's look comes from a category of its type, and an exposed variable's from one of the control behind it.
    private ElementSave? FindOwner(StateSaveCategory category) =>
        new[] { _element, _shownElement }.OfType<ElementSave>()
            .SelectMany(element => new[] { element }.Concat(ObjectFinder.Self.GetBaseElements(element)))
            .Concat(ObjectFinder.Self.GumProjectSave?.Components ?? Enumerable.Empty<ElementSave>())
            .FirstOrDefault(element => element.Categories.Contains(category));

    /// <summary>Whether <paramref name="variableName"/> can't be edited.</summary>
    public bool IsLocked(string variableName) => Find(variableName) != null;

    /// <summary>
    /// The variables reference lines set, by the name <paramref name="shownElement"/> stores them under: the shown
    /// element's or instance's own, and those of the instances <paramref name="shownElement"/> exposes variables of
    /// (<c>Caption.Height</c>).
    /// </summary>
    /// <param name="shownElement">The element, or the type of the instance.</param>
    /// <param name="instanceName">The instance, or null for the element itself.</param>
    /// <param name="state">The edited state.</param>
    public static Dictionary<string, ReferenceSetter> FindSetters(ElementSave shownElement, string? instanceName, StateSave state)
    {
        Dictionary<string, ReferenceSetter> setters =
            ReferenceListDeclaration.FindSetters(state, instanceName, shownElement, ObjectFinder.Self);

        StateSave? innerState = instanceName == null ? state : shownElement.DefaultState;
        if (innerState == null)
        {
            return setters;
        }
        Dictionary<string, Dictionary<string, ReferenceSetter>> settersOfInstances = new Dictionary<string, Dictionary<string, ReferenceSetter>>();
        // Exposures declared on base types count too (#7650).
        foreach (VariableSave exposed in ExposedVariableLookup.GetExposures(shownElement))
        {
            // A line can name the variable by its exposed name.
            if (setters.TryGetValue(exposed.ExposedAsName!, out ReferenceSetter? byExposedName))
            {
                setters.TryAdd(exposed.Name, byExposedName);
                continue;
            }
            if (exposed.SourceObject is not { } innerName || shownElement.GetInstance(innerName) is not { } inner)
            {
                continue;
            }
            if (!settersOfInstances.TryGetValue(innerName, out Dictionary<string, ReferenceSetter>? ofInstance))
            {
                ofInstance = ReferenceListDeclaration.FindSetters(innerState, innerName, ObjectFinder.Self.GetElementSave(inner), ObjectFinder.Self);
                settersOfInstances[innerName] = ofInstance;
                foreach ((string name, ReferenceSetter setter) in ofInstance)
                {
                    setters.TryAdd(innerName + "." + name, setter);
                }
            }
        }
        return setters;
    }

    // Red and Blue for Green, StrokeRed and StrokeBlue for StrokeGreen; none when the element lacks one of them.
    private IEnumerable<string> GetOthersInRow(string variableName)
    {
        if (_shownElement == null)
        {
            yield break;
        }
        foreach (string[] row in SharedRows)
        {
            string? channel = row.FirstOrDefault(item => variableName.Contains(item, StringComparison.Ordinal));
            if (channel == null)
            {
                continue;
            }
            int index = variableName.IndexOf(channel, StringComparison.Ordinal);
            List<string> names = row
                .Select(item => variableName.Substring(0, index) + item + variableName.Substring(index + channel.Length)).ToList();
            if (names.All(name => ObjectFinder.Self.GetRootVariable(name, _shownElement) != null))
            {
                foreach (string name in names.Where(name => name != variableName))
                {
                    yield return name;
                }
            }
        }
    }

    private string GetStoredName(string variableName) =>
        _shownElement == null
            ? variableName
            : ExposedVariableLookup.GetExposures(_shownElement).FirstOrDefault(item => item.ExposedAsName == variableName)?.Name ?? variableName;
}
