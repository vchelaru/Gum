using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Logic.FileWatch;
using Gum.Managers;
using Gum.Plugins.InternalPlugins.DesignTokens;
using Gum.ProjectServices;
using Gum.Services.Dialogs;
using AmberIndex;
using ToolsUtilities;
using Gum.Services;
using Gum.ToolStates;
using Gum.Undo;
using GumRuntime;
using Gum.PropertyGridHelpers;
using WpfDataUi.DataTypes;

namespace Gum.Plugins.InternalPlugins.VariableGrid;

/// <summary>
/// The Variables tab's design token picker (#8975): which rows take tokens, and the menu that binds a row to one by
/// writing a <c>Prop = {Alias:path}</c> line to its <c>VariableReferences</c> list.
/// </summary>
public interface IDesignTokenPicker
{
    /// <summary>The row <paramref name="member"/> shows, or null when it takes no token (no chip).</summary>
    DesignTokenRow? GetRow(InstanceMember member);

    /// <summary>Every token in the project's token files, listed or found in its folder.</summary>
    IReadOnlyList<DesignTokenInfo> GetAllTokens();

    /// <summary>Whether a token in the project's token files (listed or found in its folder) fits <paramref name="row"/>.</summary>
    bool HasTokensFor(DesignTokenRow row);

    /// <summary>The picker menu for <paramref name="row"/>; reads the token files again.</summary>
    IReadOnlyList<DesignTokenMenuItem> BuildMenu(DesignTokenRow row);

    /// <summary>The token reference that binds <paramref name="row"/> (the whole right side is one token), or null.</summary>
    string? GetBinding(DesignTokenRow row);

    /// <summary>
    /// The token <see cref="GetBinding"/> names, with its type and value when a token file still has it; null when unbound.
    /// The row's pill shows it.
    /// </summary>
    DesignTokenInfo? GetBoundToken(DesignTokenRow row);

    /// <summary>Whether any of the selected rows is bound to a token; with different tokens (or some unbound), <see cref="GetBinding"/> is null.</summary>
    bool IsAnyBound(DesignTokenRow row);

    /// <summary>
    /// Binds <paramref name="row"/> to <paramref name="token"/>, replacing a line that already assigns the row, as one
    /// undo step. A file the project does not list yet is added to the .gumx under its alias, in the same undo step.
    /// </summary>
    void Pick(DesignTokenRow row, DesignTokenInfo token);

    /// <summary>Removes the line that binds <paramref name="row"/> to a token; the row keeps its value.</summary>
    void Remove(DesignTokenRow row);

    /// <summary>Whether <see cref="SaveAsToken"/> is offered for <paramref name="row"/>: an unbound row that takes tokens, in a project that uses design tokens.</summary>
    bool CanSaveAsToken(DesignTokenRow row);

    /// <summary>
    /// Asks for a name, adds the row's value as a token to the project's first token file (creating and listing
    /// <c>Design.tokens.json</c> when it has none), and binds the row to it, all as one undo step (#9016).
    /// </summary>
    void SaveAsToken(DesignTokenRow row);

    /// <summary>
    /// Whether <see cref="SaveTextStyleAsToken"/> is offered for <paramref name="row"/>: an unbound Font row whose owner has
    /// a value for each typography variable, in a project that uses design tokens and has no <c>Typography =</c> token row.
    /// </summary>
    bool CanSaveTextStyleAsToken(DesignTokenRow row);

    /// <summary>
    /// Asks for a name, saves the row owner's Font, FontSize, IsBold, LetterSpacing and LineHeightMultiplier as one
    /// <c>typography</c> token in the <c>typography</c> group, and binds it through a <c>Typography =</c> row, all as one undo
    /// step (#9019).
    /// </summary>
    void SaveTextStyleAsToken(DesignTokenRow row);
}

