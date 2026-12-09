using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ToolStates;
using GumRuntime;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using WpfDataUi.DataTypes;

namespace Gum.Plugins.InternalPlugins.VariableGrid;

/// <summary>
/// Turns the right side of a variable reference into a link that selects where the value comes from.
/// </summary>
public interface IVariableReferenceLinkLogic
{
    /// <summary>
    /// Returns a link for <paramref name="rightSide"/>, or null when it is not a plain variable path
    /// (an expression, an owner-relative <c>@Name</c>, a language lookup) or names something that does not exist.
    /// </summary>
    /// <param name="rightSide">The text after the <c>=</c> of a reference row.</param>
    /// <param name="owner">The element that contains the reference; bare names resolve against it.</param>
    DetailTextLink? GetLink(string rightSide, ElementSave owner);

    /// <summary>
    /// Returns an "Unlink" action for the row <paramref name="variableName"/> when a line in
    /// <paramref name="state"/>'s own reference list assigns it, or null. The action comments that line
    /// out (the row keeps its current value and becomes editable) and commits it like a grid edit, so undo works.
    /// </summary>
    /// <param name="variableName">The unqualified variable the row shows, such as <c>X</c> or <c>Red</c>.</param>
    /// <param name="instance">The instance the row belongs to; null on an element-level row.</param>
    /// <param name="owner">The element that contains the reference list.</param>
    /// <param name="state">The state whose own reference list is edited.</param>
    DetailTextLink? GetUnlinkAction(string variableName, InstanceSave? instance, ElementSave owner, StateSave state);

    /// <summary>
    /// Returns one link per category in a "Set by A, B" line, in that order; a click selects the category's
    /// first state that sets the variable and focuses the row <paramref name="memberName"/>. Each link is placed on
    /// that line of <paramref name="detailText"/>. Null when there are none or the text has no such line.
    /// </summary>
    /// <param name="settings">The categories the line names, each with its first state setting the variable.</param>
    /// <param name="memberName">The row's name in the grid, such as <c>X</c> or <c>Instance.X</c>.</param>
    /// <param name="detailText">The row's finished detail text.</param>
    IReadOnlyList<DetailTextLink>? GetCategoryLinks(IReadOnlyList<CategorySetting> settings, string memberName, string? detailText);

    /// <summary>
    /// Returns where the reference assigning <paramref name="variableName"/> is declared when <paramref name="state"/>
    /// only inherits it: another state of <paramref name="owner"/> ("Set in Default state") or a base element
    /// ("Set in base Button"), or the instance's type or a base of it ("Set in Button, Default state"). The link selects
    /// that element, instance and state and focuses the row there, where its Unlink is. Null when the state's own list
    /// holds the reference, or none of those elements does.
    /// </summary>
    /// <param name="variableName">The unqualified variable the row shows, such as <c>X</c> or <c>Red</c>.</param>
    /// <param name="instance">The instance the row belongs to; null on an element-level row.</param>
    /// <param name="owner">The element the row is shown on.</param>
    /// <param name="state">The selected state.</param>
    ReferenceDeclaration? GetDeclaration(string variableName, InstanceSave? instance, ElementSave owner, StateSave state);
}

/// <summary>Where an inherited reference is declared.</summary>
/// <param name="Line">The detail line, such as <c>Set in Default state</c>.</param>
/// <param name="Link">The location inside <paramref name="Line"/>, its start counted from the start of the line; a click selects it.</param>
public record ReferenceDeclaration(string Line, DetailTextLink Link)
{
    /// <summary>Appends <see cref="Line"/> to <paramref name="detailText"/> and returns the text with the link placed on that line.</summary>
    public (string DetailText, DetailTextLink Link) AppendTo(string? detailText)
    {
        string prefix = string.IsNullOrEmpty(detailText) ? "" : detailText + "\n";
        return (prefix + Line, Link with { Start = prefix.Length + Link.Start });
    }
}

