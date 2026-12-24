using System;
using Gum.ViewModels;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using AmberIndex;
using CommunityToolkit.Mvvm.Input;
using Gum.Commands;
using Gum.DataTypes;
using Gum.Mvvm;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.ProjectServices;
using Gum.Services;
using Gum.Services.Dialogs;
using Gum.ToolStates;
using Gum.Undo;
using ToolsUtilities;
using WpfDataUi.DataTypes;

namespace Gum.Plugins.InternalPlugins.DesignTokens;

/// <summary>Takes the user to a row that reads a token: its element, instance and state, then its Variables row (#9018).</summary>
public interface IDesignTokenUsageNavigator
{
    /// <summary>Selects <paramref name="usage"/>'s element, instance and state, and focuses its row in the Variables tab.</summary>
    void Show(DesignTokenUsage usage);
}

/// <summary>Opens the Tokens tab on a token; the chip menu's Show in Tokens tab calls it (#9018).</summary>
public interface IDesignTokensTab
{
    /// <summary>Selects <paramref name="token"/>'s file and row and brings the Tokens tab forward.</summary>
    void ShowToken(DesignTokenInfo token);
}

/// <summary>A token file the Tokens tab can show, listed in the <c>.gumx</c> or found in the project folder.</summary>
/// <param name="Alias">The alias rows read it by, such as <c>Design</c>.</param>
/// <param name="Path">The path relative to the project folder.</param>
/// <param name="FullPath">The absolute path.</param>
public record DesignTokenFileItem(string Alias, string Path, string FullPath)
{
    /// <summary>The file picker's text, such as <c>Design · Design.tokens.json</c>.</summary>
    public string DisplayName => Alias + " · " + System.IO.Path.GetFileName(Path);

    /// <summary>The <see cref="DisplayName"/>, so text made from the item never shows the full path.</summary>
    public override string ToString() => DisplayName;
}

/// <summary>A row of the Tokens tab: a top-level group heading, or a token in it.</summary>
/// <param name="IsGroup">Whether this is a group heading.</param>
/// <param name="Name">The group's name, or the token's path inside its group (<c>primary</c>, <c>brand.primary</c>).</param>
/// <param name="Path">The full dot path (<c>colors.primary</c>), or the group's name.</param>
/// <param name="Type">The token's DTCG type; on a heading, the type its tokens share, or null when they differ.</param>
/// <param name="Value">The value as shown (<c>#2255FF</c>, <c>24</c>, <c>Arial · 18 px</c>); null for a heading.</param>
/// <param name="SwatchColor">A color token's value, shown as a swatch.</param>
/// <param name="Description">The token's <c>$description</c>.</param>
/// <param name="IsEditable">Whether the value is edited in place: a color, number, string, boolean or typography that is not an alias.</param>
/// <param name="Error">Why the last edit of this row was refused, else why the token is in error (GUM0053); null when neither.</param>
/// <param name="UsedBy">How many rows in the project read the token.</param>
/// <param name="AliasTarget">The path of the token this one aliases (<c>colors.primary</c>); null when it holds a value.</param>
/// <param name="Typography">A typography token's values as its editor shows them; null for other types.</param>
/// <param name="RefusedField">The typography value the refused edit was for; null for the row's value.</param>
/// <param name="RefusedText">The text of the refused edit, kept in its box so it can be fixed in place; null when none.</param>
public record DesignTokenTableRow(bool IsGroup, string Name, string Path, string? Type, string? Value = null,
    string? SwatchColor = null, string? Description = null, bool IsEditable = false, string? Error = null, int UsedBy = 0,
    string? AliasTarget = null, DesignTokenTypographyFields? Typography = null, DesignTokenTypographyField? RefusedField = null,
    string? RefusedText = null)
{
    /// <summary>Whether the value is an alias of another token.</summary>
    public bool IsAlias => AliasTarget != null;

    /// <summary>Whether the value is edited with the typography editor.</summary>
    public bool IsTypographyEditor => IsEditable && Type == "typography";

    /// <summary>The text the value box starts with: a refused edit's text, else the value.</summary>
    public string? ValueText => RefusedField == null && RefusedText != null ? RefusedText : Value;

    /// <summary>Whether this is a token row, not a heading.</summary>
    public bool IsToken => !IsGroup;

    /// <summary>Whether the value is edited with a check box.</summary>
    public bool IsBooleanEditor => IsEditable && Type == "boolean";

    /// <summary>Whether the value is edited as text.</summary>
    public bool IsTextEditor => IsEditable && Type is not ("boolean" or "typography");

    /// <summary>Whether the value is shown, not edited.</summary>
    public bool IsReadOnlyValue => !IsEditable;

    /// <summary>Whether <see cref="Error"/> has text.</summary>
    public bool HasError => Error != null;
}

/// <summary>
/// The typography values Gum applies to a Text (#9018, decision 2): the first font name, the size and letter spacing in
/// pixels, bold (a weight of 600 and up) and the line height. Fallback font names and the exact weight are kept as written.
/// </summary>
public record DesignTokenTypographyFields(string Font, string Size, bool IsBold, string LetterSpacing, string LineHeight);

/// <summary>A value of the typography editor.</summary>
public enum DesignTokenTypographyField
{
    /// <summary>The first font name.</summary>
    Font,
    /// <summary>The font size, in pixels.</summary>
    Size,
    /// <summary>Bold: a weight of 700, else 400.</summary>
    Bold,
    /// <summary>The letter spacing, in pixels.</summary>
    LetterSpacing,
    /// <summary>The line height, a multiplier of the size.</summary>
    LineHeight,
}

/// <summary>
/// The Tokens tab (#9018): the project's token files, one at a time, as a table grouped by top-level group, and the empty
/// state that creates <c>Design.tokens.json</c>. + Token adds a token, Delete removes one after naming the rows that use it,
/// and color, number, string and boolean values and every description are edited in
/// place, with one undo history per file. Rows are keyed by alias and path, so a later override
/// layer per alias (a mode) changes the values shown, not the shape.
/// </summary>
public partial class TokensTabViewModel : ViewModel, IDesignTokensTab, IUndoTarget
{
    private readonly IProjectState _projectState;
    private readonly IFileCommands _fileCommands;
    private readonly IDesignTokenWriter _writer;
    private readonly IFileSystemRevealService _revealService;
    private readonly IUndoManager _undoManager;
    private readonly IDialogService _dialogService;
    private readonly IDesignTokenUsageNavigator? _usageNavigator;
    private string? _shownKey;
    private bool _isRefreshing;
    private (string Path, string Message, DesignTokenTypographyField? Field, string? Text)? _refusal;
    // The token whose value an open picker previewed last: its row is kept as it is while the preview lasts, so the picker
    // stays open on it. The preview itself (DesignTokenResolution.GetPreview) decides whether one is open.
    private string? _previewPath;