/// <summary>A Variables tab row as the token picker sees it.</summary>
/// <param name="LeftSide">The left side a binding writes: <c>X</c>, <c>Color</c>, <c>Font</c>.</param>
/// <param name="Types">The DTCG types the row takes.</param>
/// <param name="Element">The element that owns the reference list.</param>
/// <param name="Instance">The instance the row belongs to; null on an element row.</param>
/// <param name="State">The state whose reference list is edited.</param>
public record DesignTokenRow(string LeftSide, IReadOnlyCollection<string> Types, ElementSave Element, InstanceSave? Instance,
    StateSave State)
{
    /// <summary>The composite left side a typography token writes.</summary>
    public const string Typography = "Typography";

    /// <summary>The left side <paramref name="token"/> is written under: <c>Typography</c> for a typography token.</summary>
    public string LeftSideFor(DesignTokenInfo token) => token.Type == "typography" ? Typography : LeftSide;

    /// <summary>
    /// The DTCG types a variable declared as <paramref name="variableType"/> (<c>float</c>, <c>string</c>, <c>bool</c>)
    /// takes; empty when none. The chip and the References box suggestions both decide fit by this.
    /// </summary>
    public static IReadOnlyCollection<string> TypesFor(string variableType, string variableName) => variableType switch
    {
        "float" or "double" or "int" or "decimal" => new[] { "number", "dimension" },
        "string" => variableName == "Font" ? new[] { "string", "fontFamily", "typography" } : new[] { "string", "fontFamily" },
        "bool" => variableName == "IsBold" ? new[] { "boolean", "fontWeight" } : new[] { "boolean" },
        _ => Array.Empty<string>(),
    };

    /// <summary>The other selected instances' rows, bound and unbound with this one; empty for one selection.</summary>
    public IReadOnlyList<DesignTokenRow> Others { get; init; } = Array.Empty<DesignTokenRow>();

    internal IEnumerable<DesignTokenRow> All => Others.Prepend(this);

    internal string ListName => Instance == null ? "VariableReferences" : Instance.Name + ".VariableReferences";
}

/// <summary>One entry of the token picker menu. A separator has no header; a heading has no action.</summary>
public class DesignTokenMenuItem
{
    /// <summary>Creates an entry.</summary>
    public DesignTokenMenuItem(string header, Action? execute = null)
    {
        Header = header;
        Execute = execute;
    }

    /// <summary>The text; empty for a separator.</summary>
    public string Header { get; }

    /// <summary>A color token's value as <c>#RRGGBB</c> or <c>#RRGGBBAA</c>, shown as a swatch; null for other tokens.</summary>
    public string? SwatchColor { get; init; }

    /// <summary>The token's value, shown after the header.</summary>
    public string? Value { get; init; }

    /// <summary>The token's <c>$description</c>, shown as a tooltip.</summary>
    public string? Description { get; init; }

    /// <summary>Whether this token is the row's binding.</summary>
    public bool IsChecked { get; init; }

    /// <summary>What a click does; null for a section heading or a separator.</summary>
    public Action? Execute { get; }

    /// <summary>Whether this is a separator.</summary>
    public bool IsSeparator => Header.Length == 0;

    /// <summary>A separator.</summary>
    public static DesignTokenMenuItem Separator() => new DesignTokenMenuItem(string.Empty);
}

/// <inheritdoc/>
public class DesignTokenPicker : IDesignTokenPicker
{
    private readonly IProjectState _projectState;
    private readonly ISetVariableLogic _setVariableLogic;
    private readonly IFileCommands _fileCommands;
    private readonly IFileSystemRevealService _revealService;
    private readonly IUndoManager _undoManager;
    private readonly IPluginManager _pluginManager;
    private readonly Lazy<IVariableReferenceLogic> _variableReferenceLogic;
    private readonly IDialogService _dialogService;
    private readonly IFileWatchIgnoreList _fileWatchIgnoreList;
    private readonly IOutputManager _outputManager;
    // Null only in tests that build the picker without the Tokens tab; the tool always registers it.
    private readonly IDesignTokensTab? _tokensTab;
    private CachedTokens? _cache;

    /// <summary>The menu item, on a bound row's chip, that opens the Tokens tab on the bound token (#9018).</summary>
    public const string ShowInTokensTabHeader = "Show in Tokens tab";

    /// <summary>The menu item, on the chip and the row's right-click menu, that runs <see cref="SaveAsToken"/>.</summary>
    public const string SaveAsTokenHeader = "Save as Token...";

    /// <summary>The menu item, on the Font row's chip and right-click menu, that runs <see cref="SaveTextStyleAsToken"/>.</summary>
    public const string SaveTextStyleAsTokenHeader = "Save Text Style as Token...";

