using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Headless;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.VisualTree;
using AvaloniaDataUi;
using AvaloniaDataUi.Controls;
using Gum.Avalonia.Plugins.VariableGrid;
using Gum.Avalonia.Tests.Harness;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Plugins;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.Plugins.VariableGrid;
using Gum.ToolStates;
using Gum.Undo;
using Microsoft.Extensions.DependencyInjection;
using WpfDataUi.Controls;
using WpfDataUi.DataTypes;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>
/// The tool's own Variables tab (the head's singleton grid manager, plugin and view, so every
/// refresh the tool routes to the tab lands here) over a temp project, hosted in a headless window
/// and driven the way a user drives it: typing into fields, pressing toggles, picking combo items,
/// right-click menus. Results are read back from the rows, the <see cref="ElementSave"/> and the
/// saved element file.
/// </summary>
internal sealed class VariableGridHarness : IDisposable
{
    private static IServiceProvider Services => TestAppBuilder.Services;

    private readonly PluginManager _pluginManager;
    private readonly HeadlessWindowDriver _driver;
    private readonly bool _ownsProject;

    /// <param name="project">
    /// A project another harness owns and disposes (an end-to-end scenario's tree harness); a new
    /// one when null.
    /// </param>
    /// <param name="height">The window's height; a short window makes the grid scroll.</param>
    public VariableGridHarness(ToolProjectFixture? project = null, double height = 1600)
    {
        _pluginManager = Services.GetRequiredService<PluginManager>();
        GridManager = Services.GetRequiredService<PropertyGridManager>();
        Plugin = _pluginManager.InitializedPlugins.OfType<MainVariableGridPlugin>().Single();
        // An earlier test's failure must not read as this one's; a disabled tab ignores every event.
        ThrowIfPluginFailed();
        View = (VariablesTabView)ToolStartup.VariablesTab.Content;

        _ownsProject = project == null;
        Project = project ?? new ToolProjectFixture("GumVariableGrid");
        try
        {
            _driver = new HeadlessWindowDriver(View, width: 520, height: height, framesFolderName: "GumVariableGrid");
            // The grid is the tool's singleton, so an earlier test can leave it scrolled.
            ((ScrollViewer)Grid.Content!).Offset = default;
            _driver.Layout();
        }
        catch
        {
            if (_ownsProject)
            {
                Project.Dispose();
            }
            throw;
        }
    }

    /// <summary>The temp project, its builders and the scripted dialogs.</summary>
    public ToolProjectFixture Project { get; }

    /// <summary>Input, context menus and pixel reads for the tab's window.</summary>
    public HeadlessWindowDriver Input => _driver;

    public PropertyGridManager GridManager { get; }

    public MainVariableGridPlugin Plugin { get; }

    public VariablesTabView View { get; }

    public DataUiGrid Grid => (DataUiGrid)View.VariablesGrid;

    public MainControlViewModel ViewModel => GridManager.VariableViewModel;

    public ISelectedState SelectedState => Project.SelectedState;

    public IUndoManager UndoManager => Project.UndoManager;

    public ScriptedDialogService Dialogs => Project.Dialogs;

    #region Selection

    /// <summary>Selects <paramref name="element"/> (and its default state), as a tree click does.</summary>
    public void Select(ElementSave element)
    {
        SelectedState.SelectedElement = element;
        Settle();
    }

    /// <summary>Selects <paramref name="instance"/> in its element.</summary>
    public void Select(InstanceSave instance)
    {
        SelectedState.SelectedInstance = instance;
        Settle();
    }

    /// <summary>Selects several instances of one element, as a ctrl+click in the tree does.</summary>
    public void Select(params InstanceSave[] instances)
    {
        SelectedState.SelectedInstances = instances;
        Settle();
    }

    /// <summary>Selects <paramref name="behavior"/>, as a click on it in the tree does.</summary>
    public void Select(BehaviorSave behavior)
    {
        SelectedState.SelectedBehavior = behavior;
        Settle();
    }

