using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Layout;
using Avalonia.Media;
using AvaloniaDataUi;
using CodeOutputPlugin;
using CodeOutputPlugin.ViewModels;
using CommunityToolkit.Mvvm.Messaging;
using Gum.Commands;
using Gum.Localization;
using Gum.Managers;
using Gum.Plugins;
using Gum.Plugins.BaseClasses;
using Gum.ProjectServices.CodeGeneration;
using Gum.Reflection;
using Gum.Services;
using Gum.Services.Dialogs;
using Gum.ToolStates;
using WpfDataUi.DataTypes;

namespace Gum.Avalonia.Plugins.CodeOutput;

/// <summary>
/// The Avalonia Code tab: the generated-code preview with its object/state choice, and the code
/// generation settings (the setup prompt until a code project root is set, then the settings grid
/// from the shared <see cref="CodeOutputSettingsMembers"/>) with the Generate button. Twin of the WPF
/// <c>CodeWindow</c>.
/// </summary>
public sealed class CodeOutputView : Grid, ICodeOutputTabHost
{
    private static readonly IValueConverter SetupTitleConverter =
        new FuncValueConverter<bool, string>(needsSetup => needsSetup ? "Code Generation Setup" : "Code Generation");

    private readonly CodeOutputSettingsMembers _settingsMembers;
    private readonly DataUiGrid _grid;
    private readonly TextBox _code;
    private readonly Button _generate;
    private readonly ToggleButton _selectedObjectToggle;
    private readonly ToggleButton _selectedOnlyToggle;
    private readonly ToggleButton _allInProjectToggle;