    /// <summary>Creates the picker.</summary>
    public DesignTokenPicker(IProjectState projectState, ISetVariableLogic setVariableLogic, IFileCommands fileCommands,
        IFileSystemRevealService revealService, IUndoManager undoManager, IPluginManager pluginManager,
        Lazy<IVariableReferenceLogic> variableReferenceLogic, IDialogService dialogService, IFileWatchIgnoreList fileWatchIgnoreList,
        IOutputManager outputManager, IDesignTokensTab? tokensTab = null)
    {
        _tokensTab = tokensTab;
        _dialogService = dialogService;
        _fileWatchIgnoreList = fileWatchIgnoreList;
        _outputManager = outputManager;
        _pluginManager = pluginManager;
        _variableReferenceLogic = variableReferenceLogic;
        _undoManager = undoManager;
        _projectState = projectState;
        _setVariableLogic = setVariableLogic;
        _fileCommands = fileCommands;
        _revealService = revealService;
    }

    /// <inheritdoc/>
    public DesignTokenRow? GetRow(InstanceMember member)
    {
        if (member is MultiSelectInstanceMember multi)
        {
            List<DesignTokenRow?> rows = multi.InstanceMembers.Select(GetRow).ToList();
            return rows.Count == 0 || rows.Any(item => item == null)
                ? null
                : rows[0]! with { Others = rows.Skip(1).Select(item => item!).ToList() };
        }
        if (member is CompositeInstanceMember composite)
        {
            if (composite.PreferredDisplayer != typeof(GumDisplayers.Color) || composite.ChannelMembers.Count == 0 ||
                composite.ChannelMembers[0] is not StateReferencingInstanceMember channel)
            {
                return null;
            }
            return CreateRow(composite.Name, new[] { "color" }, channel);
        }
        // A reference row sets only variables, so properties such as Name and BaseType take no tokens.
        if (member is not StateReferencingInstanceMember variable || variable.IsStateSelection || variable.GetRootVariableSave() == null)
        {
            return null;
        }
        Type? type = variable.PropertyType;
        type = type == null ? null : Nullable.GetUnderlyingType(type) ?? type;
        string name = variable.RootVariableName;
        IReadOnlyCollection<string> types = type != null && TypeNames.TryGetValue(type, out string? typeName)
            ? DesignTokenRow.TypesFor(typeName, name)
            : Array.Empty<string>();
        return types.Count == 0 ? null : CreateRow(name, types, variable);
    }

    private static readonly Dictionary<Type, string> TypeNames = new Dictionary<Type, string>
    {
        [typeof(float)] = "float",
        [typeof(double)] = "double",
        [typeof(int)] = "int",
        [typeof(decimal)] = "decimal",
        [typeof(string)] = "string",
        [typeof(bool)] = "bool",
    };

    private static DesignTokenRow? CreateRow(string leftSide, IReadOnlyCollection<string> types, StateReferencingInstanceMember variable)
    {
        ElementSave? element = variable.ElementSave;
        StateSave? state = variable.StateSave ?? element?.DefaultState;
        return element == null || state == null ? null : new DesignTokenRow(leftSide, types, element, variable.InstanceSave, state);
    }

    /// <inheritdoc/>
    public IReadOnlyList<DesignTokenInfo> GetAllTokens() => GetTokens(refresh: false);

    /// <inheritdoc/>
    public bool HasTokensFor(DesignTokenRow row) => GetTokens(refresh: false).Any(token => Fits(row, token));

    /// <inheritdoc/>
    public string? GetBinding(DesignTokenRow row)
    {
        List<string?> bindings = row.All.Select(item => FindBinding(item, out _)).Distinct().ToList();
        return bindings.Count == 1 ? bindings[0] : null;
    }

    /// <inheritdoc/>
    public DesignTokenInfo? GetBoundToken(DesignTokenRow row)
    {
        string? binding = GetBinding(row);
        if (binding == null)
        {
            return null;
        }
        DesignTokenInfo? token = GetTokens(refresh: false).FirstOrDefault(item => item.Reference == binding);
        if (token != null)
        {
            return token;
        }
        // A token its file no longer has: the pill still shows the name.
        int colon = binding.IndexOf(':');
        return new DesignTokenInfo(binding.Substring(1, colon - 1), binding.Substring(colon + 1, binding.Length - colon - 2), null);
    }

    /// <inheritdoc/>
    public bool IsAnyBound(DesignTokenRow row) => row.All.Any(item => FindBinding(item, out _) != null);

