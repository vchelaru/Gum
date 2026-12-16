using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaDataUi;
using AvaloniaDataUi.Controls;
using Gum.Avalonia.Plugins.VariableGrid;
using Gum.Avalonia.Shell;
using Gum.Avalonia.Themes;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Input;
using Gum.Managers;
using Moq;
using Gum.Plugins;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.Plugins.VariableGrid;
using Gum.ToolCommands;
using Gum.ToolStates;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using WpfDataUi.Controls;
using WpfDataUi.DataTypes;
using DrawingColor = System.Drawing.Color;
using HorizontalAlignment = RenderingLibrary.Graphics.HorizontalAlignment;

namespace Gum.Avalonia.Tests;

/// <summary>A member of each type the Gum-specific Variables tab editors handle.</summary>
public class GumEditorFixture
{
    public DrawingColor Color { get; set; } = DrawingColor.FromArgb(128, 10, 20, 30);
    public CornerRadiusComposite CornerRadius { get; set; } = new CornerRadiusComposite(4, null, null, null, null);
    public HorizontalAlignment Alignment { get; set; } = HorizontalAlignment.Left;
    public float Number { get; set; } = 1;

    public InstanceMember Member(string propertyName) => new InstanceMember(propertyName, this);
}

/// <summary>
/// The Avalonia Variables tab: the head composes its view and editors, the shared plugins load, the
/// tab binds to the shared view model, the Gum editors write through, and the shared
/// <see cref="PropertyGridManager"/> fills the head's grid for a real selection.
/// </summary>
public class VariablesTabTests
{
    private static IServiceProvider Services => TestAppBuilder.Services;

    [AvaloniaFact]
    public void Head_RegistersAnEditorForEveryGumDisplayerKey()
    {
        AvaloniaVariableGridHead head = (AvaloniaVariableGridHead)Services.GetRequiredService<IVariableGridHead>();

        foreach (Type key in typeof(GumDisplayers).GetNestedTypes())
        {
            head.Displayers.IsRegistered(key).ShouldBeTrue(key.Name);
            typeof(Control).IsAssignableFrom(head.Displayers.ResolveControlType(key)).ShouldBeTrue(key.Name);
        }
    }

    [AvaloniaFact]
    public void PluginManager_LoadsTheSharedVariableGridPlugins()
    {
        PluginManager pluginManager = Services.GetRequiredService<PluginManager>();

        Type[] loaded = pluginManager.InitializedPlugins.Select(plugin => plugin.GetType()).ToArray();

        loaded.ShouldContain(typeof(MainVariableGridPlugin));
        loaded.ShouldContain(typeof(ExclusionsPlugin));
    }

    [AvaloniaFact]
    public void ChromeIcons_ResolveEveryToggleOptionsIcon()
    {
        VariableGridToggleOptions options = Services.GetRequiredService<VariableGridToggleOptions>();
        ToggleButtonOption[][] sets =
        {
            options.XUnits, options.YUnits, options.XOrigin, options.AllYOrigins, options.AllWidthUnits,
            options.AllHeightUnits, options.ChildrenLayout, options.TextOverflowHorizontalMode, options.TextOverflowVerticalMode, options.ColorOperation,
            options.ClipMode,
        };

        foreach (ToggleButtonOption option in sets.SelectMany(set => set))
        {
            GumIcon.Create(option.GumIconName!).ShouldNotBeNull(option.GumIconName);
        }
        GumIcon.Create("NoSuchIcon").ShouldBeNull();
    }

    // The text alignment options carry Fluent icon names (and legacy black PNG paths); the buttons
    // must draw the themed Fluent glyph, never the untinted PNG (#4805).
    [AvaloniaTheory]
    [InlineData(typeof(TextHorizontalAlignmentDisplay))]
    [InlineData(typeof(TextVerticalAlignmentDisplay))]
    public void TextAlignmentDisplays_DrawThemedFluentIcons(Type displayType)
    {
        GumEditorFixture fixture = new GumEditorFixture();
        ToggleButtonOptionDisplay display = (ToggleButtonOptionDisplay)Activator.CreateInstance(displayType)!;
        display.InstanceMember = fixture.Member(nameof(GumEditorFixture.Alignment));

        display.Buttons.Count.ShouldBe(3);
        foreach (ToggleButton button in display.Buttons)
        {
            button.Content.ShouldBeOfType<FluentIcons.Avalonia.FluentIcon>();
        }
    }