    /// <summary>Creates the view model.</summary>
    public TokensTabViewModel(IProjectState projectState, IFileCommands fileCommands, IDesignTokenWriter writer,
        IFileSystemRevealService revealService, IUndoManager undoManager, IDialogService dialogService,
        IDesignTokenUsageNavigator? usageNavigator = null)
    {
        _projectState = projectState;
        _fileCommands = fileCommands;
        _writer = writer;
        _revealService = revealService;
        _undoManager = undoManager;
        _dialogService = dialogService;
        _usageNavigator = usageNavigator;
        _writer.HistoryChanged += _ => HistoryChanged?.Invoke();
        // An element undo or redo can add or drop a token usage; recount while the tab is shown.
        _undoManager.UndosChanged += (_, e) =>
        {
            if (e.Operation is UndoOperation.Undo or UndoOperation.Redo)
            {
                RefreshIfStale(recountUsages: IsShown);
            }
        };
        Files = new ObservableCollection<DesignTokenFileItem>();
        Rows = new ObservableCollection<DesignTokenTableRow>();
    }

    /// <summary>Whether the tab is on screen; the plugin keeps it current. Used by is recounted only while it is.</summary>
    public bool IsShown { get; set; }

    /// <summary>Raised by <see cref="ShowToken"/>; the plugin selects the tab.</summary>
    public event Action? ShowRequested;

    /// <summary>The project's token files: the listed ones, then those found in its folder.</summary>
    public ObservableCollection<DesignTokenFileItem> Files { get; }

    /// <summary>The selected file's groups and tokens.</summary>
    public ObservableCollection<DesignTokenTableRow> Rows { get; }

    // Every row of the selected file; Rows shows those the filter keeps. Logic about the file reads this list.
    private readonly List<DesignTokenTableRow> _allRows = new List<DesignTokenTableRow>();

    /// <summary>Why the selected file shows no tokens or only some: its first parse error, or that it is missing. Empty when none.</summary>
    public string FileError
    {
        get => Get<string>() ?? string.Empty;
        private set => Set(value);
    }

    /// <summary>Whether <see cref="FileError"/> has text, so the error line shows.</summary>
    [DependsOn(nameof(FileError))]
    public bool HasFileError => FileError.Length > 0;

    /// <summary>The file the table shows.</summary>
    public DesignTokenFileItem? SelectedFile
    {
        get => Get<DesignTokenFileItem?>();
        set
        {
            if (Set(value) && !_isRefreshing)
            {
                FillRows();
            }
        }
    }

    /// <summary>Shows only tokens whose path (group and name) contains this text, ignoring case; empty shows all.</summary>
    public string FilterText
    {
        get => Get<string>() ?? string.Empty;
        set
        {
            if (Set(value))
            {
                DesignTokenTableRow? selected = SelectedRow;
                ApplyFilter();
                SelectedRow = selected != null && Rows.Contains(selected) ? selected : null;
            }
        }
    }

    /// <summary>The rows of the project that read <paramref name="row"/>'s token.</summary>
    public IReadOnlyList<DesignTokenUsage> Usages(DesignTokenTableRow row)
    {
        GumProjectSave? project = _projectState.GumProjectSave;
        return project == null || SelectedFile == null || !row.IsToken
            ? Array.Empty<DesignTokenUsage>()
            : DesignTokenUsages.Find(project, "{" + SelectedFile.Alias + ":" + row.Path + "}");
    }

    /// <summary>Selects <paramref name="usage"/>'s element and state and focuses its row in the Variables tab.</summary>
    public void ShowUsage(DesignTokenUsage usage) => _usageNavigator?.Show(usage);

    /// <summary>The selected row.</summary>
    public DesignTokenTableRow? SelectedRow
    {
        get => Get<DesignTokenTableRow?>();
        set => Set(value);
    }

    /// <summary>Whether a project is loaded.</summary>
    public bool HasProject
    {
        get => Get<bool>();
        private set => Set(value);
    }

    /// <summary>Whether the project has more than one token file, so the file picker shows.</summary>
    public bool IsFilePickerVisible
    {
        get => Get<bool>();
        private set => Set(value);
    }

    /// <summary>Whether a file is selected, so the table and its toolbar show.</summary>
    [DependsOn(nameof(SelectedFile))]
    public bool IsTableVisible => SelectedFile != null;

    /// <summary>Whether a loaded project has no token file.</summary>
    [DependsOn(nameof(SelectedFile))]
    [DependsOn(nameof(HasProject))]
    public bool IsEmptyStateVisible => HasProject && SelectedFile == null;

    /// <summary>Whether New token file is offered: the project's version reads token files.</summary>
    public bool CanCreateTokenFile
    {
        get => Get<bool>();
        private set
        {
            if (Set(value))
            {
                NewTokenFileCommand.NotifyCanExecuteChanged();
                AddExistingTokenFileCommand.NotifyCanExecuteChanged();
            }
        }
    }

    /// <summary>The empty state's explanation.</summary>
    public string EmptyStateMessage
    {
        get => Get<string>() ?? string.Empty;
        private set => Set(value);
    }

    /// <summary>Reads the token files again and refills the table, keeping the selected file when it is still there.</summary>
    public void Refresh()
    {
        GumProjectSave? project = _projectState.GumProjectSave;
        _shownKey = KeyOf(project);
        string? selectedAlias = SelectedFile?.Alias;
        List<DesignTokenFileItem> files = ReadFiles(project);

        _isRefreshing = true;
        try
        {
            Files.Clear();
            foreach (DesignTokenFileItem file in files)
            {
                Files.Add(file);
            }
            SelectedFile = files.FirstOrDefault(file => file.Alias == selectedAlias) ?? files.FirstOrDefault();
        }
        finally
        {
            _isRefreshing = false;
        }

        HasProject = project != null && !string.IsNullOrEmpty(project.FullFileName);
        IsFilePickerVisible = files.Count > 1;
        CanCreateTokenFile = HasProject && project!.UsesDesignTokens;
        EmptyStateMessage = !HasProject || project!.UsesDesignTokens
            ? "Tokens are named colors, sizes and fonts that Gum and other tools can share."
            : $"Design tokens need project version {(int)GumProjectSave.GumxVersions.DesignTokens}, and this project is version {project.Version}. Upgrade it with Content > Upgrade Project to Version {GumProjectSave.NativeVersion}.";
        FillRows();
    }

    /// <summary>Forgets every token file's undo history, as a project load does for elements, and shows the new project.</summary>
    public void ReactToProjectLoaded()
    {
        _writer.ClearHistory();
        _refusal = null;
        Refresh();
        NotifyPropertyChanged(nameof(CanUndo));
        NotifyPropertyChanged(nameof(CanRedo));
    }