    /// <inheritdoc/>
    public IReadOnlyList<DesignTokenMenuItem> BuildMenu(DesignTokenRow row)
    {
        List<DesignTokenInfo> tokens = GetTokens(refresh: true).Where(token => Fits(row, token)).ToList();
        string? binding = GetBinding(row);
        List<DesignTokenMenuItem> items = new List<DesignTokenMenuItem>();

        // One flat list; a heading names each set (file and group) only when there is more than one set.
        List<IGrouping<string, DesignTokenInfo>> sets = tokens.GroupBy(SetOf).ToList();
        foreach (IGrouping<string, DesignTokenInfo> set in sets)
        {
            if (sets.Count > 1)
            {
                items.Add(new DesignTokenMenuItem(set.Key));
            }
            items.AddRange(set.Select(token => CreateTokenItem(row, token, LastSegment(token.Path), binding)));
        }

        List<(string Alias, string FullPath)> files = _cache?.Files ?? new List<(string, string)>();
        bool canSave = CanSaveAsToken(row);
        bool canSaveTextStyle = CanSaveTextStyleAsToken(row);
        DesignTokenInfo? bound = binding == null ? null : GetTokens(refresh: false).FirstOrDefault(token => token.Reference == binding);
        if ((files.Count > 0 || canSave || canSaveTextStyle) && items.Count > 0)
        {
            items.Add(DesignTokenMenuItem.Separator());
        }
        if (bound != null && _tokensTab != null)
        {
            items.Add(new DesignTokenMenuItem(ShowInTokensTabHeader, () => _tokensTab.ShowToken(bound)));
        }
        if (canSave)
        {
            items.Add(new DesignTokenMenuItem(SaveAsTokenHeader, () => SaveAsToken(row)));
        }
        if (canSaveTextStyle)
        {
            items.Add(new DesignTokenMenuItem(SaveTextStyleAsTokenHeader, () => SaveTextStyleAsToken(row)));
        }
        if (files.Count > 0)
        {
            foreach ((string _, string fullPath) in files)
            {
                items.Add(new DesignTokenMenuItem($"Open {Path.GetFileName(fullPath)} in Editor", () => _revealService.OpenFile(fullPath)));
            }
        }
        return items;
    }

    private DesignTokenMenuItem CreateTokenItem(DesignTokenRow row, DesignTokenInfo token, string header, string? binding) =>
        new DesignTokenMenuItem(header, () => Pick(row, token))
        {
            SwatchColor = token.Type == "color" ? token.Value : null,
            Value = token.Value,
            Description = token.Description,
            IsChecked = binding == token.Reference,
        };

    private static string LastSegment(string path) => path.Substring(path.LastIndexOf('.') + 1);

    // A menu set: the file and the groups above the token, such as "Brand · color" or "Brand · color.brand".
    private static string SetOf(DesignTokenInfo token)
    {
        int last = token.Path.LastIndexOf('.');
        return last < 0 ? token.Alias : token.Alias + " · " + token.Path.Substring(0, last);
    }

    /// <inheritdoc/>
    public void Pick(DesignTokenRow row, DesignTokenInfo token)
    {
        GumProjectSave? project = _projectState.GumProjectSave;
        if (project == null)
        {
            return;
        }
        // Released after the commit below, so the .gumx change and the binding are one undo step; several selected
        // instances are bound in one batch, as a typed multi-select edit is.
        using IDisposable undoScope = BeginEdit(row);
        if (!project.DesignTokenFiles.Any(file => file.Alias == token.Alias))
        {
            (string Alias, string FullPath)? discovered = _cache?.Files.FirstOrDefault(file => file.Alias == token.Alias);
            if (discovered?.FullPath == null)
            {
                return;
            }
            DesignTokenFileAdder.Add(project, new DesignTokenFileReference
            {
                Alias = token.Alias,
                Path = RelativeToProject(project, discovered.Value.FullPath),
            }, _fileCommands, _undoManager);
        }

        foreach (DesignTokenRow target in row.All)
        {
            Bind(target, token);
        }
    }

    private IDisposable BeginEdit(DesignTokenRow row) => row.Others.Count == 0
        ? _undoManager.RequestLock()
        : MultiSelectCommitLogic.BeginBatch(_undoManager, _pluginManager, _fileCommands, _variableReferenceLogic.Value);