/// <inheritdoc/>
public class VariableReferenceLinkLogic : IVariableReferenceLinkLogic
{
    // Identifier segments joined by dots; only the first may carry slashes (an element path).
    private static readonly Regex PathPattern = new Regex(@"^[A-Za-z_][A-Za-z0-9_/]*(\.[A-Za-z_][A-Za-z0-9_]*)*$");

    private readonly ISelectedState _selectedState;
    private readonly IObjectFinder _objectFinder;
    private readonly ISetVariableLogic _setVariableLogic;
    private readonly Action<string>? _focusRow;

    /// <param name="focusRow">Focuses the Variables tab row of the given name after a link has changed the selection; null to only select.</param>
    public VariableReferenceLinkLogic(ISelectedState selectedState, IObjectFinder objectFinder, ISetVariableLogic setVariableLogic,
        Action<string>? focusRow = null)
    {
        _selectedState = selectedState;
        _objectFinder = objectFinder;
        _setVariableLogic = setVariableLogic;
        _focusRow = focusRow;
    }

    /// <inheritdoc/>
    public IReadOnlyList<DetailTextLink>? GetCategoryLinks(IReadOnlyList<CategorySetting> settings, string memberName, string? detailText)
    {
        int[]? starts = SubtextLogic.GetSetByNameStarts(detailText, settings.Select(setting => setting.Category).ToList());
        if (starts == null)
        {
            return null;
        }

        // Navigation, not an edit: selecting a state records no undo.
        return settings.Select((setting, index) => new DetailTextLink(setting.Category.Name, () =>
        {
            _selectedState.SelectedStateSave = setting.FirstState;
            _focusRow?.Invoke(memberName);
        }, ToolTip: $"Select {setting.Category.Name}/{setting.FirstState.Name}", Start: starts[index])).ToList();
    }

    /// <inheritdoc/>
    public DetailTextLink? GetUnlinkAction(string variableName, InstanceSave? instance, ElementSave owner, StateSave state)
    {
        string listName = GetListName(instance);
        VariableListSave<string>? list = state.VariableLists.FirstOrDefault(item => item.Name == listName) as VariableListSave<string>;
        if (list == null)
        {
            return null;
        }

        // A composite line (Color = ...) is stored collapsed but assigns each channel, so expand it
        // against the element that owns the channels before matching.
        ElementSave? lineOwner = instance == null ? owner : _objectFinder.GetElementSave(instance);
        int FindLine() => list.Value.FindIndex(line => AssignsVariable(line, variableName, lineOwner, list.Value));

        if (FindLine() < 0)
        {
            return null;
        }

        return new DetailTextLink("Unlink", IconName: "Delete", ToolTip: "Unlink (keeps the value)", Navigate: () =>
        {
            int index = FindLine();
            if (index < 0)
            {
                return;
            }

            List<string> before = new List<string>(list.Value);
            list.Value[index] = "//" + list.Value[index];
            _setVariableLogic.PropertyValueChanged("VariableReferences", before, instance, state);
        });
    }

    /// <inheritdoc/>
    public ReferenceDeclaration? GetDeclaration(string variableName, InstanceSave? instance, ElementSave owner, StateSave state)
    {
        // The instance's type (or a base of it) holds the line on its own element-level row (#9073).
        ReferenceListDeclaration? typeDeclaration = ReferenceListDeclaration.FindInInstanceType(instance, owner, state, variableName, _objectFinder);
        if (typeDeclaration != null)
        {
            return Declaration("Set in ", typeDeclaration.Element.Name + ", " + typeDeclaration.State.Name + " state",
                typeDeclaration.Element, null, typeDeclaration.State, variableName);
        }

        string listName = GetListName(instance);
        // A state's own list replaces inherited ones, so a row it holds is unlinked here, not elsewhere.
        if (state.VariableLists.Any(item => item.Name == listName))
        {
            return null;
        }

        // The same walk that decides which list the row reads (ElementSaveDisplayer.GetVariablesSetThroughReferences).
        VariableListSave? list = state.GetVariableListRecursive(listName);
        ElementSave? lineOwner = instance == null ? owner : _objectFinder.GetElementSave(instance);
        if (list?.ValueAsIList is not List<string> lines || !lines.Any(line => AssignsVariable(line, variableName, lineOwner, lines)))
        {
            return null;
        }

        ReferenceListDeclaration? found = ReferenceListDeclaration.Find(list, instance, owner, _objectFinder);
        if (found == null || found.IsInstanceType)
        {
            return null;
        }

        ElementSave element = found.Element;
        StateSave declaring = found.State;
        string stateText = declaring.Name + " state";
        if (element == owner)
        {
            return Declaration("Set in ", stateText, element, instance, declaring, variableName);
        }

        InstanceSave? baseInstance = instance == null ? null : element.GetInstance(instance.Name);
        string location = declaring == element.DefaultState ? element.Name : element.Name + ", " + stateText;
        return Declaration("Set in base ", location, element, baseInstance, declaring, variableName);
    }