    [AvaloniaTheory]
    [InlineData(KeyDisplayStyle.Windows, "Ctrl+E")]
    [InlineData(KeyDisplayStyle.MacOS, "⌘E")]
    public void Head_FilterHintAndTooltip_ShowTheShortcutInThePlatformsNotation(KeyDisplayStyle style, string expected)
    {
        Mock<IHotkeyManager> hotkeyManager = new Mock<IHotkeyManager>();
        hotkeyManager.SetupGet(manager => manager.FocusVariableFilter).Returns(KeyCombination.Ctrl(GumKey.E));
        AvaloniaVariableGridHead head = new AvaloniaVariableGridHead(hotkeyManager.Object, new KeyCombinationFormatter(style));

        VariablesTabView view = (VariablesTabView)head.CreateVariablesTabView(new MainControlViewModel(
            Services.GetRequiredService<IDeleteVariableService>(),
            Services.GetRequiredService<Gum.Services.IEditVariableService>()));

        view.FilterShortcutHint.Text.ShouldBe(expected);
        ToolTip.GetTip(view.FilterTextBox).ShouldBeOfType<string>().ShouldContain($"Press {expected} to focus");
    }

    [AvaloniaFact]
    public void TabView_BindsFilterAndRaisesItsEvents()
    {
        MainControlViewModel viewModel = new MainControlViewModel(
            Services.GetRequiredService<IDeleteVariableService>(),
            Services.GetRequiredService<Gum.Services.IEditVariableService>());
        viewModel.ShowVariableGrid = true;
        VariablesTabView view = new VariablesTabView(DataUiGrid.CreateStandardRegistry(), "Ctrl+E") { DataContext = viewModel };
        Window window = new Window { Content = view, Width = 400, Height = 600 };
        window.Show();
        int addClicks = 0;
        view.AddVariableClicked += (_, _) => addClicks++;

        view.FilterTextBox.Text = "width";
        viewModel.VariableFilterText.ShouldBe("width");

        view.FilterTextBox.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape });
        viewModel.VariableFilterText.ShouldBe(string.Empty);

        Button addVariable = view.AddVariableButton;
        addVariable.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        addClicks.ShouldBe(1);
        window.Close();
    }

    [AvaloniaFact]
    public void ToggleDisplay_PressingAnOptionWritesItsValue()
    {
        GumEditorFixture fixture = new GumEditorFixture();
        TextHorizontalAlignmentDisplay display = new TextHorizontalAlignmentDisplay { InstanceMember = fixture.Member(nameof(GumEditorFixture.Alignment)) };
        VariableGridToggleOptions options = Services.GetRequiredService<VariableGridToggleOptions>();

        display.Buttons.Count.ShouldBe(options.TextHorizontalAlignment.Length);
        display.Press(options.TextHorizontalAlignment.First(option => option.Value.Equals(HorizontalAlignment.Right)));

        fixture.Alignment.ShouldBe(HorizontalAlignment.Right);
    }

    [AvaloniaTheory]
    [InlineData(typeof(TextBoxDisplay), nameof(GumEditorFixture.Number), false, false)]
    [InlineData(typeof(TextHorizontalAlignmentDisplay), nameof(GumEditorFixture.Alignment), true, false)]
    [InlineData(typeof(TextBoxDisplay), nameof(GumEditorFixture.Number), false, true)]
    [InlineData(typeof(TextHorizontalAlignmentDisplay), nameof(GumEditorFixture.Alignment), true, true)]
    public void RightClick_AnywhereOnAnEditorRow_OpensItsMenu(Type displayType, string memberName, bool rowExtendsPastValue, bool isReadOnly)
    {
        // As the WPF grid: the label, the value control and the row's empty space all open the
        // member's menu. A text box fills its row, so only the toggle row has empty space to probe.
        // A read-only row (e.g. set by a variable reference, #4956) keeps its menu.
        GumEditorFixture fixture = new GumEditorFixture();
        DataUiDisplayBase display = (DataUiDisplayBase)Activator.CreateInstance(displayType)!;
        InstanceMember member = fixture.Member(memberName);
        member.IsReadOnly = isReadOnly;
        display.InstanceMember = member;
        Window window = new Window { Content = display, Width = 500, Height = 200 };
        window.Show();
        window.UpdateLayout();

        Control label = display.GetVisualDescendants().OfType<TextBlock>().First(text => text.Text == memberName);
        Control value = display.GetVisualDescendants().OfType<Control>().First(control => control is TextBox or Button);
        List<Point> points = new List<Point>
        {
            label.TranslatePoint(new Point(label.Bounds.Width / 2, label.Bounds.Height / 2), window)!.Value,
            value.TranslatePoint(new Point(value.Bounds.Width / 2, value.Bounds.Height / 2), window)!.Value,
        };
        if (rowExtendsPastValue)
        {
            Point emptySpace = display.TranslatePoint(new Point(display.Bounds.Width - 4, label.Bounds.Height / 2), window)!.Value;
            emptySpace.X.ShouldBeGreaterThan(value.TranslatePoint(new Point(value.Bounds.Width, 0), window)!.Value.X, "the row must extend past the value control");
            points.Add(emptySpace);
        }

        foreach (Point point in points)
        {
            window.MouseDown(point, MouseButton.Right, RawInputModifiers.None);
            window.MouseUp(point, MouseButton.Right, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();

            OpenMenu(display).ShouldNotBeNull($"right-clicking at {point}");
            OpenMenu(display)!.Items.OfType<MenuItem>().Select(item => item.Header).ShouldContain("Make Default");
            OpenMenu(display)!.Close();
        }
        window.Close();
    }

    private static ContextMenu? OpenMenu(Control root) =>
        root.GetSelfAndVisualDescendants().OfType<Control>().Select(control => control.ContextMenu).FirstOrDefault(menu => menu?.IsOpen == true);

    [AvaloniaFact]
    public void ColorDisplay_HexAndPickerWriteTheColor_KeepingAlpha()
    {
        GumEditorFixture fixture = new GumEditorFixture();
        ColorDisplay display = new ColorDisplay { InstanceMember = fixture.Member(nameof(GumEditorFixture.Color)) };
        display.HexTextBox.Text.ShouldBe("0A141E");

        display.HexTextBox.Text = "FF8000";
        display.CommitHexText();
        fixture.Color.ShouldBe(DrawingColor.FromArgb(128, 255, 128, 0));

        display.HandleColorPicked(global::Avalonia.Media.Color.FromRgb(255, 128, 64));
        display.CommitPendingFull();
        fixture.Color.ShouldBe(DrawingColor.FromArgb(128, 255, 128, 64));
        display.HexTextBox.Text.ShouldBe("FF8040");

        display.HexTextBox.Text = "nonsense";
        display.CommitHexText();
        fixture.Color.ShouldBe(DrawingColor.FromArgb(128, 255, 128, 64));
        display.HexTextBox.Text.ShouldBe("FF8040");
    }

    [AvaloniaFact]
    public void ColorDisplay_ShowsTheUntintedColor_WhenTheRowIsReadOnly()
    {
        // A read-only row (a variable reference drives it) disables the whole editor, and the
        // chrome's disabled-button tint would then render the swatch as a color the variable does
        // not have (issue #4942).
        GumEditorFixture fixture = new GumEditorFixture();
        ColorDisplay display = new ColorDisplay
        {
            InstanceMember = new InstanceMember(nameof(GumEditorFixture.Color), fixture) { IsReadOnly = true }
        };
        Window window = new Window { Content = display, Width = 400, Height = 300 };
        window.Show();
        try
        {
            window.UpdateLayout();

            Button swatchButton = display.GetVisualDescendants().OfType<Button>().Single();
            swatchButton.IsEffectivelyEnabled.ShouldBeFalse();
            swatchButton.Opacity.ShouldBe(1);
            display.Swatch.Opacity.ShouldBe(1);
            ((ISolidColorBrush)display.Swatch.Background!).Color.ShouldBe(Color.FromRgb(10, 20, 30));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void CornerRadiusDisplay_UnlinkingSeedsTheCorners_AndCornerEditsWriteThrough()
    {
        GumEditorFixture fixture = new GumEditorFixture();
        CornerRadiusDisplay display = new CornerRadiusDisplay { InstanceMember = fixture.Member(nameof(GumEditorFixture.CornerRadius)) };
        display.IsLinked.ShouldBeTrue();
        display.UniformTextBox.Text.ShouldBe("4");

        display.ToggleLinked();
        fixture.CornerRadius.ShouldBe(new CornerRadiusComposite(4, 4, 4, 4, 4));

        display.CornerTextBoxes[3].Text = "9";
        display.Commit();
        fixture.CornerRadius.ShouldBe(new CornerRadiusComposite(4, 4, 4, 4, 9));
    }

    [AvaloniaFact]
    public void RemoveButton_WritesThroughTheMembersSetter()
    {
        bool removed = false;
        InstanceMember member = new InstanceMember("Removable", null!);
        member.CustomGetTypeEvent += _ => typeof(string);
        // As in the tool, the member reads back a value, so the button's null write is a change.
        member.CustomGetEvent += _ => "Removable";
        member.CustomSetPropertyEvent += (_, _) => removed = true;
        VariableRemoveButton display = new VariableRemoveButton { InstanceMember = member };

        display.Remove();

        removed.ShouldBeTrue();
    }

    [AvaloniaFact]
    public void ColorDisplay_OpensACompactPicker_ThatWritesThrough()
    {
        // A square, hue bar and R/G/B rows rather than Avalonia's stock ColorView (#4943); alpha is kept.
        GumEditorFixture fixture = new GumEditorFixture();
        ColorDisplay display = new ColorDisplay { InstanceMember = fixture.Member(nameof(GumEditorFixture.Color)) };
        Window window = new Window { Content = display, Width = 400, Height = 300 };
        window.Show();
        window.UpdateLayout();

        display.ColorPicker.Color.ShouldBe(global::Avalonia.Media.Color.FromRgb(10, 20, 30));

        display.ColorPicker.ChannelSliders[0].Color = global::Avalonia.Media.Color.FromRgb(200, 20, 30);

        fixture.Color.ShouldBe(DrawingColor.FromArgb(128, 200, 20, 30));
        display.HexTextBox.Text.ShouldBe("C8141E");
        display.CommitPendingFull();

        // Opening the flyout snapshots the "old" swatch and writes nothing.
        int writes = 0;
        display.InstanceMember!.CustomSetPropertyEvent += (_, _) => writes++;
        Button swatchButton = display.GetVisualDescendants().OfType<Button>().Single();
        swatchButton.Flyout!.ShowAt(swatchButton);
        display.ColorPicker.OriginalColor.ShouldBe(global::Avalonia.Media.Color.FromRgb(200, 20, 30));
        display.CommitPendingFull();
        writes.ShouldBe(0);
        window.Close();
    }

    [AvaloniaFact]
    public void ColorDisplay_CommitsFully_WhenThePointerCaptureIsLostMidDrag()
    {
        // A drag writes intermediate values and the cascade waits for the full commit, so a drag that
        // loses the pointer (Alt+Tab, another window taking it) must still end with one (#6888).
        GumEditorFixture fixture = new GumEditorFixture();
        ColorDisplay display = new ColorDisplay { InstanceMember = fixture.Member(nameof(GumEditorFixture.Color)) };
        Window window = new Window { Content = display, Width = 400, Height = 300 };
        window.Show();
        window.UpdateLayout();
        List<SetPropertyCommitType> commits = new List<SetPropertyCommitType>();
        display.InstanceMember!.CustomSetPropertyEvent += (_, args) => commits.Add(args.CommitType);
        display.ColorPicker.ChannelSliders[0].Color = global::Avalonia.Media.Color.FromRgb(200, 20, 30);
        commits.ShouldBe(new[] { SetPropertyCommitType.Intermediate });

        Pointer pointer = new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, isPrimary: true);
        // Avalonia raises the loss on the capturing slider and each ancestor, the picker among them.
        display.ColorPicker.RaiseEvent(new PointerCaptureLostEventArgs(display.ColorPicker, pointer)
        {
            RoutedEvent = InputElement.PointerCaptureLostEvent
        });

        commits.ShouldBe(new[] { SetPropertyCommitType.Intermediate, SetPropertyCommitType.Full });
        window.Close();
    }

    [AvaloniaFact]
    public void PropertyGridManager_FillsTheHeadsGridWithGumEditors_AndFiltersIt()
    {
        AvaloniaTabManager tabManager = (AvaloniaTabManager)Services.GetRequiredService<ITabManager>();
        ISelectedState selectedState = Services.GetRequiredService<ISelectedState>();
        // A fresh manager so this test owns its tab; the head's singleton is left alone.
        PropertyGridManager sut = ActivatorUtilities.CreateInstance<PropertyGridManager>(Services);
        sut.InitializeEarly();
        AvaloniaPluginTab tab = tabManager.CenterBottom.Last(candidate => candidate.Title == "Variables");
        VariablesTabView view = (VariablesTabView)tab.Content;
        Window window = new Window { Content = view, Width = 500, Height = 1400 };
        window.Show();

        // The in-memory new project the tool starts from, with its default standard elements.
        IProjectManager projectManager = Services.GetRequiredService<IProjectManager>();
        projectManager.CreateNewProject();
        StandardElementSave container = projectManager.GumProjectSave!.StandardElements.First(element => element.Name == "Container");
        try
        {
            selectedState.SelectedElement = container;
            sut.RefreshEntireGrid(force: true);
            window.UpdateLayout();

            DataUiGrid grid = (DataUiGrid)view.VariablesGrid;
            Dictionary<string, Type> editorByMember = grid.LiveContainers
                .Where(row => row.Member != null && row.Displayer != null)
                .GroupBy(row => row.Member!.Name)
                .ToDictionary(group => group.Key, group => group.First().Displayer!.GetType());
            editorByMember["XUnits"].ShouldBe(typeof(XUnitsDisplay));
            editorByMember["WidthUnits"].ShouldBe(typeof(WidthUnitsDisplay));
            editorByMember["ChildrenLayout"].ShouldBe(typeof(ChildrenLayoutDisplay));

            // The first character typed already narrows the grid (#4690), not only the second.
            view.FilterTextBox.Text = "X";
            List<string> shownForOneCharacter = ShownMemberNames(grid);
            shownForOneCharacter.ShouldContain("XUnits");
            shownForOneCharacter.ShouldNotContain("Height");
            shownForOneCharacter.ShouldAllBe(name => name.Contains("X", StringComparison.OrdinalIgnoreCase));

            view.FilterTextBox.Text = "XU";
            List<string> shownForTwoCharacters = ShownMemberNames(grid);
            shownForTwoCharacters.ShouldContain("XUnits");
            shownForTwoCharacters.ShouldAllBe(name => name.Contains("XU", StringComparison.OrdinalIgnoreCase));

            sut.VariableViewModel.VariableFilterText = "Units";
            // The filter narrows each category's members to the matches.
            List<string> shown = ShownMemberNames(grid);
            shown.ShouldContain("XUnits");
            shown.ShouldAllBe(name => name.Contains("Units"));
        }
        finally
        {
            selectedState.SelectedElement = null;
            ObjectFinder.Self.GumProjectSave = null;
            window.Close();
            tabManager.RemoveTab(tab);
        }
    }

    [AvaloniaFact]
    public void AddingAComponent_RefreshesTheHeadsOwnVariablesTab()
    {
        // The whole gesture through the head's own singleton plugin and grid manager: adding a
        // component selects it, which raises ElementSelected (and a state selection) but no
        // TreeNodeSelected, and the tab fills and shows its Add Variable button (#4961).
        ISelectedState selectedState = Services.GetRequiredService<ISelectedState>();
        PluginManager pluginManager = Services.GetRequiredService<PluginManager>();
        PropertyGridManager gridManager = Services.GetRequiredService<PropertyGridManager>();
        ProjectCommands projectCommands = Services.GetRequiredService<ProjectCommands>();
        IProjectManager projectManager = Services.GetRequiredService<IProjectManager>();
        DataUiGrid grid = (DataUiGrid)((VariablesTabView)ToolStartup.VariablesTab.Content).VariablesGrid;
        projectManager.CreateNewProject();
        // Adding autosaves, as in the tool; the project goes to a temp folder, not the user's.
        string projectFolder = Path.Combine(Path.GetTempPath(), "GumAvaloniaTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(projectFolder);
        projectManager.GumProjectSave!.FullFileName = Path.Combine(projectFolder, "Project.gumx");
        ComponentSave component = new ComponentSave();
        projectCommands.PrepareNewComponentSave(component, "AddedComponent");
        try
        {
            // Whatever an earlier test selected; the grid starts empty for this one.
            selectedState.SelectedElement = null;
            gridManager.RefreshEntireGrid(force: true);
            gridManager.VariableViewModel.ShowVariableGrid.ShouldBeFalse();

            projectCommands.AddComponent(component);

            PluginContainer container = pluginManager.PluginContainers
                .Single(pair => pair.Key is MainVariableGridPlugin).Value;
            container.FailureException.ShouldBeNull(container.FailureDetails);
            container.IsEnabled.ShouldBeTrue();
            selectedState.SelectedElement.ShouldBeSameAs(component);
            gridManager.VariableViewModel.ShowVariableGrid.ShouldBeTrue();
            gridManager.VariableViewModel.IsAddVariableButtonVisible.ShouldBeTrue();
            ShownMemberNames(grid).ShouldContain("X");
        }
        finally
        {
            selectedState.SelectedElement = null;
            ObjectFinder.Self.GumProjectSave = null;
            // The project manager keeps this project, and IProjectState reads the folder off it, so
            // a later test would walk a directory this one just deleted.
            projectManager.GumProjectSave!.FullFileName = null!;
            Directory.Delete(projectFolder, recursive: true);
        }
    }

    [AvaloniaFact]
    public void ColorFlyout_StaysOpen_WhenASliderDragIsCommitted()
    {
        // Releasing a slider commits the color (one undo); the grid must not rebuild the row out
        // from under the open flyout (#4943).
        AvaloniaTabManager tabManager = (AvaloniaTabManager)Services.GetRequiredService<ITabManager>();
        ISelectedState selectedState = Services.GetRequiredService<ISelectedState>();
        PropertyGridManager sut = ActivatorUtilities.CreateInstance<PropertyGridManager>(Services);
        sut.InitializeEarly();
        AvaloniaPluginTab tab = tabManager.CenterBottom.Last(candidate => candidate.Title == "Variables");
        MainVariableGridPlugin plugin = ActivatorUtilities.CreateInstance<MainVariableGridPlugin>(Services, sut);
        plugin.StartUp();
        VariablesTabView view = (VariablesTabView)tab.Content;
        Window window = new Window { Content = view, Width = 500, Height = 1400 };
        window.Show();
        IProjectManager projectManager = Services.GetRequiredService<IProjectManager>();
        projectManager.CreateNewProject();
        StandardElementSave text = projectManager.GumProjectSave!.StandardElements.First(element => element.Name == "Text");
        try
        {
            selectedState.SelectedElement = text;
            plugin.CallElementSelected(text);
            sut.RefreshEntireGrid(force: true);
            window.UpdateLayout();
            DataUiGrid grid = (DataUiGrid)view.VariablesGrid;
            ColorDisplay display = grid.LiveContainers.Select(row => row.Displayer).OfType<ColorDisplay>().First();
            Button swatchButton = display.GetVisualDescendants().OfType<Button>().Single();
            swatchButton.Flyout!.ShowAt(swatchButton);

            display.ColorPicker.ChannelSliders[0].Color = global::Avalonia.Media.Color.FromRgb(12, 255, 255);
            display.CommitPendingFull();
            // The composite's full commit asks the head's grid for a refresh; this test's
            // manager owns its own tab, so it is refreshed directly.
            sut.RefreshEntireGrid(force: false);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            grid.LiveContainers.Select(row => row.Displayer).ShouldContain(display);
            swatchButton.Flyout.IsOpen.ShouldBeTrue();
            swatchButton.Flyout.Hide();
        }
        finally
        {
            selectedState.SelectedElement = null;
            ObjectFinder.Self.GumProjectSave = null;
            window.Close();
            tabManager.RemoveTab(tab);
        }
    }

    private static List<string> ShownMemberNames(DataUiGrid grid) =>
        grid.Categories.SelectMany(category => category.Members).Select(member => member.Name).ToList();
}
