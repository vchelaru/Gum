using System.Collections.Generic;
using Gum.DataTypes;
using Gum.DataTypes.Variables;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// A category state that <c>gumcli edit</c> was given to store. A later value can have removed it.
/// </summary>
/// <param name="Element">The element that stores it.</param>
/// <param name="State">The state of <paramref name="Element"/> that stores it.</param>
/// <param name="VariableName">The variable's stored name, such as <c>Row.ListBoxItemCategoryState</c>.</param>
/// <param name="Value">The name of the stored state.</param>
/// <param name="InstancePath">The instances that lead to the one put in the state; empty for the element itself.</param>
/// <param name="CategoryName">The category the stored state belongs to.</param>
public sealed record StoredState(ElementSave Element, StateSave State, string VariableName, string Value,
    IReadOnlyList<string> InstancePath, string CategoryName)
{
    /// <summary>The name of <see cref="Element"/>, with <see cref="State"/> when it is not the default one.</summary>
    public string Owner => EditedValueNotes.DescribeOwner(Element, State);
}

/// <summary>
/// A stored category state that its Forms control replaces.
/// </summary>
/// <param name="Stored">The state the project stores.</param>
/// <param name="ShownState">The state the control ends up in.</param>
public sealed record ReplacedState(StoredState Stored, string ShownState);
