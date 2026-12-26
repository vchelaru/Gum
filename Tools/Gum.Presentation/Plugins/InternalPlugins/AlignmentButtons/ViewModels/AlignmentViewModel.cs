using Gum.DataTypes;
using Gum.Managers;
using Gum.Mvvm;
using Gum.Plugins.AlignmentButtons;
using Gum.ProjectServices.Editing;
using Gum.Services;
using Gum.ToolStates;
using Gum.Undo;
using Gum.Wireframe;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Drawing;
using System.Globalization;

namespace Gum.Plugins.InternalPlugins.AlignmentButtons.ViewModels;

public class AlignmentViewModel : ViewModel
{
    private readonly CommonControlLogic _commonControlLogic;
    private readonly ISelectedState _selectedState;
    private readonly IUndoManager _undoManager;
    private readonly IStateEditingIndicatorService _stateEditingIndicatorService;
    private readonly IOutputManager _outputManager;

    public bool HasStateInformation
    {
        get => Get<bool>();
        set => Set(value);
    }

    public string? StateInformation
    {
        get => Get<string?>();
        set => Set(value);
    }

    public Color StateBackground
    {
        get => Get<Color>();
        set => Set(value);
    }

    /// <summary>The palette name of the edited state's category color, or null; the Variables and Alignment banners draw it in that color's theme variant.</summary>
    public string? StateCategoryColorName
    {
        get => Get<string?>();
        set => Set(value);
    }

    public float DockMargin
    {
        get => Get<float>();
        set => Set(value);
    }

    public string DockMarginText
    {
        get => Get<string>();
        set
        {
            if (Set(value))
            {
                DockMargin = float.TryParse(value, NumberStyles.Float, CultureInfo.CurrentCulture, out var parsed)
                    ? parsed
                    : 0f;
            }
        }
    }

    [DependsOn(nameof(DockMargin))]
    public string MarginText => $"Applies {DockMargin}px margin";

    [DependsOn(nameof(DockMargin))]
    public bool IsMarginTextVisible => DockMargin != 0;

    public AlignmentViewModel(CommonControlLogic commonControlLogic, ISelectedState selectedState,
        IUndoManager undoManager, IStateEditingIndicatorService stateEditingIndicatorService,
        IOutputManager outputManager)
    {
        _outputManager = outputManager;
        _commonControlLogic = commonControlLogic;
        _selectedState = selectedState;
        _undoManager = undoManager;
        _stateEditingIndicatorService = stateEditingIndicatorService;
        DockMarginText = "0";
    }

    public void RefreshStateLabel()
    {
        var info = _stateEditingIndicatorService.GetInfo();
        HasStateInformation = info.HasStateInformation;
        StateInformation = info.StateInformation;
        StateBackground = info.StateBackground;
        StateCategoryColorName = info.CategoryColorName;
    }

    /// <summary>
    /// Runs one button's writes as a single undo step. A locked instance is left alone, the same as
    /// a canvas drag or an arrow-key nudge leaves it: the writes skip it, and the Output tab names it.
    /// </summary>
    private void ApplyToSelection(Action setValues)
    {
        List<InstanceSave> selectedInstances = _selectedState.SelectedInstances.ToList();
        List<InstanceSave> lockedInstances = selectedInstances.Where(instance => instance.Locked).ToList();

        if (lockedInstances.Count > 0)
        {
            _outputManager.AddOutput(
                $"The Alignment tab left locked instances unchanged: {string.Join(", ", lockedInstances.Select(instance => instance.Name))}");

            if (lockedInstances.Count == selectedInstances.Count)
            {
                return;
            }
        }

        using (_undoManager.RequestLock())
        {
            _commonControlLogic.ApplyAndSave(setValues);
        }
    }

    private void Apply(Anchor anchor) =>
        ApplyToSelection(() => _commonControlLogic.SetValues(AlignmentValues.For(anchor, DockMargin)));

    private void Apply(Dock dock) =>
        ApplyToSelection(() => _commonControlLogic.SetValues(AlignmentValues.For(dock, DockMargin)));

    #region Anchor Actions

    public void TopLeftButton_Click() => Apply(Anchor.TopLeft);

    public void TopButton_Click() => Apply(Anchor.Top);

    public void TopRightButton_Click() => Apply(Anchor.TopRight);

    public void MiddleLeftButton_Click() => Apply(Anchor.Left);

    public void MiddleMiddleButton_Click() => Apply(Anchor.Center);

    public void MiddleRightButton_Click() => Apply(Anchor.Right);

    public void BottomLeftButton_Click() => Apply(Anchor.BottomLeft);

    public void BottomMiddleButton_Click() => Apply(Anchor.Bottom);

    public void BottomRightButton_Click() => Apply(Anchor.BottomRight);

    public void AnchorCenterHorizontally_Click() => Apply(Anchor.CenterHorizontally);

    public void AnchorCenterVertically_Click() => Apply(Anchor.CenterVertically);

    #endregion

    #region Dock Actions

    public void DockTopButton_Click() => Apply(Dock.Top);

    public void SizeToChildren_Click() => Apply(Dock.SizeToChildren);

    public void DockLeftButton_Click() => Apply(Dock.Left);

    public void DockFillButton_Click() => Apply(Dock.Fill);

    public void DockRightButton_Click() => Apply(Dock.Right);

    public void DockBottomButton_Click() => Apply(Dock.Bottom);

    public void DockFillVerticallyButton_Click() => Apply(Dock.FillVertically);

    public void DockFillHorizontallyButton_Click() => Apply(Dock.FillHorizontally);

    #endregion
}
