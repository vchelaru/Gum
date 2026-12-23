using System;
using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Diagnostics;
using Gum.Managers;
using Gum.ProjectServices.Editing;
using Gum.ToolStates;
using Gum.Commands;
using Gum.Plugins.InternalPlugins.VariableGrid;

namespace Gum.Plugins.AlignmentButtons;

public class CommonControlLogic
{
    private readonly ISelectedState _selectedState;
    private readonly IWireframeCommands _wireframeCommands;
    private readonly IGuiCommands _guiCommands;
    private readonly IFileCommands _fileCommands;
    private readonly ISetVariableLogic _setVariableLogic;
    private readonly IPluginManager _pluginManager;
    private readonly Dictionary<string, List<string>> _logged;

    public CommonControlLogic(ISelectedState selectedState, IWireframeCommands wireframeCommands,
        IGuiCommands guiCommands, IFileCommands fileCommands, ISetVariableLogic setVariableLogic, IPluginManager pluginManager)
    {
        _pluginManager = pluginManager;
        _selectedState = selectedState;
        _wireframeCommands = wireframeCommands;
        _guiCommands = guiCommands;
        _fileCommands = fileCommands;
        _setVariableLogic = setVariableLogic;
        _logged = new Dictionary<string, List<string>>();
    }

    static bool InheritsFromText(InstanceSave instance) =>
        ObjectFinder.Self.GetRootStandardElementSave(instance)?.Name == "Text";
    public void SetXValues(global::RenderingLibrary.Graphics.HorizontalAlignment alignment, PositionUnitType xUnits, float value = 0f)
    {
        if(value == 0f)
        {
            // remove the negative
            value = 0f;
        }
        SetAndCallReact("X", value, "float");
        SetAndCallReact("XOrigin", alignment, "HorizontalAlignment");
        SetAndCallReact("XUnits", xUnits, typeof(Gum.Managers.PositionUnitType).Name);

        // Decided per instance: a mixed selection aligns each Text's text and gives the other
        // instances no HorizontalAlignment, which they do not use.
        SetAndCallReact("HorizontalAlignment", alignment, "HorizontalAlignment", InheritsFromText);

    }

    public void SetYValues(global::RenderingLibrary.Graphics.VerticalAlignment alignment, PositionUnitType yUnits, float value = 0f)
    {
        if (value == 0f)
        {
            // remove the negative
            value = 0f;
        }
        SetAndCallReact("Y", value, "float");
        SetAndCallReact("YOrigin", alignment, typeof(global::RenderingLibrary.Graphics.VerticalAlignment).Name);
        SetAndCallReact("YUnits", yUnits, typeof(PositionUnitType).Name);

        // Decided per instance, as for HorizontalAlignment above.
        SetAndCallReact("VerticalAlignment", alignment, "VerticalAlignment", InheritsFromText);

    }

    public void SetAndCallReact(string unqualified, object value, string typeName) =>
        SetAndCallReact(unqualified, value, typeName, instanceFilter: null);

    /// <summary>
    /// Writes the variable on each selected instance that is unlocked and passes
    /// <paramref name="instanceFilter"/>. With no instance selected it writes the element's own
    /// variable, but only without a filter, since a filter marks an instance-only variable.
    /// </summary>
    private void SetAndCallReact(string unqualified, object value, string typeName, Func<InstanceSave, bool>? instanceFilter)
    {
        bool handledByInstance = false;
        foreach(var instance in _selectedState.SelectedInstances)
        {
            handledByInstance = true;
            // A locked instance keeps its position and size. It still counts as handled so the
            // write does not fall through to the element.
            if (instance.Locked)
            {
                Log($"skipped {instance.ParentContainer?.Name}.{instance.Name}: locked", written: null);
                continue;
            }
            if (instanceFilter?.Invoke(instance) == false)
            {
                continue;
            }
            if (FindLockOf(instance, unqualified) is { } instanceLock)
            {
                Log($"skipped {unqualified} of {instance.ParentContainer?.Name}.{instance.Name}: {instanceLock.Describe()}", written: null);
                continue;
            }
            // The selection can hold instances of several elements; a behavior's instance has none, so no layout.
            if (_selectedState.GetOwnerOf(instance) is { } owner && _selectedState.GetStateFor(owner) is { } ownerState)
            {
                Write(owner, instance, ownerState, unqualified, value, typeName);
            }
            else
            {
                Log($"skipped {instance.Name}: a behavior's instance has no position", written: null);
            }
        }

        if(!handledByInstance && instanceFilter == null)
        {
            ElementSave? element = _selectedState.SelectedComponent ?? (ElementSave?)_selectedState.SelectedStandardElement;
            // The Alignment tab is only shown while a state is selected.
            if (element != null && _selectedState.SelectedStateSave is { } state)
            {
                if (FindLockOf(null, unqualified) is { } elementLock)
                {
                    Log($"skipped {unqualified} of {element.Name}: {elementLock.Describe()}", written: null);
                    return;
                }
                Write(element, instance: null, state, unqualified, value, typeName);
            }
        }
    }