    /// <summary>
    /// <see cref="Refresh"/> when the project, its token file list, or a token file (<see cref="DesignTokenResolution.Generation"/>)
    /// changed since the table was filled; with <paramref name="recountUsages"/>, also when a Used by count did. Any element
    /// edit can change a count, so the tab recounts when it is shown and after edits while it is shown, never while hidden.
    /// </summary>
    public void RefreshIfStale(bool recountUsages = false)
    {
        GumProjectSave? project = _projectState.GumProjectSave;
        if (KeyOf(project) != _shownKey)
        {
            Refresh();
        }
        else if (recountUsages && project != null && IsTableVisible && UsagesChanged(project))
        {
            RefreshKeepingRow(SelectedRow?.Path);
        }
    }

    private bool UsagesChanged(GumProjectSave project)
    {
        IReadOnlyDictionary<string, int> counts = DesignTokenUsages.CountByReference(project);
        string prefix = "{" + SelectedFile?.Alias + ":";
        return _allRows.Where(row => row.IsToken)
            .Any(row => (counts.TryGetValue(prefix + row.Path + "}", out int count) ? count : 0) != row.UsedBy);
    }

    /// <inheritdoc/>
    public void ShowToken(DesignTokenInfo token)
    {
        Refresh();
        DesignTokenFileItem? file = Files.FirstOrDefault(item => item.Alias == token.Alias);
        if (file != null)
        {
            SelectedFile = file;
            SelectedRow = Rows.FirstOrDefault(row => row.IsToken && row.Path == token.Path);
        }
        ShowRequested?.Invoke();
    }

    /// <summary>Creates <c>Design.tokens.json</c> beside the <c>.gumx</c> with no tokens, lists it under alias <c>Design</c>, and shows it.</summary>
    [RelayCommand(CanExecute = nameof(CanCreateTokenFile))]
    private void NewTokenFile()
    {
        GumProjectSave? project = _projectState.GumProjectSave;
        if (project == null || !CanCreateTokenFile)
        {
            return;
        }
        DesignTokenFileReference reference = DesignTokenFileAdder.CreateDefaultFile();
        string fullPath = FullPathOf(project, reference.Path);
        if (!File.Exists(fullPath) && !_writer.TryWriteFile(fullPath, TokenDocument.Create().ToUtf8Bytes(), out string? error))
        {
            // The empty state stays, saying why (a read-only project folder).
            EmptyStateMessage = error!;
            return;
        }
        // No undo lock is held, so the adder's undo record is dropped: creating the file is not an undo step.
        DesignTokenFileAdder.Add(project, reference, _fileCommands, _undoManager);
        DesignTokenResolution.Invalidate();
        Refresh();
    }

    /// <summary>
    /// Lists a token file picked on disk under an alias the user gives, and shows it. A file outside the project folder is
    /// referenced where it is or copied beside the <c>.gumx</c>, the choice a texture picked from outside the folder offers.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanCreateTokenFile))]
    private void AddExistingTokenFile()
    {
        GumProjectSave? project = _projectState.GumProjectSave;
        if (project == null || !CanCreateTokenFile)
        {
            return;
        }
        string? picked = _dialogService.OpenFile(new OpenFileDialogOptions
        {
            Title = "Add Token File",
            Filter = "Design token files (*.tokens.json;*.json)|*.tokens.json;*.json|All files (*.*)|*.*",
        })?.FirstOrDefault();
        if (picked == null)
        {
            return;
        }
        string directory = Path.GetDirectoryName(project.FullFileName)!;
        string fullPath = Path.GetFullPath(picked);
        // Case is folded only where the file system ignores it, so two files differing by case on Linux stay two files.
        StringComparison comparison = OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        DesignTokenFileReference? listed = project.DesignTokenFiles.FirstOrDefault(file =>
            !string.IsNullOrEmpty(file.Path) && string.Equals(FullPathOf(project, file.Path), fullPath, comparison));
        if (listed != null)
        {
            _dialogService.ShowMessage($"\"{Path.GetFileName(listed.Path)}\" is already in the project as \"{listed.Alias}\".");
            return;
        }
        if (!FileManager.IsRelativeTo(fullPath, directory + Path.DirectorySeparatorChar))
        {
            DialogChoices<string> choices = new()
            {
                ["reference-current"] = "Reference the file in its current location",
                ["copy-relative"] = "Copy the file relative to the Gum project and reference the copy",
            };
            string? choice = _dialogService.ShowChoices($"{Path.GetFileName(fullPath)} is not in the project folder. What would you like to do?",
                choices, canCancel: true);
            if (choice == null)
            {
                return;
            }
            if (choice == "copy-relative")
            {
                string copy = Path.Combine(directory, Path.GetFileName(fullPath));
                if (File.Exists(copy))
                {
                    _dialogService.ShowMessage($"The project folder already has a file named \"{Path.GetFileName(copy)}\". Pick that file, or rename one of them.");
                    return;
                }
                byte[] bytes;
                try
                {
                    bytes = File.ReadAllBytes(fullPath);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    _dialogService.ShowMessage($"Could not read \"{Path.GetFileName(fullPath)}\": {exception.Message}");
                    return;
                }
                if (!_writer.TryWriteFile(copy, bytes, out string? error))
                {
                    _dialogService.ShowMessage(error!);
                    return;
                }
                fullPath = copy;
            }
        }
        string fileName = Path.GetFileName(fullPath);
        string defaultAlias = fileName.EndsWith(".tokens.json", StringComparison.OrdinalIgnoreCase)
            ? fileName.Substring(0, fileName.Length - ".tokens.json".Length)
            : Path.GetFileNameWithoutExtension(fileName);
        string? alias = _dialogService.GetUserString($"Alias for \"{fileName}\". Rows use it as {{Alias:colors.primary}}.", "Add Token File",
            new GetUserStringOptions
            {
                InitialValue = defaultAlias,
                PreSelect = true,
                Validator = candidate => AliasRefusal(project, candidate),
            });
        if (alias == null)
        {
            return;
        }
        // As New token file: listing the file is not an undo step.
        DesignTokenFileAdder.Add(project, new DesignTokenFileReference
        {
            Alias = alias.Trim(),
            Path = Path.GetRelativePath(directory, fullPath).Replace('\\', '/'),
        }, _fileCommands, _undoManager);
        DesignTokenResolution.Invalidate();
        Refresh();
        SelectedFile = Files.FirstOrDefault(file => file.Alias == alias.Trim()) ?? SelectedFile;
    }

    // Why a new token file cannot be listed under alias; null when it can. AmberIndex decides what an alias may hold.
    private static string? AliasRefusal(GumProjectSave project, string? alias)
    {
        string trimmed = alias?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
        {
            return "Enter an alias.";
        }
        if (!TokenReference.TryParse("{" + trimmed + ":token}", out TokenReference? reference) || reference!.Alias != trimmed)
        {
            return "An alias can't hold spaces, {, } or :.";
        }
        return project.DesignTokenFiles.Any(file => file.Alias == trimmed)
            ? $"The project already has a token file with alias {trimmed}."
            : null;
    }