    /// <summary>Selects <paramref name="state"/> of the selected element, as a click in the States tab does.</summary>
    public void Select(StateSave state)
    {
        SelectedState.SelectedStateSave = state;
        Settle();
    }

    /// <summary>Undoes the last change to the selected element, as Ctrl+Z does.</summary>
    public void Undo()
    {
        UndoManager.PerformUndo();
        Settle();
    }

    /// <summary>Redoes, as Ctrl+Y does.</summary>
    public void Redo()
    {
        UndoManager.PerformRedo();
        Settle();
    }

    /// <summary>Lays the window out and fails when a tool event crashed the tab's plugin.</summary>
    public void Settle()
    {
        _driver.Layout();
        ThrowIfPluginFailed();
    }

    /// <summary>
    /// Fails with the plugin's own exception when a tool event crashed it: the plugin manager
    /// disables a plugin that throws, after which the tab silently stops following the tool.
    /// </summary>
    public void ThrowIfPluginFailed()
    {
        PluginContainer container = _pluginManager.PluginContainers[Plugin];
        if (!container.IsEnabled)
        {
            throw new InvalidOperationException($"The Variables tab plugin was disabled: {container.FailureDetails}", container.FailureException);
        }
    }

    #endregion

    #region Reading the grid

    /// <summary>The names of the rows shown, in order, category by category.</summary>
    public List<string> ShownMemberNames() =>
        Grid.Categories.SelectMany(category => category.Members).Select(member => member.Name).ToList();

    /// <summary>What each row with a live editor shows, in order: its name and every text and toggle in it.</summary>
    public List<string> ShownRows()
    {
        _driver.Layout();
        List<string> rows = new List<string>();
        foreach (InstanceMember member in Grid.Categories.SelectMany(category => category.Members))
        {
            SingleDataUiContainer? row = Grid.LiveContainers.FirstOrDefault(container => container.Member == member);
            if (row == null)
            {
                continue;
            }
            IEnumerable<string> parts = row.GetVisualDescendants().OfType<Control>().Where(control => control.IsEffectivelyVisible)
                .Select(control => control switch
                {
                    TextBox box => $"field '{box.Text}' hint '{box.Watermark}'",
                    TextBlock { Inlines.Count: > 0 } text => string.Concat(text.Inlines.OfType<Run>().Select(run => run.Text)),
                    TextBlock text => text.Text ?? "",
                    ToggleButton toggle => $"toggle {toggle.IsChecked}",
                    ComboBox combo => $"combo '{combo.SelectedItem}'",
                    _ => "",
                }).Where(part => part.Length > 0);
            rows.Add($"{member.Name}: set {!member.IsDefault} | {string.Join(" | ", parts)}");
        }
        return rows;
    }

    /// <summary>Counts the refreshes of the rows shown now, until disposed.</summary>
    public GridRefreshCounter CountRefreshes() => new GridRefreshCounter(Grid);

    /// <summary>The names of the categories shown, in order.</summary>
    public List<string> ShownCategoryNames() => Grid.Categories.Select(category => category.Name).ToList();

    /// <summary>
    /// The row model for <paramref name="memberName"/>: an exact name, or the unqualified name of an
    /// instance's row ("X" for "Label.X"); the first match when several categories show it.
    /// </summary>
    public InstanceMember Member(string memberName)
    {
        List<InstanceMember> members = Grid.Categories.SelectMany(category => category.Members).ToList();
        return members.FirstOrDefault(member => member.Name == memberName)
            ?? members.FirstOrDefault(member => member.Name.EndsWith("." + memberName, StringComparison.Ordinal))
            ?? throw new InvalidOperationException($"The grid shows no {memberName} row; it shows [{string.Join(", ", ShownMemberNames())}].");
    }

