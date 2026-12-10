using System;
using Gum.DataTypes;
using Gum.Managers;
using Gum.ProjectServices;
using Gum.ToolStates;

namespace Gum.Plugins.InternalPlugins.DesignTokens;

/// <summary>
/// Shows a row that reads a token the way a Variables tab Set by link does (VariableReferenceLinkLogic): selects the
/// element, the instance the variable belongs to, then the state, and focuses the row. Navigation records no undo.
/// </summary>
public class DesignTokenUsageNavigator : IDesignTokenUsageNavigator
{
    private readonly ISelectedState _selectedState;
    // Lazy: PropertyGridManager reaches the Tokens tab through the token picker, which reaches this navigator.
    private readonly Lazy<PropertyGridManager> _propertyGridManager;

    /// <summary>Creates the navigator over the selection and the Variables tab.</summary>
    public DesignTokenUsageNavigator(ISelectedState selectedState, Lazy<PropertyGridManager> propertyGridManager)
    {
        _selectedState = selectedState;
        _propertyGridManager = propertyGridManager;
    }

    /// <inheritdoc/>
    public void Show(DesignTokenUsage usage)
    {
        int dot = usage.Variable.IndexOf('.');
        InstanceSave? instance = dot < 0 ? null : usage.Element.GetInstance(usage.Variable.Substring(0, dot));
        // The state goes last, since selecting an element or instance resets the selected state.
        if (_selectedState.SelectedElement != usage.Element)
        {
            _selectedState.SelectedElement = usage.Element;
        }
        if (_selectedState.SelectedInstance != instance)
        {
            _selectedState.SelectedInstance = instance;
        }
        _selectedState.SelectedStateSave = usage.State;
        _propertyGridManager.Value.FocusVariableRow(usage.Variable);
    }
}