    private void Bind(DesignTokenRow row, DesignTokenInfo token)
    {
        VariableListSave<string> list = GetOrAddList(row, out List<string> before);
        string leftSide = row.LeftSideFor(token);
        string line = leftSide + " = " + token.Reference;
        // A typography token sets Font too, so it replaces a Font line as well as a Typography one.
        int index = list.Value.FindIndex(existing => Assigns(existing, leftSide) || (leftSide != row.LeftSide && IsTokenLine(existing, row.LeftSide)));
        list.Value.RemoveAll(existing => Assigns(existing, leftSide) || (leftSide != row.LeftSide && IsTokenLine(existing, row.LeftSide)));
        if (index < 0 || index > list.Value.Count)
        {
            list.Value.Add(line);
        }
        else
        {
            list.Value.Insert(index, line);
        }
        _setVariableLogic.PropertyValueChanged("VariableReferences", before, row.Instance, row.State);
    }

    /// <inheritdoc/>
    public void Remove(DesignTokenRow row)
    {
        if (!IsAnyBound(row))
        {
            return;
        }
        using IDisposable undoScope = BeginEdit(row);
        foreach (DesignTokenRow target in row.All)
        {
            if (FindBinding(target, out int index) == null)
            {
                continue;
            }
            VariableListSave<string> list = GetOrAddList(target, out List<string> before);
            list.Value.RemoveAt(index);
            _setVariableLogic.PropertyValueChanged("VariableReferences", before, target.Instance, target.State);
        }
    }

    /// <inheritdoc/>
    public bool CanSaveAsToken(DesignTokenRow row)
    {
        GumProjectSave? project = _projectState.GumProjectSave;
        // A row already bound to a token has its value in a token file.
        return SaveTypeFor(row) != null && project != null && project.UsesDesignTokens && !string.IsNullOrEmpty(project.FullFileName)
            && !IsAnyBound(row) && !row.All.Any(IsFontIgnored);
    }

    // A Font row under Use Custom Font: the font comes from CustomFontFile and the Font value is ignored, so it is saved
    // as no token. A font file path in Font is the normal font and is saved like any value.
    private static bool IsFontIgnored(DesignTokenRow row) =>
        row.LeftSide == "Font" && row.State.GetValueRecursive(Owner(row) + "UseCustomFont") is true;

    /// <inheritdoc/>
    public void SaveAsToken(DesignTokenRow row)
    {
        string? type = SaveTypeFor(row);
        if (type != null && CanSaveAsToken(row))
        {
            Save(row, ReadValue(row, type));
        }
    }

    /// <inheritdoc/>
    public bool CanSaveTextStyleAsToken(DesignTokenRow row)
    {
        GumProjectSave? project = _projectState.GumProjectSave;
        return row.LeftSide == "Font" && row.Types.Contains("typography") && project != null && project.UsesDesignTokens
            && !string.IsNullOrEmpty(project.FullFileName) && !IsAnyBound(row) && !row.All.Any(HasTypographyTokenLine)
            && !row.All.Any(IsFontIgnored)
            && row.All.All(target => TypographyVariables.All(name => target.State.GetValueRecursive(Owner(target) + name) != null));
    }

    /// <inheritdoc/>
    public void SaveTextStyleAsToken(DesignTokenRow row)
    {
        if (CanSaveTextStyleAsToken(row))
        {
            Save(row, ReadTypography(row));
        }
    }

    // The variables a typography token sets, in the order of its $value members.
    private static readonly string[] TypographyVariables = { "Font", "FontSize", "IsBold", "LetterSpacing", "LineHeightMultiplier" };

    private static bool HasTypographyTokenLine(DesignTokenRow row) =>
        row.State.VariableLists.FirstOrDefault(item => item.Name == row.ListName) is VariableListSave<string> list
        && list.Value.Any(line => IsTokenLine(line, DesignTokenRow.Typography));

    // The row owner's text style as a DTCG typography $value: sizes as px dimensions, IsBold as weight 700 or 400.
    private static TokenValue ReadTypography(DesignTokenRow row)
    {
        string owner = Owner(row);
        double Number(string name) => Convert.ToDouble(row.State.GetValueRecursive(owner + name), System.Globalization.CultureInfo.InvariantCulture);
        object value = new Dictionary<string, object>
        {
            ["fontFamily"] = row.State.GetValueRecursive(owner + "Font") as string ?? string.Empty,
            ["fontSize"] = new { value = Number("FontSize"), unit = "px" },
            ["fontWeight"] = row.State.GetValueRecursive(owner + "IsBold") is true ? 700 : 400,
            ["letterSpacing"] = new { value = Number("LetterSpacing"), unit = "px" },
            ["lineHeight"] = Number("LineHeightMultiplier"),
        };
        return new TokenValue("typography", System.Text.Json.JsonSerializer.Serialize(value), null);
    }