    /// <summary>The live row host for <paramref name="memberName"/>.</summary>
    public SingleDataUiContainer Row(string memberName)
    {
        _driver.Layout();
        InstanceMember member = Member(memberName);
        return Grid.LiveContainers.FirstOrDefault(row => row.Member == member)
            ?? throw new InvalidOperationException($"The {memberName} row has no live editor.");
    }

    /// <summary>Clicks the source link in <paramref name="memberName"/>'s detail text, at the middle of the link's own text.</summary>
    public void ClickDetailLink(string memberName)
    {
        DetailTextLink link = Member(memberName).DetailLink
            ?? throw new InvalidOperationException($"The {memberName} row has no detail link.");
        _driver.ClickAt(HintTextPoint(memberName, link.Text));
    }

    /// <summary>The detail text shown before the link drawn as <paramref name="linkText"/> in <paramref name="memberName"/>'s row.</summary>
    public string TextBeforeLink(string memberName, string linkText)
    {
        TextBlock hint = Row(memberName).GetVisualDescendants().OfType<TextBlock>()
            .First(text => text.IsVisible && text.Inlines is { Count: > 0 });
        string before = "";
        foreach (Run run in hint.Inlines!.OfType<Run>())
        {
            if (run.TextDecorations != null && run.Text == linkText)
            {
                return before;
            }
            before += run.Text;
        }
        throw new InvalidOperationException($"The {memberName} row draws no {linkText} link.");
    }

    /// <summary>Clicks the text <paramref name="linkText"/> (such as a category name in "Set by X") in <paramref name="memberName"/>'s detail text.</summary>
    public void ClickDetailLink(string memberName, string linkText)
    {
        _driver.ClickAt(HintTextPoint(memberName, linkText));
        Settle();
    }

    /// <summary>Moves the pointer over the text <paramref name="linkText"/> in <paramref name="memberName"/>'s detail text.</summary>
    public void HoverDetailLink(string memberName, string linkText) => _driver.Hover(HintTextPoint(memberName, linkText));

    /// <summary>
    /// The name of the member whose row holds keyboard focus, after posted work (a link click focuses
    /// its row once the rebuilt grid is laid out) has run; null when no row has focus.
    /// </summary>
    public string? FocusedMemberName()
    {
        global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        _driver.Layout();
        global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Visual? focused = _driver.Window.FocusManager?.GetFocusedElement() as Visual;
        return focused?.GetSelfAndVisualAncestors().OfType<SingleDataUiContainer>().FirstOrDefault()?.Member?.Name;
    }

    /// <summary>Clicks the action (such as Unlink) shown after <paramref name="memberName"/>'s detail text.</summary>
    public void ClickDetailAction(string memberName) => _driver.ClickAt(DetailActionPoint(memberName));

    /// <summary>Moves the pointer over the action shown after <paramref name="memberName"/>'s detail text.</summary>
    public void HoverDetailAction(string memberName) => _driver.Hover(DetailActionPoint(memberName));

    /// <summary>The window point at the middle of the action's icon, or of its text when it has no icon.</summary>
    private Point DetailActionPoint(string memberName)
    {
        DetailTextLink action = Member(memberName).DetailAction
            ?? throw new InvalidOperationException($"The {memberName} row has no detail action.");
        TextBlock? iconHint = Row(memberName).GetVisualDescendants().OfType<TextBlock>()
            .FirstOrDefault(text => text.IsVisible && text.Inlines?.OfType<InlineUIContainer>().Any() == true);
        if (iconHint == null)
        {
            return HintTextPoint(memberName, action.Text);
        }

        iconHint.BringIntoView();
        Control icon = iconHint.Inlines!.OfType<InlineUIContainer>().First().Child
            ?? throw new InvalidOperationException("The action's icon is missing.");
        icon.BringIntoView();
        return _driver.CenterOf(icon);
    }