    /// <summary>Builds the view over the Code tab's view model and settings members.</summary>
    public CodeOutputView(CodeWindowViewModel viewModel, CodeOutputSettingsMembers settingsMembers)
    {
        _settingsMembers = settingsMembers;
        DataContext = viewModel;

        // A WrapPanel, so with three choices at a large zoom the choices drop under the label instead of clipping it.
        WrapPanel previewHeader = new WrapPanel { Margin = new Thickness(4, 2) };
        previewHeader.Children.Add(new TextBlock { Text = "Preview", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
        StackPanel previewChoice = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        _selectedObjectToggle = CreateToggle("Object", "Selected Object", nameof(CodeWindowViewModel.IsSelectedObjectSelected));
        previewChoice.Children.Add(_selectedObjectToggle);
        previewChoice.Children.Add(CreateToggle("State", "Selected State", nameof(CodeWindowViewModel.IsSelectedStateSelected)));
        // The code a game needs to load the project and enable what the Preview enables; hidden for output libraries with no such code.
        ToggleButton gameToggle = CreateToggle("Game", "Game setup matching the Preview", nameof(CodeWindowViewModel.IsGameSetupSelected));
        gameToggle.Bind(IsVisibleProperty, new Binding(nameof(CodeWindowViewModel.HasGameSetup)));
        previewChoice.Children.Add(gameToggle);
        previewHeader.Children.Add(previewChoice);

        _code = new TextBox
        {
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.NoWrap,
            FontFamily = new FontFamily("Cascadia Mono,Consolas,Menlo,DejaVu Sans Mono,monospace"),
            VerticalContentAlignment = VerticalAlignment.Top,
        };
        _code.Bind(TextBox.TextProperty, new Binding(nameof(CodeWindowViewModel.Code)));
        ScrollViewer.SetVerticalScrollBarVisibility(_code, ScrollBarVisibility.Auto);
        ScrollViewer.SetHorizontalScrollBarVisibility(_code, ScrollBarVisibility.Auto);

        DockPanel preview = new DockPanel();
        DockPanel.SetDock(previewHeader, Dock.Top);
        preview.Children.Add(previewHeader);
        preview.Children.Add(_code);

        TextBlock settingsTitle = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        settingsTitle.Bind(TextBlock.TextProperty, new Binding(nameof(CodeWindowViewModel.NeedsSetup)) { Converter = SetupTitleConverter });
        _generate = new Button { Content = "Generate", Padding = new Thickness(4, 1), Margin = new Thickness(0, 0, 8, 0) };
        _generate.Bind(ToolTip.TipProperty, new Binding(nameof(CodeWindowViewModel.GenerateToolTip)));
        _generate.Click += (_, _) => GenerateCodeClicked?.Invoke(this, EventArgs.Empty);
        StackPanel generatePanel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        generatePanel.Children.Add(_generate);
        _selectedOnlyToggle = CreateToggle("Selected", "Generate only the selected element", nameof(CodeWindowViewModel.IsSelectedOnlyGenerating));
        _allInProjectToggle = CreateToggle("All", "Generate every element in the project", nameof(CodeWindowViewModel.IsAllInProjectGenerating));
        generatePanel.Children.Add(_selectedOnlyToggle);
        generatePanel.Children.Add(_allInProjectToggle);
        generatePanel.Bind(IsVisibleProperty, new MultiBinding
        {
            Converter = BoolConverters.And,
            Bindings =
            {
                new Binding(nameof(CodeWindowViewModel.CanGenerateCode)),
                new Binding(nameof(CodeWindowViewModel.NeedsSetup)) { Converter = BoolConverters.Not },
                new Binding(nameof(CodeWindowViewModel.HasProjectSettingsLoadError)) { Converter = BoolConverters.Not },
            },
        });

        Grid settingsHeader = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(4, 2) };
        settingsHeader.Children.Add(settingsTitle);
        Grid.SetColumn(generatePanel, 1);
        settingsHeader.Children.Add(generatePanel);

        Button manual = new Button { Content = "Manual", Padding = new Thickness(8), Margin = new Thickness(0, 0, 8, 0) };
        manual.Click += (_, _) => _settingsMembers.ChooseManualSetup();
        Button auto = new Button { Content = "Auto", Padding = new Thickness(8) };
        auto.Click += (_, _) => _settingsMembers.ApplyAutoSetup();
        StackPanel setupButtons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        setupButtons.Children.Add(manual);
        setupButtons.Children.Add(auto);
        setupButtons.Bind(IsVisibleProperty, new Binding(nameof(CodeWindowViewModel.NeedsSetup)));

        _grid = new DataUiGrid();
        _grid.Bind(IsVisibleProperty, new MultiBinding
        {
            Converter = BoolConverters.And,
            Bindings =
            {
                new Binding(nameof(CodeWindowViewModel.NeedsSetup)) { Converter = BoolConverters.Not },
                new Binding(nameof(CodeWindowViewModel.HasElementSettingsLoadError)) { Converter = BoolConverters.Not },
            },
        });
        _grid.PropertyChange += (_, _) => CodeOutputSettingsPropertyChanged?.Invoke(this, EventArgs.Empty);

        Grid settingsBody = new Grid();
        settingsBody.Children.Add(setupButtons);
        settingsBody.Children.Add(_grid);
        TextBlock elementLoadError = new TextBlock { Foreground = Brushes.OrangeRed, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 2) };
        elementLoadError.Bind(TextBlock.TextProperty, new Binding(nameof(CodeWindowViewModel.ElementSettingsLoadError)));
        elementLoadError.Bind(IsVisibleProperty, new MultiBinding
        {
            Converter = BoolConverters.And,
            Bindings =
            {
                new Binding(nameof(CodeWindowViewModel.NeedsSetup)) { Converter = BoolConverters.Not },
                new Binding(nameof(CodeWindowViewModel.HasElementSettingsLoadError)),
            },
        });
        settingsBody.Children.Add(elementLoadError);
        // An unreadable ProjectCodeSettings.codsj leaves nothing to edit: setup or a settings edit
        // would save the defaults that stand in for it.
        settingsBody.Bind(IsVisibleProperty, new Binding(nameof(CodeWindowViewModel.HasProjectSettingsLoadError)) { Converter = BoolConverters.Not });

        StackPanel loadError = CreateLoadErrorPanel(viewModel);

        // The project-wide settings are a page of the Settings window; this tab keeps the selected element's.
        HyperlinkButton editProjectSettings = new HyperlinkButton
        {
            Content = new TextBlock { Text = "Edit project settings...", TextDecorations = TextDecorations.Underline },
            Padding = new Thickness(0),
            Margin = new Thickness(4, 2, 4, 6),
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        editProjectSettings.Click += (_, _) => EditProjectSettingsClicked?.Invoke(this, EventArgs.Empty);

        DockPanel settings = new DockPanel();
        DockPanel.SetDock(settingsHeader, Dock.Top);
        DockPanel.SetDock(editProjectSettings, Dock.Top);
        DockPanel.SetDock(loadError, Dock.Top);
        settings.Children.Add(settingsHeader);
        settings.Children.Add(editProjectSettings);
        settings.Children.Add(loadError);
        settings.Children.Add(settingsBody);

        Grid generateUi = new Grid { ColumnDefinitions = new ColumnDefinitions("*,4,*") };
        GridSplitter splitter = new GridSplitter { ResizeDirection = GridResizeDirection.Columns };
        Grid.SetColumn(splitter, 1);
        Border settingsBorder = new Border { BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1, 0, 0, 0), Child = settings };
        Grid.SetColumn(settingsBorder, 2);
        generateUi.Children.Add(preview);
        generateUi.Children.Add(splitter);
        generateUi.Children.Add(settingsBorder);
        generateUi.Bind(IsVisibleProperty, new Binding(nameof(CodeWindowViewModel.IsGenerateCodeUiVisible)));

        TextBlock noGeneration = new TextBlock
        {
            Text = "Standard Elements cannot be generated because the Gum NuGet packages linked by your project already include Standard Element runtime classes",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(4),
        };
        noGeneration.Bind(IsVisibleProperty, new Binding(nameof(CodeWindowViewModel.IsNoGenerationAvailableUiVisible)));

        Children.Add(generateUi);
        Children.Add(noGeneration);

        _settingsMembers.SettingsChanged += (_, _) => CodeOutputSettingsPropertyChanged?.Invoke(this, EventArgs.Empty);
        _settingsMembers.RebuildRequested += (_, _) => RebuildSettings();
        RebuildSettings();
    }

