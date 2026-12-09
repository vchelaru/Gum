using System;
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

namespace Gum.Plugins.InternalPlugins.DesignTokens;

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
}

/// <summary>A row of the Tokens tab: a top-level group heading, or a token in it.</summary>
/// <param name="IsGroup">Whether this is a group heading.</param>
/// <param name="Name">The group's name, or the token's path inside its group (<c>primary</c>, <c>brand.primary</c>).</param>
/// <param name="Path">The full dot path (<c>colors.primary</c>), or the group's name.</param>
/// <param name="Type">The token's DTCG type; on a heading, the type its tokens share, or null when they differ.</param>
/// <param name="Value">The value as shown (<c>#2255FF</c>, <c>24</c>, <c>Arial · 18 px</c>); null for a heading.</param>
/// <param name="SwatchColor">A color token's value, shown as a swatch.</param>
/// <param name="Description">The token's <c>$description</c>.</param>
/// <param name="IsEditable">Whether the value is edited in place: a color, number, string or boolean that is not an alias.</param>
/// <param name="Error">Why the last edit of this row was refused; null when none.</param>
/// <param name="UsedBy">How many rows in the project read the token.</param>
public record DesignTokenTableRow(bool IsGroup, string Name, string Path, string? Type, string? Value = null,
    string? SwatchColor = null, string? Description = null, bool IsEditable = false, string? Error = null, int UsedBy = 0)
{
    /// <summary>Whether this is a token row, not a heading.</summary>
    public bool IsToken => !IsGroup;

    /// <summary>Whether the value is edited with a check box.</summary>
    public bool IsBooleanEditor => IsEditable && Type == "boolean";

    /// <summary>Whether the value is edited as text.</summary>
    public bool IsTextEditor => IsEditable && Type != "boolean";

    /// <summary>Whether the value is shown, not edited.</summary>
    public bool IsReadOnlyValue => !IsEditable;

    /// <summary>Whether <see cref="Error"/> has text.</summary>
    public bool HasError => Error != null;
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
    private string? _shownKey;
    private bool _isRefreshing;
    private (string Path, string Message)? _refusal;

    /// <summary>Creates the view model.</summary>
    public TokensTabViewModel(IProjectState projectState, IFileCommands fileCommands, IDesignTokenWriter writer,
        IFileSystemRevealService revealService, IUndoManager undoManager, IDialogService dialogService)
    {
        _projectState = projectState;
        _fileCommands = fileCommands;
        _writer = writer;
        _revealService = revealService;
        _undoManager = undoManager;
        _dialogService = dialogService;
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
            : $"Design tokens need project version {(int)GumProjectSave.GumxVersions.DesignTokens}, and this project is version {project.Version}.";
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
        return Rows.Where(row => row.IsToken)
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

    /// <summary>Whether the selected file has an edit to undo.</summary>
    public bool CanUndo => SelectedFile != null && _writer.CanUndo(SelectedFile.FullPath);

    /// <summary>Whether the selected file has an undone edit to redo.</summary>
    public bool CanRedo => SelectedFile != null && _writer.CanRedo(SelectedFile.FullPath);

    /// <summary>
    /// Sets <paramref name="row"/>'s value from <paramref name="text"/>: a color as <c>#RRGGBB</c> or <c>#RRGGBBAA</c> (written
    /// as hex), a number, any string, or <c>true</c>/<c>false</c>. When the text does not fit the type or the file refuses
    /// it, the file is left as it was and the row shows why.
    /// </summary>
    public bool TrySetValue(DesignTokenTableRow row, string text)
    {
        if (!row.IsEditable)
        {
            return false;
        }
        string? error = TryParseValue(row.Path, row.Type, text, out Func<TokenDocument, TokenEditResult>? edit);
        return error == null ? TryEdit(row.Path, $"Set {row.Path} to {text.Trim()}", edit!) : Refuse(row.Path, error);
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

    /// <summary>The types + Token offers, in menu order, with their menu text.</summary>
    public static IReadOnlyList<(string Type, string Header)> AddableTypes { get; } = new[]
    {
        ("color", "Color"), ("number", "Number"), ("string", "String"), ("boolean", "Boolean"),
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
        string? name = _dialogService.GetUserString($"Name of the token in the {group} group of {Path.GetFileName(SelectedFile.Path)}.",
            $"New {header} Token", new GetUserStringOptions
            {
                InitialValue = string.Empty,
                Validator = candidate => File.Exists(fullPath)
                    ? Add(candidate ?? string.Empty)(TokenDocument.LoadFile(fullPath)).Error?.Message
                    : Path.GetFileName(fullPath) + " was not found.",
            });
        if (name != null)
        {
            TryEdit(group + "." + name, $"Add {group}.{name}", Add(name));
        }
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
        IReadOnlyList<DesignTokenUsage> usages = DesignTokenUsages.Find(project, "{" + SelectedFile.Alias + ":" + row.Path + "}");
        if (usages.Count > 0)
        {
            string message = $"Delete {row.Path}? These rows will lose their value and show GUM0051:\n" +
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

    private bool TryEdit(string path, string description, Func<TokenDocument, TokenEditResult> edit)
    {
        if (SelectedFile == null)
        {
            return false;
        }
        if (!_writer.TryEdit(SelectedFile.FullPath, description, edit, out string? refusal))
        {
            return Refuse(path, refusal ?? "The token file refused the change.");
        }
        _refusal = null;
        RefreshKeepingRow(path);
        return true;
    }

    private bool Refuse(string path, string message)
    {
        _refusal = (path, message);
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
        Rows.Clear();
        FileError = string.Empty;
        GumProjectSave? project = _projectState.GumProjectSave;
        DesignTokenFileItem? file = SelectedFile;
        if (project == null || file == null)
        {
            return;
        }
        FileError = ReadFileError(file);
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
                Rows.Add(new DesignTokenTableRow(true, group.Key, group.Key, types.Count == 1 ? types[0] : null));
            }
            foreach (DesignTokenInfo token in group)
            {
                string name = group.Key.Length == 0 ? token.Path : token.Path.Substring(group.Key.Length + 1);
                bool isEditable = !token.IsAlias && token.Type is "color" or "number" or "string" or "boolean";
                string? error = _refusal is { } refusal && refusal.Path == token.Path ? refusal.Message : null;
                Rows.Add(new DesignTokenTableRow(false, name, token.Path, token.Type, token.Value,
                    token.Type == "color" ? token.Value : null, token.Description, isEditable, error,
                    usedBy.TryGetValue(token.Reference, out int count) ? count : 0));
            }
        }
    }

    // The file's first parse error with its line, or that it is missing; empty when it reads cleanly.
    private static string ReadFileError(DesignTokenFileItem file)
    {
        string name = Path.GetFileName(file.Path);
        if (!File.Exists(file.FullPath))
        {
            return name + " was not found.";
        }
        TokenError? error = TokenDocument.LoadFile(file.FullPath).Errors.FirstOrDefault(item => item.Severity == TokenErrorSeverity.Error);
        return error == null ? string.Empty : $"{name}, line {error.Line}: {error.Message}";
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