    /// <summary>Whether the selected file has an edit to undo.</summary>
    public bool CanUndo => SelectedFile != null && _writer.CanUndo(SelectedFile.FullPath);

    /// <summary>Whether the selected file has an undone edit to redo.</summary>
    public bool CanRedo => SelectedFile != null && _writer.CanRedo(SelectedFile.FullPath);

    /// <summary>
    /// Sets <paramref name="row"/>'s value from <paramref name="text"/>: a color as <c>#RRGGBB</c> or <c>#RRGGBBAA</c> (written
    /// as hex), a number, any string, or <c>true</c>/<c>false</c>. When the text does not fit the type or the file refuses
    /// it, the file is left as it was and the row shows why. An <see cref="SetPropertyCommitType.Intermediate"/> value, a
    /// picker drag step, is written and re-baked with no history step and leaves the row as it is; the next full value
    /// records the whole pick as one step (<see cref="IDesignTokenWriter.TryEdit"/>).
    /// </summary>
    public bool TrySetValue(DesignTokenTableRow row, string text, SetPropertyCommitType commitType = SetPropertyCommitType.Full)
    {
        if (!row.IsEditable)
        {
            return false;
        }
        _previewPath = commitType == SetPropertyCommitType.Intermediate ? row.Path : null;
        string? error = TryParseValue(row.Path, row.Type, text, out Func<TokenDocument, TokenEditResult>? edit);
        return error == null ? TryEdit(row.Path, $"Set {row.Path} to {text.Trim()}", edit!, null, text, commitType) : Refuse(row.Path, error, null, text);
    }

    /// <summary>
    /// Commits the picker's <paramref name="text"/> as one full edit while <paramref name="row"/>'s preview is still open.
    /// A change to the token data (undo, an outside edit, a project load or close) ends the preview and drops the pick, so
    /// a picker closed by the rebuild that change causes writes nothing.
    /// </summary>
    public bool CommitPreview(DesignTokenTableRow row, string text)
    {
        if (_previewPath != row.Path || SelectedFile == null || DesignTokenResolution.GetPreview(SelectedFile.FullPath) == null)
        {
            return false;
        }
        return TrySetValue(row, text);
    }

    /// <summary>Sets <paramref name="row"/>'s description; an empty one removes it.</summary>
    public bool TrySetDescription(DesignTokenTableRow row, string text)
    {
        string? description = string.IsNullOrWhiteSpace(text) ? null : text;
        if (row.IsGroup || description == row.Description)
        {
            return !row.IsGroup;
        }
        return TryEdit(row.Path, $"Set description of {row.Path}", document => document.SetDescription(row.Path, description));
    }

    /// <summary>The tokens <paramref name="row"/> can alias: the shown file's other tokens of its type, in file order.</summary>
    public IReadOnlyList<string> AliasCandidates(DesignTokenTableRow row) => _allRows
        .Where(item => item.IsToken && item.Type == row.Type && item.Path != row.Path)
        .Select(item => item.Path)
        .ToList();

    /// <summary>The swatch of the shown file's token at <paramref name="path"/>, filtered out or not; null when it has none.</summary>
    public string? SwatchColorOf(string path) => _allRows.FirstOrDefault(item => item.IsToken && item.Path == path)?.SwatchColor;

    /// <summary>
    /// Makes <paramref name="row"/> an alias of <paramref name="targetPath"/>, as one step. A token of another type is refused
    /// here, as is a loop: AmberIndex lets a token without its own <c>$type</c> take its target's, which would silently change the type of a
    /// token in a typed group. AmberIndex refuses a missing token. The row then shows why and the file is unchanged.
    /// </summary>
    public bool SetAlias(DesignTokenTableRow row, string targetPath)
    {
        if (row.IsGroup)
        {
            return false;
        }
        DesignTokenTableRow? target = _allRows.FirstOrDefault(item => item.IsToken && item.Path == targetPath);
        // A broken alias has no type (#9018 PR6), so it may point at any token; that is how it gets fixed.
        if (target != null && row.Type != null && target.Type != row.Type)
        {
            return Refuse(row.Path, $"{row.Path} can't point at {targetPath}: it is a {target.Type} token, and {row.Path} is a {row.Type}.");
        }
        // A loop is caught here so the row says it plainly; AmberIndex would refuse it too, in spec terms.
        List<string> chain = new List<string> { row.Path, targetPath };
        for (DesignTokenTableRow? step = target; step?.AliasTarget != null && chain.Count <= _allRows.Count; step = _allRows.FirstOrDefault(item => item.IsToken && item.Path == step.AliasTarget))
        {
            chain.Add(step.AliasTarget);
            if (step.AliasTarget == row.Path)
            {
                return Refuse(row.Path, $"{row.Path} can't point at {targetPath}: that makes a loop ({string.Join(" → ", chain)}).");
            }
        }
        return TryEdit(row.Path, $"Alias {row.Path} to {targetPath}", document => document.SetAlias(row.Path, targetPath));
    }

    /// <summary>"Use a value instead": replaces <paramref name="row"/>'s alias with the value it resolves to now, as one step.</summary>
    public bool ClearAlias(DesignTokenTableRow row)
    {
        GumProjectSave? project = _projectState.GumProjectSave;
        if (!row.IsAlias || SelectedFile == null || project == null)
        {
            return false;
        }
        // Copies the target's value as JSON, so every type keeps its own shape (a dimension stays { value, unit }).
        DesignTokenFileReference reference = new DesignTokenFileReference { Alias = SelectedFile.Alias, Path = SelectedFile.Path };
        if (!DesignTokenResolution.TryGetResolvedValueJson(project, reference, row.Path, out string json))
        {
            return Refuse(row.Path, $"{row.AliasTarget} gives no value to copy.");
        }
        string description = row.Value == null ? $"Set {row.Path} to its value" : $"Set {row.Path} to {row.Value}";
        return TryEdit(row.Path, description, document => document.SetRawValue(row.Path, json));
    }