    private Point HintTextPoint(string memberName, string textToClick)
    {
        // A hint with a link is built from inlines, so its text is the runs joined.
        static string TextOf(TextBlock text) => text.Inlines is { Count: > 0 }
            ? string.Concat(text.Inlines.OfType<global::Avalonia.Controls.Documents.Run>().Select(run => run.Text))
            : text.Text ?? "";
        TextBlock hint = Row(memberName).GetVisualDescendants().OfType<TextBlock>()
            .First(text => text.IsVisible && TextOf(text).Contains(textToClick));
        hint.BringIntoView();
        _driver.Layout();

        int start = TextOf(hint).IndexOf(textToClick, StringComparison.Ordinal);
        Rect middle = hint.TextLayout.HitTestTextPosition(start + textToClick.Length / 2);
        return hint.TranslatePoint(middle.Center, _driver.Window)
            ?? throw new InvalidOperationException("The detail text is not in the window.");
    }

    /// <summary>The editor of <paramref name="memberName"/>'s row, as <typeparamref name="T"/>.</summary>
    public T Editor<T>(string memberName) where T : Control =>
        Row(memberName).Displayer as T
        ?? throw new InvalidOperationException($"The {memberName} row shows a {Row(memberName).Displayer?.GetType().Name ?? "nothing"}, not a {typeof(T).Name}.");

    /// <summary>The text field of a text-box row, or the typed field of a slider, angle or file row, or a color row's hex field.</summary>
    public TextBox TextField(string memberName) => Row(memberName).Displayer switch
    {
        TextBoxDisplay single => single.TextBox,
        MultiLineTextBoxDisplay multi => multi.EditorTextBox,
        SliderDisplay slider => slider.TextBox,
        AngleSelectorDisplay angle => angle.TextBox,
        // A file row with a drop-down shows the drop-down's typed-text field instead of its own.
        FileSelectionDisplay file when file.FileChoices != null =>
            file.ChoiceBox.GetVisualDescendants().OfType<TextBox>().First(),
        FileSelectionDisplay file => file.TextBox,
        ColorDisplay color => color.HexTextBox,
        ComboBoxDisplay { IsEditable: true } => Combo(memberName).GetVisualDescendants().OfType<TextBox>().First(),
        _ => Editor<TextBoxDisplay>(memberName).TextBox,
    };

    /// <summary>What a text-box row's field shows.</summary>
    public string FieldText(string memberName) => TextField(memberName).Text ?? "";

    /// <summary>The combo box of a combo row.</summary>
    public ComboBox Combo(string memberName) =>
        Row(memberName).GetVisualDescendants().OfType<ComboBox>().FirstOrDefault()
        ?? throw new InvalidOperationException($"The {memberName} row has no combo box.");

    /// <summary>
    /// What a combo row shows when closed: the typed-text field of an editable combo, otherwise the
    /// selection box. Null when it shows nothing.
    /// </summary>
    public string? ComboText(string memberName)
    {
        ComboBox combo = Combo(memberName);
        if (combo.IsEditable)
        {
            return combo.GetVisualDescendants().OfType<TextBox>().FirstOrDefault()?.Text;
        }
        return combo.SelectionBoxItem?.ToString();
    }

    /// <summary>The toggle buttons of an option row (units, origins, alignment).</summary>
    public List<ToggleButton> Toggles(string memberName) => Editor<ToggleButtonOptionDisplay>(memberName).Buttons.ToList();

    /// <summary>Whether the row shows the set-value marker (its value is set in the selected state, not inherited).</summary>
    public bool ShowsSetMarker(string memberName) => !Member(memberName).IsDefault;

    /// <summary>The cell left of the row's name that holds the set-value marker.</summary>
    public Border SetMarkerCell(string memberName)
    {
        Grid frame = Row(memberName).GetVisualAncestors().OfType<Grid>().First();
        return (Border)frame.Children[0];
    }