    private ReferenceDeclaration Declaration(string prefix, string location, ElementSave element, InstanceSave? instance,
        StateSave state, string variableName)
    {
        // Navigation, not an edit: selecting records no undo. The state goes last, since selecting an
        // element or instance resets the selected state.
        DetailTextLink link = new DetailTextLink(location, () =>
        {
            if (_selectedState.SelectedElement != element)
            {
                _selectedState.SelectedElement = element;
            }
            if (_selectedState.SelectedInstance != instance)
            {
                _selectedState.SelectedInstance = instance;
            }
            _selectedState.SelectedStateSave = state;
            _focusRow?.Invoke(instance == null ? variableName : instance.Name + "." + variableName);
        }, ToolTip: $"Select {element.Name}/{state.Name}", Start: prefix.Length);
        return new ReferenceDeclaration(prefix + location, link);
    }

    private static string GetListName(InstanceSave? instance) =>
        instance == null ? "VariableReferences" : instance.Name + ".VariableReferences";

    private static bool AssignsVariable(string line, string variableName, ElementSave? lineOwner, List<string> listRows)
    {
        if (line.TrimStart().StartsWith("//"))
        {
            return false;
        }

        return ElementSaveExtensions.ExpandCompositeReferenceLine(line, lineOwner, listRows).Any(expanded =>
        {
            int equalsIndex = expanded.IndexOf('=');
            return equalsIndex > 0 && expanded.Substring(0, equalsIndex).Trim() == variableName;
        });
    }

    /// <inheritdoc/>
    public DetailTextLink? GetLink(string rightSide, ElementSave owner)
    {
        string path = rightSide.Trim();
        if (!PathPattern.IsMatch(path))
        {
            return null;
        }

        string[] segments = path.Split('.');
        string first = segments[0];

        string variable = segments[segments.Length - 1];
        if (segments.Length == 1)
        {
            // A bare name is a variable on the containing element.
            return first.Contains('/') ? null : CreateLink(path, owner, null, variable);
        }

        InstanceSave? siblingInstance = owner.GetInstance(first);
        if (siblingInstance != null)
        {
            return segments.Length == 2 ? CreateLink(path, owner, siblingInstance, variable) : null;
        }

        // An element path is its folder then its name: Components/Hazard/Styles names Hazard/Styles.
        int folderEnd = first.IndexOf('/');
        ElementSave? element = folderEnd < 0 ? null : _objectFinder.GetElementSave(first.Substring(folderEnd + 1));
        if (element == null)
        {
            return null;
        }

        if (segments.Length == 2)
        {
            return CreateLink(path, element, null, variable);
        }

        InstanceSave? instance = segments.Length == 3 ? element.GetInstance(segments[1]) : null;
        return instance == null ? null : CreateLink(path, element, instance, variable);
    }

    private DetailTextLink CreateLink(string text, ElementSave element, InstanceSave? instance, string variable)
    {
        return new DetailTextLink(text, () =>
        {
            _selectedState.SelectedElement = element;
            _selectedState.SelectedInstance = instance;
            _focusRow?.Invoke(instance == null ? variable : instance.Name + "." + variable);
        });
    }
}