    /// <summary>
    /// Sets one value of a typography token from <paramref name="text"/>, rewriting only that value: the others keep their
    /// units and the font's fallback names stay. A refused value stays in its box with the reason.
    /// </summary>
    public bool TrySetTypography(DesignTokenTableRow row, DesignTokenTypographyField field, string text)
    {
        GumProjectSave? project = _projectState.GumProjectSave;
        if (!row.IsTypographyEditor || SelectedFile == null || project == null)
        {
            return false;
        }
        DesignTokenFileReference reference = new DesignTokenFileReference { Alias = SelectedFile.Alias, Path = SelectedFile.Path };
        if (!DesignTokenResolution.TryGetTypographyValue(project, reference, row.Path, out TokenTypography current))
        {
            return Refuse(row.Path, "The token gives no typography value.", field, text);
        }
        string trimmed = text.Trim();
        TokenTypography? updated = null;
        string? error = null;
        switch (field)
        {
            case DesignTokenTypographyField.Font:
                if (trimmed.Length == 0)
                {
                    error = "Enter a font name.";
                    break;
                }
                List<string> names = current.FontFamily.Names.ToList();
                names[0] = trimmed;
                updated = new TokenTypography(new TokenFontFamily(names.ToArray()), current.FontSize, current.FontWeight, current.LetterSpacing, current.LineHeight);
                break;
            case DesignTokenTypographyField.Bold:
                if (!bool.TryParse(trimmed, out bool bold))
                {
                    error = "Enter true or false.";
                    break;
                }
                // Gum reads 600 and up as bold; a weight already on the asked side (800, 500) stays as written.
                if (current.FontWeight.Value >= 600 == bold)
                {
                    _refusal = null;
                    RefreshKeepingRow(row.Path);
                    return true;
                }
                updated = new TokenTypography(current.FontFamily, current.FontSize, new TokenFontWeight(bold ? 700 : 400), current.LetterSpacing, current.LineHeight);
                break;
            default:
                if (!double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) || !double.IsFinite(number))
                {
                    error = "Enter a number.";
                    break;
                }
                TokenDimension pixels = new TokenDimension(number, TokenDimensionUnit.Px);
                updated = field switch
                {
                    DesignTokenTypographyField.Size => new TokenTypography(current.FontFamily, pixels, current.FontWeight, current.LetterSpacing, current.LineHeight),
                    DesignTokenTypographyField.LetterSpacing => new TokenTypography(current.FontFamily, current.FontSize, current.FontWeight, pixels, current.LineHeight),
                    _ => new TokenTypography(current.FontFamily, current.FontSize, current.FontWeight, current.LetterSpacing, number),
                };
                break;
        }
        if (error != null)
        {
            return Refuse(row.Path, error, field, text);
        }
        TokenTypography value = updated!.Value;
        return TryEdit(row.Path, $"Set {FieldLabel(field)} of {row.Path} to {trimmed}", document => document.SetValue(row.Path, value), field, text);
    }

    /// <summary>The editor's label for <paramref name="field"/>.</summary>
    public static string FieldLabel(DesignTokenTypographyField field) => field switch
    {
        DesignTokenTypographyField.Font => "Font",
        DesignTokenTypographyField.Size => "Size",
        DesignTokenTypographyField.Bold => "Bold",
        DesignTokenTypographyField.LetterSpacing => "Letter spacing",
        _ => "Line height",
    };

    private static DesignTokenTypographyFields? ReadTypography(GumProjectSave project, DesignTokenFileReference reference, string path, out TokenTypography value)
    {
        if (!DesignTokenResolution.TryGetTypographyValue(project, reference, path, out value))
        {
            return null;
        }
        double remBase = project.DesignTokenRemBase;
        return new DesignTokenTypographyFields(
            value.FontFamily.Names[0],
            NumberText(value.FontSize.ToPixels(remBase)),
            value.FontWeight.Value >= 600,
            NumberText(value.LetterSpacing.ToPixels(remBase)),
            NumberText(value.LineHeight));
    }

    private static string NumberText(double value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>Undoes the selected file's last edit.</summary>
    public void PerformUndo() => StepHistory(_writer.Undo);

    /// <summary>Redoes the selected file's last undone edit.</summary>
    public void PerformRedo() => StepHistory(_writer.Redo);

    /// <summary>The shown file, as the History tab names it above the steps.</summary>
    public string? HistoryName => SelectedFile?.DisplayName;

    /// <summary>The selected file's steps, oldest first, as the History tab lists them while the tab has focus.</summary>
    public IReadOnlyList<string> HistoryItems => SelectedFile == null ? Array.Empty<string>() : _writer.GetHistory(SelectedFile.FullPath, out _);

    /// <summary>The index in <see cref="HistoryItems"/> of the last applied step; -1 when none is.</summary>
    public int UndoIndex
    {
        get
        {
            if (SelectedFile == null)
            {
                return -1;
            }
            _writer.GetHistory(SelectedFile.FullPath, out int undoIndex);
            return undoIndex;
        }
    }

    /// <summary>Raised when a token file's history changes.</summary>
    public event Action? HistoryChanged;

    /// <summary>The types + Token offers, in menu order, with their menu text and icon.</summary>
    public static IReadOnlyList<(string Type, string Header, string IconKey)> AddableTypes { get; } = new[]
    {
        ("color", "Color", ContextMenuIconKeys.Color),
        ("number", "Number", ContextMenuIconKeys.NumberToken),
        ("string", "String", ContextMenuIconKeys.Fonts),
        ("boolean", "Boolean", ContextMenuIconKeys.BooleanToken),
    };

    /// <summary>
    /// + Token: asks for a name and adds a token of <paramref name="type"/> to its group (<c>colors</c>, <c>numbers</c>...)
    /// of the shown file, with a starting value (white, 0, empty, false), as one step. The prompt refuses a name the file
    /// would refuse, with AmberIndex's reason.
    /// </summary>
    public void AddToken(string type)
    {
        if (SelectedFile == null)
        {
            return;
        }
        string group = DesignTokenTypeGroups.GroupOf(type);
        string header = AddableTypes.First(item => item.Type == type).Header;
        string valueJson = type switch
        {
            "color" => "\"#ffffff\"",
            "number" => "0",
            "string" => "\"\"",
            _ => "false",
        };
        Func<TokenDocument, TokenEditResult> Add(string name) => document => DesignTokenTypeGroups.AddToken(document, type, group + "." + name, valueJson);
        string fullPath = SelectedFile.FullPath;
        string? name = _dialogService.GetUserString($"Name of the token in the {group} group of \"{Path.GetFileName(SelectedFile.Path)}\".",
            $"New {header} Token", new GetUserStringOptions
            {
                InitialValue = string.Empty,
                Validator = candidate => File.Exists(fullPath)
                    ? RefusalOf(Add(candidate ?? string.Empty)(TokenDocument.LoadFile(fullPath)))
                    : Path.GetFileName(fullPath) + " was not found.",
            });
        if (name != null)
        {
            TryEdit(group + "." + name, $"Add {group}.{name}", Add(name));
        }
    }

    /// <summary>
    /// What renaming or moving <paramref name="row"/>'s token rewrites besides the token itself, one line per row and per
    /// alias, as an element rename's confirmation lists its changes; empty when nothing reads the token.
    /// </summary>
    public string ChangesDetails(DesignTokenTableRow row)
    {
        GumProjectSave? project = _projectState.GumProjectSave;
        if (project == null || SelectedFile == null)
        {
            return string.Empty;
        }
        List<string> sections = new List<string>();
        IReadOnlyList<DesignTokenUsage> usages = Usages(row);
        if (usages.Count > 0)
        {
            sections.Add("The following rows will be updated:" + string.Concat(usages.Select(usage => "\n• " + usage.Describe())));
        }
        List<string> aliases = _allRows.Where(item => item.IsToken && item.AliasTarget == row.Path).Select(item => item.Path).ToList();
        if (aliases.Count > 0)
        {
            sections.Add($"The following aliases in \"{Path.GetFileName(SelectedFile.Path)}\" will be updated:" +
                string.Concat(aliases.Select(alias => "\n• " + alias)));
        }
        return string.Join("\n\n", sections);
    }

    /// <summary>Why <paramref name="name"/> cannot be <paramref name="row"/>'s new name, in Gum's words; null when it can.</summary>
    public string? RenameRefusal(DesignTokenTableRow row, string? name)
    {
        string trimmed = name?.Trim() ?? string.Empty;
        if (NameRefusal(trimmed) is { } refusal)
        {
            return refusal;
        }
        if (trimmed == row.Path.Substring(row.Path.LastIndexOf('.') + 1))
        {
            return null;
        }
        return UnresolvedRefusal(row) ?? TakenRefusal(DesignTokenStructure.Renamed(row.Path, trimmed)) ??
            DryRun(document => DesignTokenStructure.Rename(document, row.Path, trimmed));
    }

    /// <summary>
    /// Renames <paramref name="row"/>'s token to <paramref name="name"/> and rewrites every reference to it, in its file
    /// and in every element, as one step of the file's history. A refused name shows on the row and changes nothing.
    /// </summary>
    public bool TryRename(DesignTokenTableRow row, string name)
    {
        string? refusal = RenameRefusal(row, name);
        if (refusal != null)
        {
            return Refuse(row.Path, refusal);
        }
        string trimmed = name.Trim();
        return Restructure(row.Path, DesignTokenStructure.Renamed(row.Path, trimmed), $"Rename {row.Path} to {trimmed}",
            document => DesignTokenStructure.Rename(document, row.Path, trimmed));
    }

    /// <summary>Asks for <paramref name="row"/>'s new name, saying what the rename rewrites, then renames it.</summary>
    public void RenameToken(DesignTokenTableRow row)
    {
        if (!row.IsToken || SelectedFile == null)
        {
            return;
        }
        string? name = _dialogService.GetUserString("Enter new name:", "Rename Token", new GetUserStringOptions
        {
            InitialValue = row.Path.Substring(row.Path.LastIndexOf('.') + 1),
            PreSelect = true,
            Validator = candidate => RenameRefusal(row, candidate),
        });
        if (name != null && (RenameRefusal(row, name) != null ||
            Confirm("rename", row, DesignTokenStructure.Renamed(row.Path, name.Trim()))))
        {
            TryRename(row, name);
        }
    }

    // The element rename's confirmation (RenameLogic): asked when something reads the token, listing what changes, or
    // when the file is outside the project folder, where other projects may read it and are not rewritten (decision 3).
    private bool Confirm(string verb, DesignTokenTableRow row, string newPath)
    {
        List<string> sections = new List<string>();
        string details = ChangesDetails(row);
        if (details.Length > 0)
        {
            sections.Add(details);
        }
        GumProjectSave? project = _projectState.GumProjectSave;
        if (project != null && SelectedFile != null &&
            !FileManager.IsRelativeTo(SelectedFile.FullPath, Path.GetDirectoryName(project.FullFileName)! + Path.DirectorySeparatorChar))
        {
            sections.Add($"{Path.GetFileName(SelectedFile.FullPath)} is outside the project folder, so other projects that use it are not rewritten.");
        }
        return sections.Count == 0 ||
            _dialogService.ShowYesNoMessage($"Are you sure you want to {verb} \"{row.Path}\" to \"{newPath}\"?\n\n{string.Join("\n\n", sections)}",
                verb == "move" ? "Move Token?" : "Rename Token?");
    }

    // Decision 3: a rename or move is refused up front while a row reading the token gives no value, since the rewrite
    // could not keep that row working.
    private string? UnresolvedRefusal(DesignTokenTableRow row)
    {
        GumProjectSave? project = _projectState.GumProjectSave;
        if (project == null || SelectedFile == null)
        {
            return null;
        }
        IReadOnlyList<DesignTokenUsage> unresolved = DesignTokenUsages.FindUnresolved(project, "{" + SelectedFile.Alias + ":" + row.Path + "}");
        return unresolved.Count == 0 ? null :
            string.Join(", ", unresolved.Select(usage => usage.Describe())) +
            (unresolved.Count == 1 ? " doesn't" : " don't") + " give a value now, so renaming or moving the token could not keep " +
            (unresolved.Count == 1 ? "it working. Fix that row first." : "them working. Fix those rows first.");
    }

    /// <summary>Why <paramref name="name"/> cannot name a copy of <paramref name="row"/>'s token, in Gum's words; null when it can.</summary>
    public string? DuplicateRefusal(DesignTokenTableRow row, string? name)
    {
        string trimmed = name?.Trim() ?? string.Empty;
        return NameRefusal(trimmed) ?? TakenRefusal(DesignTokenStructure.Renamed(row.Path, trimmed)) ??
            DryRun(document => document.Duplicate(row.Path, trimmed));
    }

    /// <summary>
    /// Copies <paramref name="row"/>'s token, value, type and description, to <paramref name="name"/> in the same group, as
    /// one step of the file's history, and selects the copy. A refused name shows on the row and changes nothing.
    /// </summary>
    public bool TryDuplicate(DesignTokenTableRow row, string name)
    {
        string? refusal = DuplicateRefusal(row, name);
        if (refusal != null)
        {
            return Refuse(row.Path, refusal);
        }
        string trimmed = name.Trim();
        return TryEdit(DesignTokenStructure.Renamed(row.Path, trimmed), $"Duplicate {row.Path} as {trimmed}",
            document => document.Duplicate(row.Path, trimmed));
    }

    /// <summary>Asks for the copy's name, offering the token's name with the first free number, then duplicates it.</summary>
    public void DuplicateToken(DesignTokenTableRow row)
    {
        if (!row.IsToken || SelectedFile == null)
        {
            return;
        }
        string baseName = row.Path.Substring(row.Path.LastIndexOf('.') + 1);
        string initial = Enumerable.Range(2, 1000).Select(number => baseName + number)
            .First(candidate => TakenRefusal(DesignTokenStructure.Renamed(row.Path, candidate)) == null);
        string? name = _dialogService.GetUserString($"Name of the copy of {row.Path}.", "Duplicate Token", new GetUserStringOptions
        {
            InitialValue = initial,
            PreSelect = true,
            Validator = candidate => DuplicateRefusal(row, candidate),
        });
        if (name != null)
        {
            TryDuplicate(row, name);
        }
    }

    /// <summary>The groups <paramref name="row"/>'s token can move to: the other top-level groups of its type.</summary>
    public IReadOnlyList<string> MoveTargets(DesignTokenTableRow row)
    {
        string parent = ParentOf(row.Path);
        return _allRows.Where(item => item.IsGroup && item.Type == row.Type && item.Path != parent).Select(item => item.Path).ToList();
    }

    /// <summary>
    /// Moves <paramref name="row"/>'s token into <paramref name="groupPath"/>, rewriting every reference, as one step. Asks
    /// first when anything else reads the token; a name the group already has is refused on the row.
    /// </summary>
    public bool TryMove(DesignTokenTableRow row, string groupPath)
    {
        if (!row.IsToken || SelectedFile == null)
        {
            return false;
        }
        string newPath = DesignTokenStructure.Moved(row.Path, groupPath);
        string? refusal = UnresolvedRefusal(row) ?? TakenRefusal(newPath) ?? DryRun(document => DesignTokenStructure.Move(document, row.Path, groupPath));
        if (refusal != null)
        {
            return Refuse(row.Path, refusal);
        }
        if (!Confirm("move", row, newPath))
        {
            return false;
        }
        return Restructure(row.Path, newPath, $"Move {row.Path} to {groupPath}", document => DesignTokenStructure.Move(document, row.Path, groupPath));
    }

    // A plain message for a name no token can have; AmberIndex's own text names spec sections.
    private static string? NameRefusal(string trimmed) =>
        trimmed.Length == 0 ? "Enter a name."
        : trimmed.IndexOfAny(new[] { '{', '}', '.' }) >= 0 || trimmed.StartsWith("$") ? "A name can't hold {, } or . or start with $."
        : null;

    private static string ParentOf(string path) => path.LastIndexOf('.') is int dot and >= 0 ? path.Substring(0, dot) : string.Empty;

    // A plain message when newPath is a token or group already; AmberIndex's own text names spec sections.
    private string? TakenRefusal(string newPath) =>
        _allRows.Any(item => item.IsToken && (item.Path == newPath || item.Path.StartsWith(newPath + ".", StringComparison.Ordinal)))
            ? $"{ParentOf(newPath)} already has a token named {newPath.Substring(newPath.LastIndexOf('.') + 1)}."
            : null;

    // AmberIndex's refusal of the edit, tried on a copy of the file; null when it would apply.
    private string? DryRun(Func<TokenDocument, TokenEditResult> edit) =>
        SelectedFile == null || !File.Exists(SelectedFile.FullPath) ? null : RefusalOf(edit(TokenDocument.LoadFile(SelectedFile.FullPath)));

    private static string? RefusalOf(TokenEditResult result) =>
        result.Error == null ? null : GumRuntime.DesignTokenFileSet.PlainMessage(result.Error.Message);

    // A rename or move: the file edit and the rewrite of every element row, as one step of the file's history.
    private bool Restructure(string oldPath, string newPath, string description, Func<TokenDocument, TokenEditResult> edit)
    {
        if (SelectedFile == null)
        {
            return false;
        }
        DesignTokenReferenceRename rename = new DesignTokenReferenceRename(
            "{" + SelectedFile.Alias + ":" + oldPath + "}", "{" + SelectedFile.Alias + ":" + newPath + "}");
        if (!_writer.TryEdit(SelectedFile.FullPath, description, edit, out string? refusal, rename))
        {
            return Refuse(oldPath, refusal ?? "The token file refused the change.");
        }
        _refusal = null;
        RefreshKeepingRow(newPath);
        return true;
    }

    /// <summary>
    /// Deletes <paramref name="row"/>'s token as one step. When rows of the project read it, asks first, naming them; a
    /// token another token aliases is refused by AmberIndex and the row shows why.
    /// </summary>
    public void DeleteToken(DesignTokenTableRow row)
    {
        GumProjectSave? project = _projectState.GumProjectSave;
        if (row.IsGroup || SelectedFile == null || project == null)
        {
            return;
        }
        IReadOnlyList<DesignTokenUsage> usages = Usages(row);
        if (usages.Count > 0)
        {
            string message = $"Delete \"{row.Path}\"? These rows will lose their value and show GUM0051:\n" +
                string.Join("\n", usages.Select(usage => "• " + usage.Describe()));
            MessageDialogStyle style = new MessageDialogStyle { AffirmativeText = "Delete", NegativeText = "Cancel" };
            if (_dialogService.ShowMessage(message, "Delete Token", style) != MessageDialogResult.Affirmative)
            {
                return;
            }
        }
        TryEdit(row.Path, $"Delete {row.Path}", document => document.Delete(row.Path));
    }

    /// <summary>Opens the selected file in the OS's default app for it.</summary>
    [RelayCommand]
    private void OpenInEditor()
    {
        if (SelectedFile != null)
        {
            _revealService.OpenFile(SelectedFile.FullPath);
        }
    }

    private bool TryEdit(string path, string description, Func<TokenDocument, TokenEditResult> edit,
        DesignTokenTypographyField? field = null, string? text = null, SetPropertyCommitType commitType = SetPropertyCommitType.Full)
    {
        if (SelectedFile == null)
        {
            return false;
        }
        if (!_writer.TryEdit(SelectedFile.FullPath, description, edit, out string? refusal, commitType: commitType))
        {
            return Refuse(path, refusal ?? "The token file refused the change.", field, text);
        }
        _refusal = null;
        RefreshKeepingRow(path);
        return true;
    }

    private bool Refuse(string path, string message, DesignTokenTypographyField? field = null, string? text = null)
    {
        _refusal = (path, message, field, text);
        RefreshKeepingRow(path);
        return false;
    }

    private void StepHistory(Action<string> step)
    {
        if (SelectedFile == null)
        {
            return;
        }
        string? path = SelectedRow?.Path;
        _refusal = null;
        step(SelectedFile.FullPath);
        RefreshKeepingRow(path);
    }

    private void RefreshKeepingRow(string? path)
    {
        Refresh();
        SelectedRow = Rows.FirstOrDefault(item => item.IsToken && item.Path == path);
        NotifyPropertyChanged(nameof(CanUndo));
        NotifyPropertyChanged(nameof(CanRedo));
    }

    // Null with the edit to run when the text fits the type; otherwise why it does not.
    private static string? TryParseValue(string path, string? type, string text, out Func<TokenDocument, TokenEditResult>? edit)
    {
        edit = null;
        string trimmed = text.Trim();
        switch (type)
        {
            case "color":
                string hex = trimmed.StartsWith('#') ? trimmed.Substring(1) : trimmed;
                if ((hex.Length != 6 && hex.Length != 8) || !uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint packed))
                {
                    return "Enter a color as #RRGGBB or #RRGGBBAA.";
                }
                uint rgba = hex.Length == 6 ? (packed << 8) | 0xFF : packed;
                TokenColor color = new TokenColor(TokenColorSpace.Srgb, (rgba >> 24) / 255.0, ((rgba >> 16) & 0xFF) / 255.0,
                    ((rgba >> 8) & 0xFF) / 255.0, (rgba & 0xFF) / 255.0, "#" + hex.Substring(0, 6).ToLowerInvariant());
                edit = document => document.SetValue(path, color, TokenColorForm.Hex);
                return null;
            case "number":
                if (!double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) || !double.IsFinite(number))
                {
                    return "Enter a number.";
                }
                edit = document => document.SetValue(path, number);
                return null;
            case "boolean":
                if (!bool.TryParse(trimmed, out bool flag))
                {
                    return "Enter true or false.";
                }
                edit = document => document.SetRawValue(path, flag ? "true" : "false");
                return null;
            default:
                string json = JsonSerializer.Serialize(text, RelaxedJson);
                edit = document => document.SetRawValue(path, json);
                return null;
        }
    }

    // Escapes only what JSON requires, so a quote is written as \" and not ".
    private static readonly JsonSerializerOptions RelaxedJson = new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private void FillRows()
    {
        FillAllRows();
        ApplyFilter();
    }

    // A token shows when its path contains the filter text, so a group's name shows its whole group; a heading shows
    // when any of its tokens does.
    // While a picker previews a value, rows are refreshed in place: a row whose values changed is replaced and the previewed
    // row is kept, so the picker on it stays open. Otherwise every row is rebuilt, which the view relies on to drop a
    // committed text box and to show a typography row opened or closed.
    private void ApplyFilter()
    {
        string filter = FilterText.Trim();
        List<DesignTokenTableRow> tokens = _allRows.Where(row => row.IsToken &&
            (filter.Length == 0 || row.Path.Contains(filter, StringComparison.OrdinalIgnoreCase))).ToList();
        List<DesignTokenTableRow> shown = _allRows
            .Where(row => row.IsToken ? tokens.Contains(row) : tokens.Any(token => GroupOf(token.Path) == row.Path))
            .ToList();
        string? previewPath = SelectedFile != null && DesignTokenResolution.GetPreview(SelectedFile.FullPath) != null ? _previewPath : null;
        if (previewPath != null && shown.Select(row => (row.IsGroup, row.Path)).SequenceEqual(Rows.Select(row => (row.IsGroup, row.Path))))
        {
            for (int i = 0; i < shown.Count; i++)
            {
                if (Rows[i] != shown[i] && Rows[i].Path != previewPath)
                {
                    Rows[i] = shown[i];
                }
            }
            return;
        }
        Rows.Clear();
        foreach (DesignTokenTableRow row in shown)
        {
            Rows.Add(row);
        }
    }

    private void FillAllRows()
    {
        _allRows.Clear();
        FileError = string.Empty;
        GumProjectSave? project = _projectState.GumProjectSave;
        DesignTokenFileItem? file = SelectedFile;
        if (project == null || file == null)
        {
            return;
        }
        // The file's own problem (missing, or its first parse error) shows above the table; a token in error, such as an
        // alias to a token an outside edit removed, on its row. The Errors tab reports both as GUM0053.
        List<DesignTokenFileErrors.FileProblem> problems = DesignTokenFileErrors.Find(file.Path, file.FullPath);
        FileError = problems.FirstOrDefault(problem => problem.TokenPath == null)?.Message ?? string.Empty;
        Dictionary<string, string> tokenProblems = problems.Where(problem => problem.TokenPath != null)
            .GroupBy(problem => problem.TokenPath!).ToDictionary(group => group.Key, group => group.First().Problem);
        DesignTokenFileReference reference = new DesignTokenFileReference { Alias = file.Alias, Path = file.Path };
        IReadOnlyList<DesignTokenInfo> tokens = DesignTokenResolution.GetTokenTable(project, new[] { reference });
        IReadOnlyDictionary<string, int> usedBy = DesignTokenUsages.CountByReference(project);

        // Top-level tokens come first, with no heading, so none reads as part of the group above it; the groups follow
        // in file order.
        foreach (IGrouping<string, DesignTokenInfo> group in tokens.GroupBy(token => GroupOf(token.Path)).OrderBy(group => group.Key.Length > 0))
        {
            if (group.Key.Length > 0)
            {
                List<string?> types = group.Select(token => token.Type).Distinct().ToList();
                _allRows.Add(new DesignTokenTableRow(true, group.Key, group.Key, types.Count == 1 ? types[0] : null));
            }
            foreach (DesignTokenInfo token in group)
            {
                string name = group.Key.Length == 0 ? token.Path : token.Path.Substring(group.Key.Length + 1);
                bool isEditable = !token.IsAlias && token.Type is "color" or "number" or "string" or "boolean" or "typography";
                (string Path, string Message, DesignTokenTypographyField? Field, string? Text)? refused =
                    _refusal is { } refusal && refusal.Path == token.Path ? refusal : null;
                DesignTokenTypographyFields? typography = token.Type == "typography" && !token.IsAlias
                    ? ReadTypography(project, reference, token.Path, out _) : null;
                _allRows.Add(new DesignTokenTableRow(false, name, token.Path, token.Type, token.Value,
                    token.Type == "color" ? token.Value : null, token.Description, isEditable && (token.Type != "typography" || typography != null),
                    refused?.Message ?? tokenProblems.GetValueOrDefault(token.Path), usedBy.TryGetValue(token.Reference, out int count) ? count : 0, token.AliasTarget, typography,
                    refused?.Field, refused?.Text));
            }
        }
    }

    private static string GroupOf(string path)
    {
        int dot = path.IndexOf('.');
        return dot < 0 ? string.Empty : path.Substring(0, dot);
    }

    private static List<DesignTokenFileItem> ReadFiles(GumProjectSave? project)
    {
        if (project == null || string.IsNullOrEmpty(project.FullFileName))
        {
            return new List<DesignTokenFileItem>();
        }
        IEnumerable<DesignTokenFileReference> files = project.UsesDesignTokens
            ? project.DesignTokenFiles.Concat(DesignTokenFileDiscovery.FindUnlistedFiles(project))
            : project.DesignTokenFiles;
        return files.Select(file => new DesignTokenFileItem(file.Alias, file.Path, FullPathOf(project, file.Path))).ToList();
    }

    private static string FullPathOf(GumProjectSave project, string path) =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(project.FullFileName)!, path));

    private static string? KeyOf(GumProjectSave? project) => project == null
        ? null
        : project.FullFileName + "|" + project.Version + "|" + string.Join("|", project.DesignTokenFiles.Select(file => file.Alias + "=" + file.Path)) + "|" +
          DesignTokenResolution.Generation;
}