    /// <inheritdoc/>
    public event EventHandler? CodeOutputSettingsPropertyChanged;

    /// <inheritdoc/>
    public event EventHandler? GenerateCodeClicked;

    /// <inheritdoc/>
    public event EventHandler? EditProjectSettingsClicked;

    // This head has no Generate All button (the WPF head's is disabled as well).
    event EventHandler? ICodeOutputTabHost.GenerateAllCodeClicked
    {
        add { }
        remove { }
    }

    /// <inheritdoc/>
    object ICodeOutputTabHost.Control => this;

    /// <inheritdoc/>
    public CodeOutputProjectSettings? CodeOutputProjectSettings
    {
        get => _settingsMembers.ProjectSettings;
        set
        {
            // The setup prompt depends on the project settings, so a new value rebuilds the rows.
            if (_settingsMembers.ProjectSettings == value)
            {
                return;
            }
            _settingsMembers.ProjectSettings = value;
            RebuildSettings();
        }
    }

    /// <inheritdoc/>
    public CodeOutputElementSettings? CodeOutputElementSettings
    {
        get => _settingsMembers.ElementSettings;
        set
        {
            _settingsMembers.ElementSettings = value;
            _grid.Instance = value;
            RebuildSettings();
        }
    }

    /// <summary>The settings grid, for tests.</summary>
    internal DataUiGrid SettingsGrid => _grid;

    /// <summary>The code preview, for tests.</summary>
    internal TextBox CodeTextBox => _code;

    /// <summary>The Generate button, for tests.</summary>
    internal Button GenerateButton => _generate;

    /// <summary>The preview's Object choice, for tests.</summary>
    internal ToggleButton SelectedObjectToggle => _selectedObjectToggle;