    /// <summary>The tooltip of <paramref name="memberName"/>'s set-value marker, or null when it has none.</summary>
    public string? SetMarkerToolTip(string memberName) => ToolTip.GetTip(SetMarkerCell(memberName)) as string;

    #endregion

    #region Gestures

    /// <summary>Types <paramref name="text"/> into a text-box row and presses Enter.</summary>
    public void TypeAndEnter(string memberName, string text)
    {
        _driver.TypeAndEnter(TextField(memberName), text);
        ThrowIfPluginFailed();
    }

    /// <summary>Types <paramref name="text"/> into a text-box row, then moves focus away (tab-out commit).</summary>
    public void TypeAndLeave(string memberName, string text)
    {
        _driver.TypeInto(TextField(memberName), text);
        _driver.Press(Key.Tab, PhysicalKey.Tab);
        ThrowIfPluginFailed();
    }

    /// <summary>Types <paramref name="lines"/> into a string-list row (VariableReferences) without applying them; no lines empties it.</summary>
    public void TypeLines(string memberName, params string[] lines)
    {
        TextBox box = Editor<StringListTextBoxDisplay>(memberName).EditorTextBox;
        _driver.Click(box);
        box.Focus();
        box.SelectAll();
        if (lines.Length == 0)
        {
            _driver.Press(Key.Delete, PhysicalKey.Delete);
            return;
        }
        // The box takes new lines as typed text; Enter alone would add a line, not apply.
        _driver.Window.KeyTextInput(string.Join("\n", lines));
    }

    /// <summary>Types <paramref name="lines"/> into a string-list row (VariableReferences) and applies them with Ctrl+Enter.</summary>
    public void TypeLinesAndApply(string memberName, params string[] lines)
    {
        TypeLines(memberName, lines);
        _driver.Press(Key.Enter, PhysicalKey.Enter, RawInputModifiers.Control);
        ThrowIfPluginFailed();
    }
    /// <summary>
    /// Opens a combo row's drop-down and picks <paramref name="item"/>, which commits it as a click
    /// in the list does. The drop-down's popup is its own top level, which the window's pointer
    /// input does not reach, so the pick is the selection the click makes while the list is open.
    /// </summary>
    public void PickComboItem(string memberName, string item)
    {
        ComboBox combo = Combo(memberName);
        combo.BringIntoView();
        combo.IsDropDownOpen = true;
        _driver.Layout();
        object match = combo.Items.Cast<object?>().FirstOrDefault(candidate => candidate?.ToString() == item)
            ?? throw new InvalidOperationException($"The {memberName} combo has no \"{item}\"; it has [{string.Join(", ", combo.Items.Cast<object?>())}].");
        combo.SelectedItem = match;
        combo.IsDropDownOpen = false;
        Settle();
    }

    /// <summary>Clicks the "Is Null" box of a nullable text-box row, which enables or clears its field.</summary>
    public void ClickIsNull(string memberName)
    {
        _driver.Click(Editor<TextBoxDisplay>(memberName).GetVisualDescendants().OfType<CheckBox>()
            .Single(box => box.Content as string == "Is Null"));
        Settle();
    }

    /// <summary>Clicks a text-box row's field and tabs out of it without typing.</summary>
    public void ClickAndLeave(string memberName)
    {
        _driver.Click(TextField(memberName));
        _driver.Press(Key.Tab, PhysicalKey.Tab);
        Settle();
    }

    /// <summary>Presses the toggle of an option row whose tooltip or value names <paramref name="option"/>.</summary>
    public void PressToggle(string memberName, object value)
    {
        ToggleButtonOptionDisplay display = Editor<ToggleButtonOptionDisplay>(memberName);
        ToggleButton button = display.Buttons.FirstOrDefault(candidate => Equals(ToggleValue(candidate), value))
            ?? throw new InvalidOperationException($"The {memberName} row has no toggle for {value}.");
        _driver.Click(button);
        Settle();
    }