    // X, its units and its origin place the object together, so a lock on one leaves that axis alone, as a drag does. The
    // same goes for a size and its units.
    private static readonly string[][] VariablesWrittenTogether =
    {
        new[] { "X", "XUnits", "XOrigin" },
        new[] { "Y", "YUnits", "YOrigin" },
        new[] { "Width", "WidthUnits" },
        new[] { "Height", "HeightUnits" },
    };

    private VariableLock? FindLockOf(InstanceSave? instance, string unqualified)
    {
        string[] names = VariablesWrittenTogether.FirstOrDefault(names => names.Contains(unqualified)) ?? new[] { unqualified };
        VariableLocks? locks = _selectedState.GetVariableLocks(instance);
        return names.Select(name => locks?.Find(name)).FirstOrDefault(found => found != null);
    }

    private void Write(ElementSave element, InstanceSave? instance, StateSave state, string unqualified, object value, string typeName)
    {
        string variableName = instance == null ? unqualified : $"{instance.Name}.{unqualified}";
        object? oldValue = state.GetValue(variableName);
        state.SetValue(variableName, value, typeName);
        Log($"{element.Name}/{state.Name}: {instance?.Name ?? "the element itself"}", $"{unqualified} = {value}");

        // do this so the SetVariableLogic doesn't attempt to hold the object in-place which causes all kinds of weirdness
        RecordSetVariablePersistPositions();
        _setVariableLogic.ReactToPropertyValueChanged(unqualified, oldValue, element, instance, state, refresh: false);
        ResumeSetVariablePersistOptions();
    }

    /// <summary>
    /// Runs one button's writes, saves each element they changed once and refreshes the Variables tab and the canvas.
    /// </summary>
    public void ApplyAndSave(Action setValues)
    {
        // Each write asks for its own element's save.
        using IDisposable saveBatch = _fileCommands.BeginAutoSaveBatch();
        _logged.Clear();
        using (_pluginManager.BeginVariableSetBatch())
        {
            setValues();
        }
        foreach ((string target, List<string> written) in _logged)
        {
            ToolLog.Write("edit.align", detail: written.Count == 0 ? target : $"{target}: {string.Join(", ", written)}");
        }
        _guiCommands.RefreshVariables(force: true);
        _wireframeCommands.Refresh();
    }

    // One click writes several variables on each instance; they are logged as one line per instance.
    private void Log(string target, string? written)
    {
        if (!ToolLog.IsEnabled)
        {
            return;
        }
        if (!_logged.TryGetValue(target, out List<string>? values))
        {
            _logged[target] = values = new List<string>();
        }
        if (written != null)
        {
            values.Add(written);
        }
    }

    bool StoredAttemptToPersistPositionsOnUnitChanges;
    private void RecordSetVariablePersistPositions()
    {
        StoredAttemptToPersistPositionsOnUnitChanges = _setVariableLogic.AttemptToPersistPositionsOnUnitChanges;
        _setVariableLogic.AttemptToPersistPositionsOnUnitChanges = false;
    }

    private void ResumeSetVariablePersistOptions()
    {
        _setVariableLogic.AttemptToPersistPositionsOnUnitChanges = StoredAttemptToPersistPositionsOnUnitChanges;
    }
}