    // Adds value as a token in its type's group of the project's first token file (creating and listing
    // Design.tokens.json when there is none) and binds the row to it, as one undo step.
    private void Save(DesignTokenRow row, TokenValue value)
    {
        GumProjectSave? project = _projectState.GumProjectSave;
        if (project == null)
        {
            return;
        }
        string type = value.Type;
        DesignTokenFileReference? listed = project.DesignTokenFiles.FirstOrDefault();
        DesignTokenFileReference file = listed ?? new DesignTokenFileReference { Alias = "Design", Path = "Design.tokens.json" };
        string fullPath = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(project.FullFileName)!, file.Path));
        byte[]? before = File.Exists(fullPath) ? File.ReadAllBytes(fullPath) : null;

        // A token goes in its type's top-level group, so the prompt asks for the name inside it.
        string group = TypeGroups[type] + ".";
        string message = $"Name of the token in the {TypeGroups[type]} group of {Path.GetFileName(fullPath)}.";
        string? name = _dialogService.GetUserString(message, "Save as Token",
            new GetUserStringOptions
            {
                InitialValue = string.Empty,
                Validator = candidate => TryAddToken(before, group + candidate, value, out _, out string? refusal) ? null : refusal,
            });
        if (name == null || !TryAddToken(before, group + name, value, out byte[]? after, out _))
        {
            return;
        }
        name = group + name;

        // The file write, the .gumx entry and the binding are one undo step: the binding records the element step the
        // project changes attach to.
        using IDisposable undoScope = BeginEdit(row);
        WriteTokenFile(fullPath, after);
        _undoManager.RecordProjectChange(() => ReplaceTokenFile(fullPath, after, before), () => ReplaceTokenFile(fullPath, before, after));
        DesignTokenResolution.Invalidate();
        if (listed == null)
        {
            DesignTokenFileAdder.Add(project, file, _fileCommands, _undoManager);
        }
        DesignTokenInfo token = new DesignTokenInfo(file.Alias, name, type);
        foreach (DesignTokenRow target in row.All)
        {
            Bind(target, token);
        }
    }

    // The type a saved token gets, chosen from the types the row takes (DesignTokenRow.TypesFor, or color for a color
    // row): every numeric row a plain number whatever its unit, Font a string, IsBold a boolean.
    private static string? SaveTypeFor(DesignTokenRow row)
    {
        IReadOnlyCollection<string> types = row.Types;
        if (types.Contains("color")) return "color";
        if (types.Contains("number")) return "number";
        if (types.Contains("string")) return "string";
        if (types.Contains("boolean")) return "boolean";
        return null;
    }

    private static string Owner(DesignTokenRow row) => row.Instance == null ? string.Empty : row.Instance.Name + ".";

    // The top-level group a saved token of each type goes in, created with that $type.
    private static readonly Dictionary<string, string> TypeGroups = new Dictionary<string, string>
    {
        ["color"] = "colors",
        ["number"] = "numbers",
        ["string"] = "strings",
        ["boolean"] = "booleans",
        ["typography"] = "typography",
    };

    // Whether the group's $type is already this text: SetType on a copy changes no text then (AmberIndex counts only
    // edits that change the text in Version).
    private static bool HasType(TokenDocument document, string group, string type)
    {
        TokenDocument copy = TokenDocument.Load(document.ToUtf8Bytes());
        int version = copy.Version;
        return copy.SetType(group, type).Applied && copy.Version == version;
    }

    // A token's $type, the $value AddToken writes, and the typed SetValue that replaces it with the row's value. AmberIndex
    // has no typed SetValue for string and boolean, so those go in AddToken's value, serialized by System.Text.Json.
    private sealed record TokenValue(string Type, string AddJson, Func<TokenDocument, string, TokenEditResult>? SetValue);

    private static TokenValue ReadValue(DesignTokenRow row, string type)
    {
        if (type == "color")
        {
            TokenColor color = ReadColor(row);
            return new TokenValue(type, """{"colorSpace":"srgb","components":[0,0,0]}""",
                (document, path) => document.SetValue(path, color, TokenColorForm.Hex));
        }
        object? value = row.State.GetValueRecursive(Owner(row) + row.LeftSide);
        return type switch
        {
            "number" => new TokenValue(type, "0", (document, path) =>
                document.SetValue(path, value is IConvertible && value is not string ? Convert.ToDouble(value, System.Globalization.CultureInfo.InvariantCulture) : 0)),
            "string" => new TokenValue(type, System.Text.Json.JsonSerializer.Serialize(value as string ?? string.Empty), null),
            _ => new TokenValue(type, System.Text.Json.JsonSerializer.Serialize(value is true), null),
        };
    }

    private static bool TryAddToken(byte[]? before, string path, TokenValue value, out byte[]? after, out string? refusal)
    {
        after = null;
        TokenDocument document = before == null ? TokenDocument.Create() : TokenDocument.Load(before);
        // A new type group carries the $type, so its tokens have none. An existing group keeps its own $type (other tokens
        // may depend on it); when that is missing or another type, the token says its type itself.
        string group = TypeGroups[value.Type];
        string? tokenType = null;
        if (document.AddGroup(group).Applied)
        {
            document.SetType(group, value.Type);
        }
        else if (!HasType(document, group, value.Type))
        {
            tokenType = value.Type;
        }
        TokenEditResult result = document.AddToken(path, tokenType, value.AddJson, null);
        if (result.Applied && value.SetValue != null)
        {
            result = value.SetValue(document, path);
        }
        refusal = result.Error?.Message;
        if (!result.Applied)
        {
            return false;
        }
        after = document.ToUtf8Bytes();
        return true;
    }

    // The row's color as the token's value: Red, Green, Blue and Alpha (FillRed... for FillColor), each byte / 255.
    private static TokenColor ReadColor(DesignTokenRow row)
    {
        int colorIndex = row.LeftSide.IndexOf("Color", StringComparison.Ordinal);
        string prefix = colorIndex < 0 ? string.Empty : row.LeftSide.Substring(0, colorIndex);
        string suffix = colorIndex < 0 ? string.Empty : row.LeftSide.Substring(colorIndex + "Color".Length);
        string owner = Owner(row);
        byte Channel(string channel)
        {
            object? value = row.State.GetValueRecursive(owner + prefix + channel + suffix);
            return value == null ? (byte)255 : (byte)Math.Clamp(Convert.ToInt32(value, System.Globalization.CultureInfo.InvariantCulture), 0, 255);
        }
        byte red = Channel("Red");
        byte green = Channel("Green");
        byte blue = Channel("Blue");
        byte alpha = Channel("Alpha");
        return new TokenColor(TokenColorSpace.Srgb, red / 255.0, green / 255.0, blue / 255.0, alpha / 255.0, $"#{red:x2}{green:x2}{blue:x2}");
    }

    private void WriteTokenFile(string fullPath, byte[]? bytes)
    {
        FilePath filePath = new FilePath(fullPath);
        _fileWatchIgnoreList.IgnoreNextChangeUntil(filePath);
        if (bytes == null)
        {
            File.Delete(fullPath);
            return;
        }
        File.WriteAllBytes(fullPath, bytes);
        _fileWatchIgnoreList.RecordWrittenContent(filePath, bytes);
    }

    // Undo and redo of a token file write: only while the file still holds what this action left (null: no file), so an
    // edit made outside Gum since is kept.
    private void ReplaceTokenFile(string fullPath, byte[]? expected, byte[]? replacement)
    {
        byte[]? current = File.Exists(fullPath) ? File.ReadAllBytes(fullPath) : null;
        bool unchanged = current == null ? expected == null : expected != null && current.AsSpan().SequenceEqual(expected);
        if (!unchanged)
        {
            _outputManager.AddOutput($"Kept {Path.GetFileName(fullPath)}: it changed outside Gum since the token was saved.");
            return;
        }
        WriteTokenFile(fullPath, replacement);
        DesignTokenResolution.Invalidate();
    }

    private static VariableListSave<string> GetOrAddList(DesignTokenRow row, out List<string> before)
    {
        VariableListSave<string>? list = row.State.VariableLists.FirstOrDefault(item => item.Name == row.ListName) as VariableListSave<string>;
        if (list == null)
        {
            list = new VariableListSave<string> { Name = row.ListName, Type = "string" };
            row.State.VariableLists.Add(list);
        }
        before = new List<string>(list.Value);
        return list;
    }

    private static string? FindBinding(DesignTokenRow row, out int index)
    {
        index = -1;
        if (row.State.VariableLists.FirstOrDefault(item => item.Name == row.ListName) is not VariableListSave<string> list)
        {
            return null;
        }
        // The row that sets the variable: one naming it wins over a composite (Color =, Typography =) that also sets it,
        // as when the references apply.
        index = list.Value.FindIndex(line => IsTokenLine(line, row.LeftSide));
        if (index < 0)
        {
            ElementSave? channelOwner = row.Instance == null ? row.Element : ObjectFinder.Self.GetElementSave(row.Instance);
            HashSet<string> written = ChannelNames(row, channelOwner);
            index = list.Value.FindIndex(line => !line.TrimStart().StartsWith("//") && line.IndexOf('=') > 0
                && DesignTokenReferences.IsSingleToken(line.Substring(line.IndexOf('=') + 1))
                && ElementSaveExtensions.ExpandCompositeReferenceLine(line, channelOwner, list.Value)
                    .Any(expanded => expanded.IndexOf('=') > 0 && written.Contains(expanded.Substring(0, expanded.IndexOf('=')).Trim())));
        }
        return index < 0 ? null : list.Value[index].Substring(list.Value[index].IndexOf('=') + 1).Trim();
    }

    // The variables a row stands for: Red, Green and Blue for a Color row (FillRed... for FillColor), else its own name.
    private static HashSet<string> ChannelNames(DesignTokenRow row, ElementSave? channelOwner)
    {
        HashSet<string> names = new HashSet<string>(StringComparer.Ordinal) { row.LeftSide };
        int colorIndex = row.LeftSide.IndexOf("Color", StringComparison.Ordinal);
        if (colorIndex >= 0)
        {
            string prefix = row.LeftSide.Substring(0, colorIndex);
            string suffix = row.LeftSide.Substring(colorIndex + "Color".Length);
            foreach (string channel in new[] { "Red", "Green", "Blue" })
            {
                names.Add(prefix + channel + suffix);
            }
        }
        return names;
    }

    private static bool Assigns(string line, string leftSide)
    {
        if (line.TrimStart().StartsWith("//"))
        {
            return false;
        }
        int equals = line.IndexOf('=');
        return equals > 0 && line.Substring(0, equals).Trim() == leftSide;
    }

    private static bool IsTokenLine(string line, string leftSide) =>
        Assigns(line, leftSide) && DesignTokenReferences.IsSingleToken(line.Substring(line.IndexOf('=') + 1));

    private static bool Fits(DesignTokenRow row, DesignTokenInfo token) => token.Type != null && row.Types.Contains(token.Type);

    // The listed files plus every *.tokens.json in the project folder. Read again when a menu opens, when a token file
    // changes on disk (the file watcher calls DesignTokenResolution.Invalidate) and when the .gumx list changes.
    private List<DesignTokenInfo> GetTokens(bool refresh)
    {
        GumProjectSave? project = _projectState.GumProjectSave;
        if (project == null || !project.UsesDesignTokens || string.IsNullOrEmpty(project.FullFileName))
        {
            return new List<DesignTokenInfo>();
        }
        string listed = string.Join("|", project.DesignTokenFiles.Select(file => file.Alias + "=" + file.Path));
        int generation = DesignTokenResolution.Generation;
        if (!refresh && _cache != null && ReferenceEquals(_cache.Project, project) && _cache.Listed == listed && _cache.Generation == generation)
        {
            return _cache.Tokens;
        }

        string directory = Path.GetDirectoryName(project.FullFileName)!;
        List<DesignTokenFileReference> files = project.DesignTokenFiles.Concat(DesignTokenFileDiscovery.FindUnlistedFiles(project)).ToList();

        _cache = new CachedTokens(project, listed, generation,
            DesignTokenResolution.GetTokens(project, files).ToList(),
            files.Select(file => (file.Alias, Path.GetFullPath(Path.Combine(directory, file.Path)))).ToList());
        return _cache.Tokens;
    }

    private static string RelativeToProject(GumProjectSave project, string fullPath) =>
        Path.GetRelativePath(Path.GetDirectoryName(project.FullFileName)!, fullPath).Replace('\\', '/');

    private sealed record CachedTokens(GumProjectSave Project, string Listed, int Generation, List<DesignTokenInfo> Tokens, List<(string Alias, string FullPath)> Files);
}