    /// <summary>The Generate scope's selected-element choice, for tests.</summary>
    internal ToggleButton SelectedOnlyToggle => _selectedOnlyToggle;

    /// <summary>The Generate scope's all-elements choice, for tests.</summary>
    internal ToggleButton AllInProjectToggle => _allInProjectToggle;

    // The parse error, a note that fixing the file on disk is enough, and the one action that writes it.
    private static StackPanel CreateLoadErrorPanel(CodeWindowViewModel viewModel)
    {
        StackPanel panel = new StackPanel { Margin = new Thickness(4, 2), Spacing = 6 };
        panel.Bind(IsVisibleProperty, new Binding(nameof(CodeWindowViewModel.HasProjectSettingsLoadError)));

        TextBlock error = new TextBlock { Foreground = Brushes.OrangeRed, TextWrapping = TextWrapping.Wrap };
        error.Bind(TextBlock.TextProperty, new Binding(nameof(CodeWindowViewModel.ProjectSettingsLoadErrorText)));
        panel.Children.Add(error);

        panel.Children.Add(new TextBlock
        {
            Text = "Changes to ProjectCodeSettings.codsj are reloaded automatically",
            TextWrapping = TextWrapping.Wrap,
            FontStyle = FontStyle.Italic,
        });

        Button reset = new Button { Content = "Reset to defaults", Padding = new Thickness(6, 2) };
        ToolTip.SetTip(reset, "Replace ProjectCodeSettings.codsj with the default code generation settings");
        reset.Click += (_, _) => viewModel.RequestResetProjectSettings();
        panel.Children.Add(reset);

        return panel;
    }

    private void RebuildSettings() => _grid.SetCategories(new List<MemberCategory> { _settingsMembers.BuildElementCategory() });

    private static ToggleButton CreateToggle(string text, string tip, string property)
    {
        ToggleButton toggle = new ChoiceToggleButton { Content = text, Padding = new Thickness(6, 1) };
        ToolTip.SetTip(toggle, tip);
        toggle.Bind(ToggleButton.IsCheckedProperty, new Binding(property) { Mode = BindingMode.TwoWay });
        return toggle;
    }
}

/// <summary>
/// A toggle in a group where exactly one option is always selected: clicking it selects it, and
/// clicking it again leaves it selected. Styled as a <see cref="ToggleButton"/>.
/// </summary>
internal sealed class ChoiceToggleButton : ToggleButton
{
    protected override Type StyleKeyOverride => typeof(ToggleButton);

    protected override void Toggle()
    {
        if (IsChecked != true)
        {
            SetCurrentValue(IsCheckedProperty, true);
        }
    }
}

/// <summary>
/// The Avalonia head's Code Output plugin: <see cref="CodeOutputPluginBase"/> with
/// <see cref="CodeOutputView"/>. The base handles the delete dialog's "delete custom code" option
/// through the neutral dialog events.
/// </summary>
[Export(typeof(PluginBase))]
public class MainCodeOutputPlugin : CodeOutputPluginBase
{
    /// <summary>Creates the plugin.</summary>
    [ImportingConstructor]
    public MainCodeOutputPlugin(
        IGuiCommands guiCommands,
        IDialogService dialogService,
        INameVerifier nameVerifier,
        LocalizationService localizationService,
        IProjectState projectState,
        ITypeManager typeManager,
        IOutputManager outputManager,
        ISelectedState selectedState,
        IRetryService retryService,
        IMessenger messenger,
        IFileCommands fileCommands,
        IDispatcher dispatcher,
        IProjectRestrictions projectRestrictions)
        : base(guiCommands, dialogService, nameVerifier, localizationService, projectState, typeManager,
            outputManager, selectedState, retryService, messenger, fileCommands, dispatcher, projectRestrictions)
    {
    }

    /// <inheritdoc/>
    protected override ICodeOutputTabHost CreateTabHost(CodeWindowViewModel viewModel, CodeOutputSettingsMembers settingsMembers) =>
        new CodeOutputView(viewModel, settingsMembers);
}
