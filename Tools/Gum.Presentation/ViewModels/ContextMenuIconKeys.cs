namespace Gum.ViewModels;

/// <summary>
/// Well-known icon keys for menu items (<see cref="ContextMenuItemViewModel.IconKey"/> and
/// <see cref="Gum.Menus.MenuItemModel.IconKey"/>), shared between the headless code that sets them and
/// each head's renderer. Apart from <see cref="State"/> and <see cref="Category"/>, each value is a
/// GumIcon geometry key: the name of an SVG in <c>Gum/Content/Svg</c>, converted from the Lucide icon
/// of the same name in <c>Gum/Content/Svg/Lucide</c>. A plugin may pass any other GumIcon key the same way.
/// </summary>
public static class ContextMenuIconKeys
{
    public const string State = nameof(State);
    public const string Category = nameof(Category);

    // Clipboard and editing
    public const string Copy = "Copy";
    public const string CopyAll = "ClipboardList";
    public const string CopyPath = "ClipboardCopy";
    public const string Cut = "Scissors";
    public const string Paste = "ClipboardPaste";
    public const string Delete = "Trash2";
    public const string Remove = "CircleMinus";
    public const string Rename = "Pencil";
    public const string Duplicate = "CopyPlus";
    public const string Add = "Plus";
    public const string Undo = "Undo2";
    public const string Redo = "Redo2";
    public const string ResetToDefault = "RotateCcw";
    public const string SortAlphabetically = "ArrowDownAZ";

    // Files and projects
    public const string NewProject = "FilePlus";
    public const string OpenProject = "FolderOpen";
    public const string RecentFiles = "History";
    public const string RecentFile = "File";
    public const string CloseProject = "FolderX";
    public const string Save = "Save";
    public const string SaveAll = "SaveAll";
    public const string Export = "FileOutput";
    public const string ExportImage = "FileImage";
    public const string Import = "Import";
    public const string ImportCode = "FileCode";
    public const string ImportFile = "FileInput";
    public const string ConvertToJson = "FileBraces";
    public const string ShowInFolder = "FolderSearch";
    public const string AddFolder = "FolderPlus";
    public const string SettingsFolder = "FolderCog";
    public const string FindReferences = "FileSearch";
    public const string FindOrphans = "FileQuestionMark";
    public const string MigrateFiles = "FileSymlink";
    public const string RestoreMigration = "UndoDot";

    // Project content
    public const string Screen = "Monitor";
    public const string Component = "Component";
    public const string Instance = "Box";
    public const string Behavior = "Puzzle";
    public const string FormsComponents = "AppWindow";
    public const string StandardElements = "Shapes";
    public const string GoToDefinition = "SquareArrowOutUpRight";
    public const string References = "Link";
    public const string Lock = "Lock";
    public const string Unlock = "LockOpen";
    public const string AddParent = "LayersPlus";
    public const string MoveToBase = "Layers";
    public const string Favorite = "Star";
    public const string Unfavorite = "StarOff";

    // Draw order and position in lists
    public const string BringToFront = "BringToFront";
    public const string SendToBack = "SendToBack";
    public const string MoveUp = "ArrowUp";
    public const string MoveDown = "ArrowDown";
    public const string MoveInFrontOf = "ArrowUpDown";
    public const string MoveToGroup = "FolderInput";

    // States, animations, variables and tokens
    public const string Color = "Palette";
    public const string Animations = "Film";
    public const string Loop = "Repeat";
    public const string PlayOnce = "Repeat1";
    public const string FrameTimes = "MoveHorizontal";
    public const string NamedEvent = "Flag";
    public const string Expose = "ArrowUpFromLine";
    public const string Unexpose = "ArrowDownToLine";
    public const string Show = "Eye";
    public const string Hide = "EyeOff";
    public const string SaveAsToken = "BookmarkPlus";
    public const string SetAlias = "Link";
    public const string RemoveAlias = "Link2Off";
    public const string ShowUsages = "Search";
    public const string NumberToken = "Hash";
    public const string BooleanToken = "ToggleLeft";

    // Fonts
    public const string ClearCache = "Eraser";
    public const string Regenerate = "RefreshCw";
    public const string ForceRegenerate = "RefreshCcw";
    public const string Fonts = "Type";

    // View and app
    public const string ZoomIn = "ZoomIn";
    public const string ZoomOut = "ZoomOut";
    public const string ActualSize = "Maximize";
    public const string FocusSelection = "ScanSearch";
    public const string Panels = "PanelLeft";
    public const string Settings = "Settings";
    public const string EditDefaults = "Settings2";
    public const string About = "Info";
    public const string Licenses = "ScrollText";
    public const string Documentation = "BookOpen";
    public const string Diagnostics = "Bug";
}