    private static object? ToggleValue(ToggleButton button) => (button.Tag as ToggleButtonOption)?.Value ?? button.Tag;

    /// <summary>Right-clicks <paramref name="memberName"/>'s row and picks <paramref name="header"/>.</summary>
    public void PickRowMenuItem(string memberName, string header)
    {
        _driver.RightClick(Row(memberName));
        _driver.PickContextMenuItem(header);
        Settle();
    }

    /// <summary>Right-clicks <paramref name="memberName"/>'s set-value marker and picks <paramref name="header"/>.</summary>
    public void PickSetMarkerMenuItem(string memberName, string header)
    {
        _driver.RightClick(SetMarkerCell(memberName));
        _driver.PickContextMenuItem(header);
        Settle();
    }

    /// <summary>The header strip of the category named <paramref name="categoryName"/>; a click collapses or expands it.</summary>
    public Border CategoryHeader(string categoryName)
    {
        _driver.Layout();
        return Grid.GetVisualDescendants().OfType<DataUiCategoryView>()
            .Select(view => view.Header)
            .FirstOrDefault(header => header.GetVisualDescendants().OfType<TextBlock>().Any(text => text.Text == categoryName))
            ?? throw new InvalidOperationException($"The grid shows no {categoryName} category; it shows [{string.Join(", ", ShownCategoryNames())}].");
    }

    /// <summary>Right-clicks the category named <paramref name="categoryName"/> and picks <paramref name="header"/>.</summary>
    public void PickCategoryMenuItem(string categoryName, string header)
    {
        _driver.RightClick(CategoryHeader(categoryName));
        _driver.PickContextMenuItem(header);
        Settle();
    }

    /// <summary>The list of a behavior's variables, shown while a behavior is selected.</summary>
    public ListBox BehaviorVariables => View.GetVisualDescendants().OfType<ListBox>().Single();

    /// <summary>The headers of <paramref name="memberName"/>'s right-click menu.</summary>
    public List<string> RowMenu(string memberName)
    {
        _driver.RightClick(Row(memberName));
        List<string> headers = _driver.ContextMenuHeaders();
        _driver.OpenContextMenu?.Close();
        _driver.Layout();
        return headers;
    }

    #endregion

    #region Saved data

    /// <summary>Reads <paramref name="element"/>'s file back from disk, as the tool last autosaved it.</summary>
    public T ReadSaved<T>(T element) where T : ElementSave, new()
    {
        string folder = element switch
        {
            ScreenSave => "Screens",
            ComponentSave => "Components",
            _ => "Standards",
        };
        string extension = element.GetFileExtension(GumProjectSave.IsJsonFormat(Project.ProjectFilePath));
        string path = Path.Combine(Path.GetDirectoryName(Project.ProjectFilePath)!, folder, element.Name + "." + extension);
        return ElementReference.DeserializeElement<T>(path, GumProjectSave.NativeVersion);
    }

    /// <summary>The value <paramref name="element"/>'s <paramref name="state"/> (default when null) stores for <paramref name="variableName"/>.</summary>
    public static object? StoredValue(ElementSave element, string variableName, StateSave? state = null) =>
        (state ?? element.GetDefaultStateOrThrow()).GetVariableSave(variableName) is { SetsValue: true } variable ? variable.Value : null;

    #endregion

    public void Dispose()
    {
        try
        {
            Dialogs.CancelEverythingFromHere();
            ViewModel.VariableFilterText = string.Empty;
            // Every grid of the process remembers a collapsed category by name, so its rows would be missing in later tests.
            foreach (MemberCategory category in Grid.Categories)
            {
                category.IsExpanded = true;
            }
            _driver.Dispose();
        }
        finally
        {
            if (_ownsProject)
            {
                Project.Dispose();
            }
            // Leave the singleton grid empty for the next test, as the tool is with nothing selected.
            GridManager.RefreshEntireGrid(force: true);
            GridManager.ForgetScrollPositions();
        }
    }
}
