using System;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using WpfDataUi;
using WpfDataUi.DataTypes;

namespace AvaloniaDataUi;

/// <summary>
/// The Avalonia row host: creates (or reuses) the displayer for its <see cref="InstanceMember"/>
/// DataContext, choosing the control through the grid's <see cref="DisplayerRegistry"/>, applies
/// <see cref="InstanceMember.PropertiesToSetOnDisplayer"/>, and raises <see cref="InstanceMember.UiCreated"/>.
/// </summary>
public class SingleDataUiContainer : ContentControl
{
    private readonly DataUiGrid? _grid;
    private readonly DisplayerRegistry _registry;
    private InstanceMember? _member;

    /// <summary>Creates a row host owned by <paramref name="grid"/>.</summary>
    public SingleDataUiContainer(DataUiGrid grid) : this(grid.Displayers, grid)
    {
    }

    /// <summary>Creates a row host that resolves displayers through <paramref name="registry"/>.</summary>
    public SingleDataUiContainer(DisplayerRegistry registry, DataUiGrid? grid = null)
    {
        _registry = registry;
        _grid = grid;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
    }

    /// <summary>
    /// Whether this row is one cell of a row shared with another member, so its label takes only the
    /// width its text needs. Set before the row's member is assigned; a later change reaches the
    /// current displayer.
    /// </summary>
    public bool IsCompact
    {
        get => _isCompact;
        set
        {
            _isCompact = value;
            if (Displayer is AvaloniaDataUi.Controls.DataUiDisplayBase displayBase)
            {
                displayBase.IsCompact = value;
            }
        }
    }
    private bool _isCompact;

    /// <summary>The displayer currently hosted, if any.</summary>
    public Control? Displayer { get; private set; }

    /// <summary>The member the displayer edits.</summary>
    public InstanceMember? Member => _member;

    /// <inheritdoc/>
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (_member != null)
        {
            _member.PropertyChanged -= HandleMemberPropertyChanged;
        }
        _member = DataContext as InstanceMember;

        if (_member == null)
        {
            Content = null;
            return;
        }

        _member.PropertyChanged += HandleMemberPropertyChanged;
        Displayer = CreateDisplayer(_member);
        Content = Displayer;
        RefreshToolTip();
    }

    /// <inheritdoc/>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _grid?.RegisterContainer(this);
    }

    /// <inheritdoc/>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _grid?.UnregisterContainer(this);
    }

    /// <summary>
    /// Replaces the displayer when the member now asks for a different control, as a row whose
    /// options come from another variable does once that variable gives it some (Current Chain Name
    /// after Source File names a chain file). Returns whether it was replaced.
    /// </summary>
    internal bool RefreshDisplayerType()
    {
        if (_member == null || Displayer == null || _registry.SelectControlType(_member) == Displayer.GetType())
        {
            return false;
        }
        Displayer = CreateDisplayer(_member);
        Content = Displayer;
        return true;
    }

    private Control CreateDisplayer(InstanceMember member)
    {
        Type controlType = _registry.SelectControlType(member);

        Control control;
        // Reuse the existing control for an explicitly preferred displayer, keeping its focus.
        if (member.PreferredDisplayer != null && Displayer != null && Displayer.GetType() == controlType)
        {
            control = Displayer;
        }
        else
        {
            control = (Control)Activator.CreateInstance(controlType)!;
        }

        foreach (var kvp in member.PropertiesToSetOnDisplayer)
        {
            controlType.GetProperty(kvp.Key)?.SetValue(control, kvp.Value, null);
        }

        if (control is not IDataUi display)
        {
            throw new InvalidOperationException(
                $"The object of type {controlType} must implement the IDataUi interface to be used in a DataUiGrid");
        }

        if (control is AvaloniaDataUi.Controls.DataUiDisplayBase displayBase)
        {
            displayBase.IsCompact = IsCompact;
        }

        display.InstanceMember = member;
        member.CallUiCreated(control);
        return control;
    }

    private void HandleMemberPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(InstanceMember.DetailText):
                (Displayer as IDataUi)?.Refresh();
                break;
            case nameof(InstanceMember.ToolTipText):
                RefreshToolTip();
                break;
            case nameof(InstanceMember.PreferredDisplayer):
                RefreshDisplayerType();
                break;
        }
    }

    private void RefreshToolTip()
    {
        ToolTip.SetTip(this, string.IsNullOrEmpty(_member?.ToolTipText) ? null : _member.ToolTipText);
    }
}
