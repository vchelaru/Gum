using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Serialization.Json;
using System;
using System.Collections.Generic;
#if NET5_0_OR_GREATER
using System.Diagnostics.CodeAnalysis;
#endif
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Serialization;
using ToolsUtilities;

#if !FRB
using Gum.StateAnimation.SaveClasses;
#endif

namespace Gum.DataTypes;

#region Enums

public enum LinkLoadingPreference
{
    PreferLinked,
    RequireLinked
}

#endregion

#region LoadGumResult class
/// <summary>
/// Carries diagnostics from a GumProjectSave load. Includes both load-level
/// failures (ErrorMessage, MissingFiles) and content-level non-fatal warnings
/// (Warnings) such as cross-file string ID collisions during localization load.
/// </summary>
public class GumLoadResult
{
    /// <summary>
    /// Error message about why the load may have failed. This does not include errors about missing files - for missing files see the MissingFiles list.
    /// </summary>
    /// <remarks>
    /// Errors include situations like a malformed XML file - errors which tools like Gum cannot recover from. Missing files, while resulting
    /// in an incomplete load, do not put the project in an unusable state, so we do not consider them errors.
    /// </remarks>
    public string? ErrorMessage
    {
        get;
        set;
    }

    public List<string> MissingFiles
    {
        get;
        private set;
    }

    /// <summary>
    /// Non-fatal warnings produced during load. For example, when multiple
    /// localization files are loaded and two files define the same string ID,
    /// a collision warning is appended here. Also used to report misconfiguration
    /// (such as mixed CSV/RESX entries) where the load was skipped but the
    /// project itself is still usable.
    /// </summary>
    public List<string> Warnings { get; set; } = new List<string>();

    public GumLoadResult()
    {
        MissingFiles = new List<string>();
    }
}
#endregion

#region Custom Guide class

public class CustomCanvasSize
{
    public int? Width { get; set; }
    public int? Height { get; set; }

    public string FriendlyName { get; set; } = string.Empty;
}

/// <summary>
/// The character ranges baked for one font family, or for every family without an entry of its own
/// when <see cref="FontFamily"/> is null or empty. See <see cref="GumProjectSave.FontRangeEntries"/>.
/// </summary>
public class FontRangeEntry
{
    /// <summary>
    /// The font this entry applies to, written the way a Text names it: a system family name
    /// (<c>Arial</c>) or the font file's project-relative path (<c>Fonts/Icons.ttf</c>). The two never
    /// share an entry, and a file is identified by its whole path, not its file name. Null or empty is
    /// the project-wide default.
    /// </summary>
    public string? FontFamily { get; set; }

    /// <summary>Comma-separated codepoints or "start-end" pairs, e.g. "32-126,160-255".</summary>
    public string Ranges { get; set; } = string.Empty;
}

#endregion

/// <summary>
/// Represents the data stored in a .gumx file. GumProjectSave
/// instances can be XML Serialized to a .gumx file.
/// </summary>
/// <remarks>
/// GumProjectSaves contain references to screens, components, standard elements, and behaviors.
/// </remarks>
public class GumProjectSave
{
    public enum GumxVersions
    {
        /// <summary>
        /// The initial version of the .gumx format.
        /// </summary>
        InitialVersion = 1,

        /// <summary>
        /// Element references (screen, component, standard element, behavior) store their Name as an XML
        /// attribute instead of a child element, producing a more compact file format.
        /// </summary>
        AttributeVersion = 2,

        /// <summary>
        /// Reserves a version slot for the expanded Circle/Rectangle variable surface
        /// (gradient, dropshadow, stroke-and-fill, antialiasing, etc.) introduced in
        /// the #2925/#2927 follow-up PRs, and the #2947 switch of Circle from a one-off
        /// Radius variable to the standard Width/Height (with units). Files saved at this
        /// version use the same XML format as <see cref="AttributeVersion"/>; the bump exists
        /// so tool builds without the new variable definitions refuse to load the file rather
        /// than silently dropping the new variables (or mis-showing a stale Radius) on the next save.
        /// </summary>
        ShapeVariableExpansion = 3,

        /// <summary>
        /// Reserves a version slot for the Text standard element's <c>LocalizeText</c> variable
        /// (#4133/#4134). Files saved at this version use the same XML format as
        /// <see cref="ShapeVariableExpansion"/>; the bump exists purely so the back-fill gate
        /// (<see cref="Gum.DataTypes.Variables.VariableSave.MinimumGumxVersion"/>) can tell a
        /// pre-LocalizeText v3 project apart from one saved after LocalizeText existed, and skip
        /// injecting it into the older one. Without this, opening a pre-#4134 v3 project would
        /// silently back-fill LocalizeText and break its FRB1-generated runtime (issue #4222,
        /// same failure mode as FRB #1881).
        /// </summary>
        LocalizeTextExpansion = 4,

        /// <summary>
        /// Reserves a version slot for the Sprite and NineSlice standard elements' <c>ColorOperation</c>
        /// variable (#4880). Files saved at this version use the same XML format as
        /// <see cref="LocalizeTextExpansion"/>; the bump exists purely so the back-fill gate
        /// (<see cref="Gum.DataTypes.Variables.VariableSave.MinimumGumxVersion"/>) can tell a
        /// pre-ColorOperation project apart from a newer one and skip injecting the variable into
        /// the older one, whose pinned runtime (notably FRB1's generated one) lacks the property.
        /// </summary>
        ColorOperationExpansion = 5,

        /// <summary>
        /// A font file's cache name includes a hash of the path it was referenced by (#6007), so two
        /// font files with the same name in different folders get separate atlases. Files saved at
        /// this version use the same XML format as <see cref="ColorOperationExpansion"/>; the bump
        /// exists because the cache name is how the runtime finds an already-baked .fnt, and a project
        /// at an older version ships .fnt files under the legacy name (no hash), which must keep being
        /// the name looked up. See <see cref="GumProjectSave.UsesPathHashedFontCacheNames"/>.
        /// </summary>
        FontCachePathHash = 6,

        /// <summary>
        /// Reserves a version slot for the Container standard element's <c>ShaderParameters</c>
        /// variable (#6988). Files saved at this version use the same XML format as
        /// <see cref="FontCachePathHash"/>; the bump exists purely so the back-fill gate
        /// (<see cref="Gum.DataTypes.Variables.VariableSave.MinimumGumxVersion"/>) can tell an older
        /// project apart from a newer one and skip injecting the variable into the older one, whose
        /// pinned runtime lacks the property. The NineSlice <c>CustomBorderScaleLeft/Top/Right/Bottom</c>
        /// variables (#6983) share this slot.
        /// </summary>
        ShaderParametersExpansion = 7,

        /// <summary>
        /// Reserves a version slot for the <c>RaiseChildrenEventsOutsideOfBounds</c> variable on the
        /// standard elements that have children events (#7412). Version 7 had already shipped in the
        /// November 2026 release without it, so it needs its own slot. Files saved at this version use
        /// the same XML format as <see cref="ShaderParametersExpansion"/>; the bump exists purely so
        /// the back-fill gate (<see cref="Gum.DataTypes.Variables.VariableSave.MinimumGumxVersion"/>)
        /// can tell a project saved by the November release apart from a newer one and skip injecting
        /// the variable into the older one, whose pinned runtime lacks the property.
        /// </summary>
        RaiseChildrenEventsExpansion = 8,

        /// <summary>
        /// Text recognizes the built-in BBCode effect tags (<c>[Wave]</c>, <c>[Shake]</c>, <c>[Tornado]</c>,
        /// <c>[Fade]</c>, <c>[Rainbow]</c>, <c>[Pulse]</c>, #8310). Files saved at this version use the same XML
        /// format as <see cref="RaiseChildrenEventsExpansion"/>; the bump exists because those tags were literal
        /// text before, so text in an older project that happens to contain them keeps drawing them as written.
        /// See <see cref="GumProjectSave.SupportsBbCodeTextEffects"/>. The NineSlice
        /// <c>CustomFrameTextureCoordinateLeft/Top/Right/Bottom</c> variables (#8354) and the
        /// <c>IgnoredByParentLayout</c> variable on every standard element (#8410) share this slot.
        /// </summary>
        BbCodeTextEffects = 9,

        /// <summary>
        /// Reserves a version slot for the Polygon standard element's fill variables (<c>IsFilled</c>,
        /// <c>FillRed/Green/Blue/Alpha</c>, #8605). Version 9 had already shipped in the December 2026 release
        /// without them. Files saved at this version use the same XML format as <see cref="BbCodeTextEffects"/>;
        /// the bump exists purely so the back-fill gate
        /// (<see cref="Gum.DataTypes.Variables.VariableSave.MinimumGumxVersion"/>) can skip injecting the
        /// variables into an older project, whose pinned runtime lacks the properties. The Text standard element's
        /// <c>LetterSpacing</c> variable (#8587) shares this slot.
        /// </summary>
        PolygonFillExpansion = 10,

        /// <summary>
        /// Each element lists the animation files it owns in <see cref="ElementSave.AnimationFiles"/> (#7981), and the
        /// runtime loader follows that list instead of searching. Projects below this version have no list, so they
        /// keep finding animation files by the <c>{ElementName}Animations.ganx</c> naming convention.
        /// See <see cref="GumProjectSave.UsesExplicitAnimationFileReferences"/>. The Container standard element's
        /// <c>ReversesChildren</c> variable shares this slot.
        /// </summary>
        ExplicitAnimationFileReferences = 11,

        /// <summary>
        /// A <c>VariableReferences</c> row may read a design token from a DTCG token file (<c>Color = {Brand:color.primary}</c>,
        /// #8975). The tool resolves the token and bakes its value into the save; the runtime skips the row and keeps that value
        /// (<c>DesignTokenReferences.IsTokenReference</c>). Files saved at this version use the same XML
        /// format as <see cref="ExplicitAnimationFileReferences"/>; the bump exists so a tool that does not know tokens refuses
        /// the file instead of reporting each token row as a broken reference and dropping its value on the next apply.
        /// </summary>
        DesignTokens = 12,
    }

    /// <summary>
    /// The highest <see cref="GumxVersions"/> value that this version of the Gum tool supports.
    /// When a new <see cref="GumxVersions"/> value is added, update this constant to match.
    /// </summary>
    /// <remarks>
    /// The <see cref="GumProjectSave"/> constructor still defaults to
    /// <see cref="GumxVersions.AttributeVersion"/>, NOT this value. That ctor default is the
    /// fallback for deserialized files that lack a Version element — a legacy file must read
    /// back as the older version so the variable-grid gate keeps hiding newer-only variables.
    /// Brand-new projects are a different case: they seed the latest variable surface up front,
    /// so the new-project factories (ProjectManager.CreateNewProject and ProjectCreator.Create)
    /// explicitly stamp this version. Marking them at the native version is honest — the project
    /// genuinely uses those features — and lets the gate show those variables immediately.
    /// </remarks>
    public const int NativeVersion = (int)GumxVersions.DesignTokens;

    #region Fields

    /// <summary>
    /// Whether a font file's cache name carries a hash of its path (#6007). Projects below
    /// <see cref="GumxVersions.FontCachePathHash"/> keep the legacy name, because that is the name
    /// their already-baked .fnt files were shipped under.
    /// </summary>
    public bool UsesPathHashedFontCacheNames => Version >= (int)GumxVersions.FontCachePathHash;

    /// <summary>
    /// Whether elements reference their animation files through <see cref="ElementSave.AnimationFiles"/> (#7981).
    /// Projects below <see cref="GumxVersions.ExplicitAnimationFileReferences"/> find them by naming convention.
    /// </summary>
    public bool UsesExplicitAnimationFileReferences => Version >= (int)GumxVersions.ExplicitAnimationFileReferences;

    /// <summary>
    /// Whether the tool resolves design tokens in <c>VariableReferences</c> rows (#8975). Projects below
    /// <see cref="GumxVersions.DesignTokens"/> leave token rows alone, as a game does.
    /// </summary>
    public bool UsesDesignTokens => Version >= (int)GumxVersions.DesignTokens;

    /// <summary>
    /// Whether Text recognizes the built-in BBCode effect tags such as <c>[Wave]</c> (#8310). Projects below
    /// <see cref="GumxVersions.BbCodeTextEffects"/> keep drawing those tags as literal text.
    /// </summary>
    internal bool SupportsBbCodeTextEffects => Version >= (int)GumxVersions.BbCodeTextEffects;

    public const string ScreenExtension = "gusx";
    public const string ComponentExtension = "gucx";
    public const string StandardExtension = "gutx";
    public const string ProjectExtension = "gumx";

    /// <summary>
    /// JSON counterpart of <see cref="ScreenExtension"/>. AOT-safe alternative to the XML
    /// <c>.gusx</c> format — see <see cref="GumJsonFileSerializer"/>.
    /// </summary>
    public const string ScreenJsonExtension = "gusj";
    /// <summary>JSON counterpart of <see cref="ComponentExtension"/>. See <see cref="ScreenJsonExtension"/>.</summary>
    public const string ComponentJsonExtension = "gucj";
    /// <summary>JSON counterpart of <see cref="StandardExtension"/>. See <see cref="ScreenJsonExtension"/>.</summary>
    public const string StandardJsonExtension = "gutj";
    /// <summary>JSON counterpart of <see cref="ProjectExtension"/>. See <see cref="ScreenJsonExtension"/>.</summary>
    public const string ProjectJsonExtension = "gumj";


    public List<CustomPropertySave> CustomProperties = new List<CustomPropertySave>();

    #endregion

    #region Properties

    private const string DefaultFontRanges = "32-126,160-255";

    /// <summary>
    /// The character ranges for every font family without its own entry in
    /// <see cref="FontRangeEntries"/>.
    /// </summary>
    /// <remarks>
    /// Legacy shim over the global (null-family) entry of <see cref="FontRangeEntries"/>. It is still
    /// written on every save so older Gum versions, which only know this element, keep reading the
    /// project-wide range. Declared before <see cref="FontRangeEntriesArray"/> so a file with both
    /// elements applies the list last.
    /// </remarks>
    [XmlElement("FontRanges")]
    public string FontRanges
    {
        get => GetFontRanges(fontFamily: null) ?? DefaultFontRanges;
        set
        {
            FontRangeEntry? global = FontRangeEntries.FirstOrDefault(entry => IsGlobalFontRangeEntry(entry));
            if (global == null)
            {
                FontRangeEntries.Add(new FontRangeEntry { Ranges = value });
            }
            else
            {
                global.Ranges = value;
            }
        }
    }

    /// <summary>
    /// Character ranges per font family. An entry with a null or empty <see cref="FontRangeEntry.FontFamily"/>
    /// is the project-wide default. At most one entry per font is meaningful (the first wins), and
    /// duplicates are dropped on save. System family names match ignoring case; font file paths match
    /// exactly apart from slash direction.
    /// </summary>
    [XmlIgnore]
    public List<FontRangeEntry> FontRangeEntries { get; set; } = new List<FontRangeEntry>
    {
        new FontRangeEntry { Ranges = DefaultFontRanges }
    };

    /// <summary>
    /// Backing array used by XmlSerializer so that deserialization REPLACES
    /// <see cref="FontRangeEntries"/> instead of appending to it after the legacy
    /// <c>&lt;FontRanges&gt;</c> element has already set the global entry. Duplicate families are
    /// dropped here, which is what makes a save reject ambiguous entries.
    /// </summary>
    [XmlArray("FontRangeEntries")]
    [XmlArrayItem("FontRangeEntry")]
    public FontRangeEntry[] FontRangeEntriesArray
    {
        get => DeduplicateFontRangeEntries(FontRangeEntries);
        set
        {
            List<FontRangeEntry> entries = value == null
                ? new List<FontRangeEntry>()
                : DeduplicateFontRangeEntries(value).ToList();

            // A list with only family entries (a hand edit, or an older file that has just
            // <FontRanges>) must not discard the project-wide range the legacy element already set.
            FontRangeEntry? legacyGlobal = FontRangeEntries.FirstOrDefault(entry => IsGlobalFontRangeEntry(entry));
            if (legacyGlobal != null && !entries.Any(entry => IsGlobalFontRangeEntry(entry)))
            {
                entries.Insert(0, legacyGlobal);
            }

            FontRangeEntries = entries;
        }
    }

    /// <summary>
    /// Only written once a family has its own entry. A project with just the global range stays in
    /// the legacy single-element shape, which already carries everything.
    /// </summary>
    public bool ShouldSerializeFontRangeEntriesArray() =>
        FontRangeEntries.Any(entry => !IsGlobalFontRangeEntry(entry));

    /// <summary>
    /// The ranges to bake for <paramref name="fontFamily"/> (a system family name or a font file's
    /// project-relative path, as a Text names it): its own entry, else the global entry. Null when
    /// neither exists, in which case callers fall back to the default ranges.
    /// </summary>
    public string? GetFontRanges(string? fontFamily) => GetFontRanges(fontFamily, out _);

    /// <summary>
    /// Same lookup as <see cref="GetFontRanges(string?)"/>, also reporting whether the result is the
    /// font's own entry (<paramref name="isFontSpecific"/> true) or the global one. A font's own
    /// entry is newer than any font file baked before it existed, which is what lets a font file
    /// with no recorded ranges be told apart from one baked with the global range.
    /// </summary>
    public string? GetFontRanges(string? fontFamily, out bool isFontSpecific)
    {
        FontRangeEntry? fontEntry = FindFontSpecificRangeEntry(fontFamily);
        if (fontEntry != null)
        {
            isFontSpecific = true;
            return fontEntry.Ranges;
        }

        isFontSpecific = false;
        return FontRangeEntries.FirstOrDefault(entry => IsGlobalFontRangeEntry(entry))?.Ranges;
    }

    /// <summary>
    /// The non-global entry that applies to <paramref name="fontFamily"/> (a system family name or a
    /// font file's project-relative path, as a Text names it), or null when the font has no entry of
    /// its own. The same match <see cref="GetFontRanges(string?, out bool)"/> uses, exposed so a check
    /// can tell which entries a project's fonts actually reach.
    /// </summary>
    public FontRangeEntry? FindFontSpecificRangeEntry(string? fontFamily)
    {
        if (string.IsNullOrWhiteSpace(fontFamily))
        {
            return null;
        }

        string key = NormalizeFontRangeKey(fontFamily!);
        foreach (FontRangeEntry entry in FontRangeEntries)
        {
            if (!IsGlobalFontRangeEntry(entry) && string.Equals(NormalizeFontRangeKey(entry.FontFamily!), key, StringComparison.Ordinal))
            {
                return entry;
            }
        }

        return null;
    }

    // Canonical form for comparing entries with an ordinal comparison. Slash direction never matters.
    // A font file is a path, which is case-sensitive on Linux and macOS, so it keeps its case; a system
    // family name is matched ignoring case. A ".ttf" suffix is what makes a name a file here, the same
    // test as BmfcSave.IsFontFilePath (RenderingLibrary, which this assembly can't reference).
    private static string NormalizeFontRangeKey(string fontFamily)
    {
        string key = fontFamily.Trim().Replace('\\', '/');
        return key.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase) ? key : key.ToLowerInvariant();
    }

    private static bool IsGlobalFontRangeEntry(FontRangeEntry entry) => string.IsNullOrWhiteSpace(entry.FontFamily);

    private static FontRangeEntry[] DeduplicateFontRangeEntries(IEnumerable<FontRangeEntry> entries)
    {
        HashSet<string> seenFamilies = new HashSet<string>(StringComparer.Ordinal);
        List<FontRangeEntry> result = new List<FontRangeEntry>();

        foreach (FontRangeEntry entry in entries)
        {
            bool isGlobal = IsGlobalFontRangeEntry(entry);
            if (seenFamilies.Add(isGlobal ? string.Empty : NormalizeFontRangeKey(entry.FontFamily!)))
            {
                result.Add(isGlobal ? new FontRangeEntry { Ranges = entry.Ranges } : entry);
            }
        }

        return result.ToArray();
    }

    public int FontSpacingVertical { get; set; } = 1;
    public int FontSpacingHorizontal { get; set; } = 1;
    public bool UseFontCharacterFile { get; set; }

    public bool AutoSizeFontOutputs { get; set; } =
        // Default to false - it's too expensive for large character sets
        false;

    /// <summary>
    /// Which font generation backend to use for creating bitmap font files.
    /// Defaults to <see cref="FontGeneratorType.BmFont"/> for backward compatibility.
    /// </summary>
    public FontGeneratorType FontGenerator { get; set; } = FontGeneratorType.BmFont;
    /// <summary>Suppresses serialization when the value is the default (BmFont).</summary>
    public bool ShouldSerializeFontGenerator() => FontGenerator != FontGeneratorType.BmFont;

    /// <summary>
    /// Whether every generated font is packed into one shared atlas (FontCache/FontAtlas_0.png, more
    /// pages when one fills) instead of a PNG per font. Applies only when fonts are generated with
    /// KernSmith. Off by default.
    /// </summary>
    public bool PackFontsIntoSharedAtlas { get; set; }
    /// <summary>Suppresses serialization when the value is the default (false).</summary>
    public bool ShouldSerializePackFontsIntoSharedAtlas() => PackFontsIntoSharedAtlas;

    public int Version { get; set; }

    public int DefaultCanvasWidth
    {
        get;
        set;
    }

    public int DefaultCanvasHeight
    {
        get;
        set;
    }

    public List<CustomCanvasSize>? CustomCanvasSizes { get; set; }

    public bool ShowOutlines
    {
        get;
        set;
    }

    public bool ShowCanvasOutline { get; set; }

    public bool ShowRuler { get; set; }

    public bool ShowCheckerBackground { get; set; }

    public string TextureFilter { get; set; } = "Point";

    /// <summary>
    /// Whether layout rounds to whole pixels, on the tool's canvas and in a game that loads this project.
    /// False leaves the game's roots as its code set them.
    /// </summary>
    public bool SnapLayoutToWholePixels { get; set; }
    /// <summary>Suppresses serialization when the value is the default (false).</summary>
    public bool ShouldSerializeSnapLayoutToWholePixels() => SnapLayoutToWholePixels;

    /// <summary>
    /// Whether zoomed text is redrawn at its size on screen, on the tool's canvas and in a game that loads this
    /// project. False leaves <c>TextRuntime.UseFontOversampling</c> as the game's code set it. Needs KernSmith, see
    /// <see cref="AppliesFontOversampling"/>.
    /// </summary>
    public bool UseFontOversampling { get; set; }
    /// <summary>Suppresses serialization when the value is the default (false).</summary>
    public bool ShouldSerializeUseFontOversampling() => UseFontOversampling;

    /// <summary>
    /// Whether <see cref="UseFontOversampling"/> takes effect: only in a project whose <see cref="FontGenerator"/> is
    /// <see cref="FontGeneratorType.KernSmith"/>. It goes by the saved generator, not the one an operating system
    /// falls back to, so a project behaves the same everywhere.
    /// </summary>
    public bool AppliesFontOversampling => UseFontOversampling && FontGenerator == FontGeneratorType.KernSmith;

    public bool ConvertVariablesOnUnitTypeChange
    {
        get; set;
    }

    public bool RestrictToUnitValues
    {
        get;
        set;
    }

    /// <summary>
    /// Whether dragging (move/resize) snaps pixel-unit objects to the grid. The grid overlay is
    /// drawn on the canvas whenever this is on - there's no separate visibility toggle, since the
    /// checkerboard background already conveys canvas structure and a second grid toggle was just
    /// UI noise on top of it.
    /// </summary>
    public bool SnapToGrid { get; set; }

    /// <summary>
    /// The size, in pixels, of each grid cell used by <see cref="SnapToGrid"/>.
    /// </summary>
    public int GridSize { get; set; }

    public bool RestrictFileNamesForAndroid { get; set; } = false;

    public List<GuideRectangle> Guides
    {
        get;
        set;
    }

    public List<string> FavoriteComponents { get; set; } = new List<string>();
    public bool ShouldSerializeFavoriteComponents() => FavoriteComponents.Count > 0;

    /// <summary>
    /// Path, relative to the project file's folder and with forward slashes, of the engine profile
    /// (<c>.gumengine</c>) that says what the target engine supports. Empty means the project is unrestricted.
    /// The tool reads the profile through <c>IProjectRestrictions</c>; this class only stores the reference.
    /// </summary>
    public string EngineProfile { get; set; } = string.Empty;
    public bool ShouldSerializeEngineProfile() => !string.IsNullOrEmpty(EngineProfile);

    /// <summary>
    /// Names of the Screens and Components <c>gumcli pack --shake</c> left out of a bundle because
    /// nothing reached them. Lets the runtime tell a trimmed element from a misspelled one. Empty
    /// for every project the tool saves.
    /// </summary>
    public List<string> TrimmedElements { get; set; } = new List<string>();
    public bool ShouldSerializeTrimmedElements() => TrimmedElements.Count > 0;

    /// <summary>
    /// The folder of the root of the parent project if this Gum project is part of a larger project (like a game project or android app).
    /// This is a relative path like "../../"
    /// </summary>
    public string ParentProjectRoot { get; set; } = string.Empty;
    public bool ShouldSerializeParentProjectRoot() => !string.IsNullOrEmpty(ParentProjectRoot);

    // NOTE: LocalizationFile (legacy, single-string) is declared BEFORE LocalizationFilesArray
    // so that XmlSerializer writes the legacy element first. On round-trip read, the legacy
    // setter populates LocalizationFiles with one entry, then LocalizationFilesArray's setter
    // REPLACES the list with the full array — so the new list wins. The array indirection is
    // required because XmlSerializer appends to List<T> properties rather than replacing them,
    // which would duplicate the legacy entry.

    /// <summary>
    /// Backward-compatibility shim for the previous single-file schema.
    /// Getter returns the first entry of <see cref="LocalizationFiles"/>; setter clears the
    /// list and adds the value if non-empty. On deserialization, an old single-file
    /// &lt;LocalizationFile&gt; element populates <see cref="LocalizationFiles"/> with one
    /// entry. On serialization, this element is emitted (populated from the first path)
    /// whenever any files are configured, so older Gum versions that don't know about
    /// <see cref="LocalizationFiles"/> can still load at least the first file.
    /// </summary>
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
    [XmlElement("LocalizationFile")]
    public string LocalizationFile
    {
        get => LocalizationFiles.FirstOrDefault() ?? string.Empty;
        set
        {
            LocalizationFiles.Clear();
            if (!string.IsNullOrEmpty(value))
            {
                LocalizationFiles.Add(value);
            }
        }
    }
    /// <summary>
    /// Always emit the legacy &lt;LocalizationFile&gt; element when any file is configured,
    /// so older Gum tool versions (single-string schema) can still load the first file.
    /// </summary>
    public bool ShouldSerializeLocalizationFile() => LocalizationFiles.Count > 0;

    /// <summary>
    /// Relative paths (from the .gumx directory) to one or more localization source files
    /// (either .csv or .resx base files). Multiple RESX base files are merged by the runtime;
    /// see <c>LocalizationServiceExtensions.AddResxDatabase</c>.
    /// </summary>
    [XmlIgnore]
    public List<string> LocalizationFiles { get; set; } = new List<string>();

    /// <summary>
    /// Backing array used by XmlSerializer so that deserialization REPLACES
    /// <see cref="LocalizationFiles"/> rather than appending to it (important when the
    /// legacy <c>&lt;LocalizationFile&gt;</c> element has already populated one entry
    /// earlier in the document).
    /// </summary>
    [XmlArray("LocalizationFiles")]
    [XmlArrayItem("string")]
    public string[] LocalizationFilesArray
    {
        get => LocalizationFiles.ToArray();
        set => LocalizationFiles = value == null ? new List<string>() : new List<string>(value);
    }
    /// <summary>Serialize only when the list is non-empty.</summary>
    public bool ShouldSerializeLocalizationFilesArray() => LocalizationFiles.Count > 0;

    public bool ShowLocalizationInGum { get; set; } = true;

    public int CurrentLanguageIndex { get; set; }

    /// <summary>
    /// The DTCG design token files (<c>.tokens.json</c>) that <c>VariableReferences</c> rows read by alias
    /// (<c>Color = {Brand:color.primary}</c>), project-wide (#8975).
    /// </summary>
    public List<DesignTokenFileReference> DesignTokenFiles { get; set; } = new List<DesignTokenFileReference>();
    /// <summary>Serialize only when the list is non-empty.</summary>
    public bool ShouldSerializeDesignTokenFiles() => DesignTokenFiles.Count > 0;

    /// <summary>The pixels one <c>rem</c> dimension token is worth. Defaults to 16, as in a browser.</summary>
    public float DesignTokenRemBase { get; set; } = DefaultDesignTokenRemBase;
    /// <summary>Serialize only when it differs from the default.</summary>
    public bool ShouldSerializeDesignTokenRemBase() => DesignTokenRemBase != DefaultDesignTokenRemBase;

    /// <summary>The default for <see cref="DesignTokenRemBase"/>.</summary>
    public const float DefaultDesignTokenRemBase = 16;

    [XmlIgnore]
    public string? FullFileName
    {
        get;
        set;
    }

    // A note about References vs. the Lists:
    // The References are the names of the files
    // referenced by the .gumx. The non-reference
    // lists are the loaded elements. If a GumProjectSave
    // is deserialized, only the references are populated. If
    // the Load method is called, then all references will be used
    // to populate the actual instances.


    [XmlIgnore]
    public List<ScreenSave> Screens
    {
        get;
        set;
    } = new List<ScreenSave>();

    [XmlIgnore]
    public List<ComponentSave> Components
    {
        get;
        set;
    } = new List<ComponentSave>();

    [XmlIgnore]
    public List<StandardElementSave> StandardElements
    {
        get;
        set;
    } = new List<StandardElementSave>();

    [XmlIgnore]
    public List<BehaviorSave> Behaviors
    {
        get; set;
    } = new List<BehaviorSave>();

#if !FRB
    [XmlIgnore]
    public List<ElementAnimationsSave> ElementAnimations
    {
        get;
        set;
    } = new List<ElementAnimationsSave>();
#endif

    [XmlIgnore]
    public IEnumerable<ElementSave> AllElements
    {
        get
        {
            foreach (var screen in Screens)
            {
                yield return screen;
            }
            foreach (var component in Components)
            {
                yield return component;
            }
            foreach (var standard in StandardElements)
            {
                yield return standard;
            }
        }
    }

    [XmlElement("ScreenReference")]
    public List<ElementReference> ScreenReferences
    {
        get;
        set;
    } = new List<ElementReference>();

    [XmlElement("ComponentReference")]
    public List<ElementReference> ComponentReferences
    {
        get;
        set;
    } = new List<ElementReference>();

    [XmlElement("StandardElementReference")]
    public List<ElementReference> StandardElementReferences
    {
        get;
        set;
    } = new List<ElementReference>();

    [XmlElement("BehaviorReference")]
    public List<BehaviorReference> BehaviorReferences
    {
        get;
        set;
    } = new List<BehaviorReference>();

    public string SinglePixelTextureFile { get; set; } = string.Empty;
    public bool ShouldSerializeSinglePixelTextureFile() => !string.IsNullOrEmpty(SinglePixelTextureFile);

    public int? SinglePixelTextureTop { get; set; }
    public int? SinglePixelTextureLeft { get; set; }
    public int? SinglePixelTextureRight { get; set; }
    public int? SinglePixelTextureBottom { get; set; }


    #endregion

    #region Methods

    public GumProjectSave()
    {
        FavoriteComponents = new List<string>();

        ShowOutlines = true;
        ShowCanvasOutline = true;
        ShowRuler = true;
        ShowCheckerBackground = true;

        // I think people want this on by default:
        RestrictToUnitValues = true;

        GridSize = 16;

        Guides = new List<GuideRectangle>();
        FavoriteComponents = new List<string>();

        DefaultCanvasWidth = 800;
        DefaultCanvasHeight = 600;

        Screens = new List<ScreenSave>();
        Components = new List<ComponentSave>();
        StandardElements = new List<StandardElementSave>();
        Behaviors = new List<BehaviorSave>();

        ScreenReferences = new List<ElementReference>();
        ComponentReferences = new List<ElementReference>();
        StandardElementReferences = new List<ElementReference>();
        BehaviorReferences = new List<BehaviorReference>();

        LocalizationFiles = new List<string>();

        // GOTCHA: this defaults to AttributeVersion, NOT NativeVersion, and that is deliberate.
        // XmlSerializer runs this ctor first and then overwrites Version from the file's <Version>
        // element. A legacy file that lacks that element keeps this default — so it MUST be an old
        // version, otherwise the variable-grid version gate (ShapeVariableVersionGate) would stop
        // hiding the newer-only shape variables on a legacy Circle/Rectangle.
        // Brand-new projects are the opposite case (they seed the latest variable surface), so the
        // new-project factories — ProjectManager.CreateNewProject and ProjectCreator.Create —
        // explicitly stamp Version = NativeVersion instead of relying on this default.
        // Do NOT "simplify" this to NativeVersion. See NativeVersion's remarks above.
        Version = (int)GumxVersions.AttributeVersion;
    }

    public static GumProjectSave Load(string fileName)
    {
        var toReturn = Load(fileName, out GumLoadResult result);

        if (!string.IsNullOrEmpty(result.ErrorMessage) || result.MissingFiles?.Count > 0)
        {
            var stringBuilder = new StringBuilder();

            if (!string.IsNullOrEmpty(result.ErrorMessage))
            {
                stringBuilder.AppendLine(result.ErrorMessage);
            }

            foreach (var missingFile in result.MissingFiles)
            {
                stringBuilder.AppendLine($"Missing file: {missingFile}");
            }


            throw new Exception(stringBuilder.ToString());
        }
        else
        {
            // Load returns null only after recording an error or missing file, which throws above.
            return toReturn!;
        }
    }

    public static GumProjectSave? Load(string fileName, out GumLoadResult result)
    {
        return Load(fileName, LinkLoadingPreference.PreferLinked, out result);
    }

    // Gated because this file also compiles into GumDataTypesNet6.csproj (netstandard2.0),
    // which has no trim attributes.
#if NET5_0_OR_GREATER
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Deserializes GumProjectSave, which GumCommon's ILLink.Descriptors.xml preserves in full (preserve=\"all\").")]
    [UnconditionalSuppressMessage("AOT", "IL3050",
        Justification = "Under NativeAOT, Load throws for XML projects before reaching XmlSerializer (see GetXmlUnsupportedMessage); only the JSON path runs there.")]
#endif
    public static GumProjectSave? Load(string fileName, LinkLoadingPreference linkLoadingPreference, out GumLoadResult result)
    {
        result = new GumLoadResult();
        if (string.IsNullOrEmpty(fileName))
        {
            result.ErrorMessage = "Passed null file name, could not load GumProjectSave";
            return null;
        }

        if (FileManager.IsRelative(fileName))
        {
            fileName = FileManager.RemoveDotDotSlash(FileManager.MakeAbsolute(fileName));
        }

        // The user chose this project, so its own network share stays trusted, during the load and
        // after it, until the next project load (#8909).
        FileManager.ProjectRootDirectory = FileManager.GetDirectory(fileName);

        // No content-sniffing between XML and JSON - the extension alone determines the format,
        // for both this project file and every element/behavior file it references.
        bool isJsonFormat = IsJsonFormat(fileName);

        string? xmlUnsupportedMessage = GetXmlUnsupportedMessage(fileName, isJsonFormat, IsNativeAot());
        if (xmlUnsupportedMessage != null)
        {
            throw new NotSupportedException(xmlUnsupportedMessage);
        }

        GumProjectSave gps;

        var shouldLoadFromTitleContainer = false;
#if NET6_0_OR_GREATER
        // If not using precompiles, it may be a standard .dll which is used everywhere, so we still can check like this:
        shouldLoadFromTitleContainer = System.OperatingSystem.IsAndroid() ||
                                       System.OperatingSystem.IsBrowser() ||
                                       FileManager.CustomGetStreamFromFile != null;
#elif NETSTANDARD2_1
        // netstandard2.1 (Unity) has no OperatingSystem checks; a host that can't read files
        // directly (Android StreamingAssets, WebGL) installs CustomGetStreamFromFile instead.
        shouldLoadFromTitleContainer = FileManager.CustomGetStreamFromFile != null;
#endif


        if (shouldLoadFromTitleContainer)
        {
            using (var stream = FileManager.GetStreamForFile(fileName))
            {
                using var reader = new StreamReader(stream);
                string streamContent = reader.ReadToEnd();
                gps = ReadProject(streamContent, fileName, isJsonFormat);
            }
        }
        else
        {
            // Resolves to the macOS .app Contents/Resources/ copy when the file isn't at fileName.
            string? existingFileName = FileManager.ResolveExistingFilePath(fileName);
            if (existingFileName == null)
            {
                result.ErrorMessage = $"Could not find main project file {fileName}";
                return null;
            }
            try
            {
                string fileContent = File.ReadAllText(existingFileName);
                gps = ReadProject(fileContent, fileName, isJsonFormat);
            }
            catch (FileNotFoundException)
            {
                result.MissingFiles.Add(fileName);
                return null;
            }
            catch (IOException ex)
            {
                result.ErrorMessage = ex.Message;
                return null;
            }
        }
        string projectRootDirectory = FileManager.GetDirectory(fileName);

        gps.PopulateElementSavesFromReferences(projectRootDirectory, linkLoadingPreference, result, isJsonFormat);
        gps.FullFileName = ResolveOnDiskCasing(fileName.Replace('\\', '/'), projectRootDirectory);


        return gps;
    }

#if NET5_0_OR_GREATER
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Deserializes GumProjectSave, which GumCommon's ILLink.Descriptors.xml preserves in full (preserve=\"all\").")]
    [UnconditionalSuppressMessage("AOT", "IL3050",
        Justification = "Under NativeAOT, Load throws for XML projects before reaching XmlSerializer (see GetXmlUnsupportedMessage); only the JSON path runs there.")]
#endif
    private static GumProjectSave ReadProject(string content, string fileName, bool isJsonFormat)
    {
        if (isJsonFormat)
        {
            return GumFileSerializer.RequireNamedReferences(GumJsonFileSerializer.DeserializeProject(content), fileName);
        }

        bool isCompact = IsGumxCompactFormat(content);
        var deserializer = isCompact
            ? GumFileSerializer.GetGumProjectCompactSerializer()
            : FileManager.GetXmlSerializer(typeof(GumProjectSave));
        GumProjectSave project = GumFileSerializer.RequireNamedReferences(
            (GumProjectSave?)deserializer.Deserialize(new StringReader(content)), fileName);
        if (!isCompact && !content.Contains("<Version>"))
        {
            project.Version = (int)GumxVersions.InitialVersion;
        }
        return project;
    }

    /// <summary>
    /// Case-insensitive filesystems (Windows/macOS) let <paramref name="fileName"/>'s casing drift
    /// from the file actually on disk - e.g. a stale recent-projects entry recorded before the file
    /// was renamed externally. <see cref="Save"/> writes to <see cref="FullFileName"/> verbatim, so
    /// keeping the caller-supplied casing here would silently rename the file back on the next save
    /// and break case-sensitive consumers like `gumcli pack` (#4687). Resolve it to the real on-disk
    /// name at load time; if that can't be determined (title-container platforms, an ambiguous or
    /// missing match), fall back to the requested casing unchanged.
    /// </summary>
    private static string ResolveOnDiskCasing(string fileName, string directory)
    {
        try
        {
            if (Directory.Exists(directory))
            {
                string[] matches = Directory.GetFiles(directory, Path.GetFileName(fileName));
                if (matches.Length == 1)
                {
                    return matches[0].Replace('\\', '/');
                }
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }

        return fileName;
    }

    // todo - need to figure out how to get this to work with sub-elements each having their own streams
    //public static GumProjectSave Load(Stream stream)
    //{
    //    GumProjectSave gps = null;
    //    gps = FileManager.XmlDeserializeFromStream<GumProjectSave>(stream);
    //    string projectRootDirectory = FileManager.GetDirectory(fileName);

    //    gps.PopulateElementSavesFromReferences(projectRootDirectory, linkLoadingPreference, result);
    //    // filename is unknown...
    //    //gps.FullFileName = fileName.Replace('\\', '/');
    //    return gps;

    //}

    /// <summary>
    ///  shortcut function to fetch a specific screen from your gum project.
    /// <code ang="csharp">
    /// //same as :
    /// screen.Find(item => item.Name == "name");
    /// </code>
    ///  
    /// </summary>
    /// <param name="screenName"></param>
    /// <returns></returns>
    public ScreenSave? GetScreenSave(string screenName)
    {
        return Screens.FirstOrDefault(item => item.Name == screenName);
    }


    /// <summary>
    /// shortcut function to fetch a specific component from your gum project
    ///
    /// <code ang="csharp">
    /// //same as :
    /// components.Find(item => item.Name == "name");
    /// </code>
    /// </summary>
    /// <param name="componentName"></param>
    /// <returns></returns>
    public ComponentSave? GetComponentSave(string componentName)
    {
        return Components.FirstOrDefault(item => item.Name == componentName);
    }

    /// <summary>
    /// shortcut function to fetch a specific standard elements from your gum project.
    ///
    /// <code ang="csharp">
    /// //same as :
    /// standards.Find(item => item.Name == "name");
    /// </code>
    /// </summary>
    /// <param name="standardElementName"></param>
    /// <returns></returns>
    public StandardElementSave? GetStandardElementSave(string standardElementName)
    {
        return StandardElements.FirstOrDefault(item => item.Name == standardElementName);
    }
    private void PopulateElementSavesFromReferences(string projectRootDirectory, LinkLoadingPreference linkLoadingPreference, GumLoadResult result, bool isJsonFormat = false)
    {
        string errors = "";

        Screens.Clear();
        Components.Clear();
        StandardElements.Clear();
        Behaviors.Clear();

        foreach (ElementReference reference in ScreenReferences)
        {
            reference.ElementType = ElementType.Screen;
            ScreenSave? toAdd = null;
            try
            {
                toAdd = reference.ToElementSave<ScreenSave>(projectRootDirectory, isJsonFormat ? ScreenJsonExtension : ScreenExtension, result, projectVersion: this.Version);
            }
            catch (Exception e)
            {
                errors += "\nError loading " + reference.Name + ":\n" + e.Message;
            }
            if (toAdd != null)
            {
                Screens.Add(toAdd);
            }
        }

        foreach (ElementReference reference in ComponentReferences)
        {
            reference.ElementType = ElementType.Component;
            ComponentSave? toAdd = null;

            try
            {
                toAdd = reference.ToElementSave<ComponentSave>(projectRootDirectory, isJsonFormat ? ComponentJsonExtension : ComponentExtension, result, projectVersion: this.Version);
            }
            catch (Exception e)
            {
                errors += "\nError loading " + reference.Name + ":\n" + e.Message;
            }
            if (toAdd != null)
            {
                Components.Add(toAdd);
            }
        }

        foreach (ElementReference reference in StandardElementReferences)
        {
            reference.ElementType = ElementType.Standard;
            StandardElementSave? toAdd = null;
            try
            {
                toAdd = reference.ToElementSave<StandardElementSave>(projectRootDirectory, isJsonFormat ? StandardJsonExtension : StandardExtension, result, projectVersion: this.Version);
            }
            catch (Exception e)
            {
                errors += "\nError loading " + reference.Name + ":\n" + e.Message;
            }
            if (toAdd != null)
            {
                StandardElements.Add(toAdd);
            }
        }

        if (BehaviorReferences != null)
        {
            foreach (var reference in BehaviorReferences)
            {
                BehaviorSave? toAdd = null;

                try
                {
                    toAdd = reference.ToBehaviorSave(projectRootDirectory, projectVersion: this.Version, isJsonFormat: isJsonFormat);
                }
                catch (Exception e)
                {
                    errors += "\nError loading " + reference.Name + ":\n" + e.Message;
                }
                if (toAdd != null)
                {
                    Behaviors.Add(toAdd);
                }
            }
        }

        result.ErrorMessage += errors;

    }

    public void ReloadBehavior(BehaviorSave behavior)
    {
        // Reloading only happens for a project that was loaded from (or saved to) disk.
        string fullFileName = this.FullFileName!;
        string projectRootDirectory = FileManager.GetDirectory(fullFileName);
        bool isJsonFormat = IsJsonFormat(fullFileName);

        var matchingReference = BehaviorReferences.FirstOrDefault(item => item.Name == behavior.Name);

        var newBehaviorSave = matchingReference?.ToBehaviorSave(projectRootDirectory, projectVersion: this.Version, isJsonFormat: isJsonFormat);

        if (newBehaviorSave != null)
        {
            Behaviors.Remove(behavior);
            Behaviors.Add(newBehaviorSave);
        }
    }

    public void ReloadElement(ElementSave element)
    {
        // Reloading only happens for a project that was loaded from (or saved to) disk.
        string fullFileName = this.FullFileName!;
        string projectRootDirectory = FileManager.GetDirectory(fullFileName);
        bool isJsonFormat = IsJsonFormat(fullFileName);

        var gumLoadResult = new GumLoadResult();

        if (element is ScreenSave)
        {
            var matchingReference = ScreenReferences.FirstOrDefault(item => item.Name == element.Name);

            ScreenSave? newScreen = matchingReference?.ToElementSave<ScreenSave>(
                projectRootDirectory, isJsonFormat ? ScreenJsonExtension : GumProjectSave.ScreenExtension, gumLoadResult, projectVersion: this.Version);

            if (newScreen != null)
            {
                if(element is ScreenSave oldScreen)
                {
                    Screens.Remove(oldScreen);
                }
                Screens.Add(newScreen);
                SetParentContainers(newScreen);
            }
        }
        else if (element is ComponentSave oldComponent)
        {
            var matchingReference = ComponentReferences.FirstOrDefault(item => item.Name == element.Name);

            ComponentSave? newComonent = matchingReference?.ToElementSave<ComponentSave>(
                projectRootDirectory, isJsonFormat ? ComponentJsonExtension : GumProjectSave.ComponentExtension, gumLoadResult, projectVersion: this.Version);

            if (newComonent != null)
            {
                Components.Remove(oldComponent);
                Components.Add(newComonent);
                SetParentContainers(newComonent);
            }
        }
        else if (element is StandardElementSave oldStandardElement)
        {
            var matchingReference = StandardElementReferences.FirstOrDefault(item => item.Name == element.Name);

            StandardElementSave? newStandardElement = matchingReference?.ToElementSave<StandardElementSave>(
                projectRootDirectory, isJsonFormat ? StandardJsonExtension : GumProjectSave.StandardExtension, gumLoadResult, projectVersion: this.Version);

            if (newStandardElement != null)
            {
                StandardElements.Remove(oldStandardElement);
                StandardElements.Add(newStandardElement);
                SetParentContainers(newStandardElement);
            }
        }
    }

    /// <summary>
    /// Points a reloaded element's states and instances at it, so code reading the project before the
    /// next <c>Initialize</c> (a file-watch batch defers it) can resolve their variables.
    /// </summary>
    private static void SetParentContainers(ElementSave element)
    {
        foreach (Variables.StateSave state in element.AllStates)
        {
            state.ParentContainer = element;
        }
        foreach (InstanceSave instance in element.Instances)
        {
            instance.ParentContainer = element;
        }
    }

    public static bool IsGumxCompactFormat(string content)
    {
        // v2 files store Name as an XML attribute, e.g. <ScreenReference Name="...">.
        // This matches ScreenReference, ComponentReference, StandardElementReference, and BehaviorReference.
        // v1 files have no attributes on the reference element — Name is a child element instead.
        // If a file has no references at all, either deserializer produces the same result.
        return content.Contains("Reference Name=");
    }

    /// <summary>
    /// True when <paramref name="fileName"/>'s extension is <see cref="ProjectJsonExtension"/>
    /// (case-insensitive) - the single source of truth for "is this project JSON or XML formatted"
    /// used throughout Load/Save/Reload. Public so other tool-side code that needs to route a
    /// per-element file name/serialization choice off the project's own format (e.g. the Animations
    /// tab's <c>.ganx</c>/<c>.ganj</c> sidecar) doesn't hand-roll the same extension check.
    /// </summary>
    public static bool IsJsonFormat(string fileName) =>
        string.Equals(FileManager.GetExtension(fileName), ProjectJsonExtension, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// True under NativeAOT, where XmlSerializer fails with a "missing native code" error partway through
    /// loading. Two other cases report no dynamic code but still run XmlSerializer: a JIT run of a project
    /// with PublishAot=true (the SDK turns the switch off for F5 too), told apart by its assemblies having
    /// a location on disk, and Mono (iOS AOT).
    /// </summary>
#if NET5_0_OR_GREATER
    [UnconditionalSuppressMessage("SingleFile", "IL3000",
        Justification = "An empty Location is exactly what this checks for.")]
#endif
    private static bool IsNativeAot() =>
#if NET5_0_OR_GREATER
        !System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported &&
        string.IsNullOrEmpty(typeof(GumProjectSave).Assembly.Location) &&
        Type.GetType("Mono.RuntimeStructs") == null;
#else
        false;
#endif

    /// <summary>
    /// The error thrown when an XML project is loaded where XmlSerializer can't run, or null when it can.
    /// </summary>
    internal static string? GetXmlUnsupportedMessage(string fileName, bool isJsonFormat, bool isNativeAot)
    {
        if (isJsonFormat || !isNativeAot)
        {
            return null;
        }

        return $"Cannot load {fileName}: XML Gum projects (.gumx) can't be loaded under NativeAOT. " +
            "Convert the project to JSON with `gumcli convert-to-json <project.gumx>` or the Gum tool's " +
            "Content > Convert to JSON menu item, then load the .gumj file instead.";
    }

    /// <summary>
    /// True when <paramref name="fileName"/> is a Gum project file in either format -
    /// <see cref="ProjectExtension"/> or <see cref="ProjectJsonExtension"/>, case-insensitive.
    /// Use this rather than hand-rolling the pair of extension comparisons.
    /// </summary>
    public static bool IsProjectFile(string fileName)
    {
        string extension = FileManager.GetExtension(fileName);
        return string.Equals(extension, ProjectExtension, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(extension, ProjectJsonExtension, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Sorts the reference lists and the loaded element and behavior lists by name: the one order
    /// a project is saved in and loaded in. Lists already in order are left untouched, so code
    /// enumerating them is not invalidated. Missing entries, and entries with no name, sort first.
    /// </summary>
    public void SortElementsAndReferencesByName()
    {
        SortByName(ScreenReferences, item => item?.Name);
        SortByName(ComponentReferences, item => item?.Name);
        SortByName(StandardElementReferences, item => item?.Name);
        SortByName(BehaviorReferences, item => item?.Name);

        SortByName(Screens, item => item?.Name);
        SortByName(Components, item => item?.Name);
        SortByName(StandardElements, item => item?.Name);
        SortByName(Behaviors, item => item?.Name);
    }

    internal static void SortByName<T>(List<T>? list, Func<T, string?> getName)
    {
        if (list == null)
        {
            return;
        }
        for (int i = 1; i < list.Count; i++)
        {
            if (CompareNames(getName(list[i - 1]), getName(list[i])) > 0)
            {
                list.Sort((first, second) => CompareNames(getName(first), getName(second)));
                return;
            }
        }
    }

    /// <summary>
    /// The order of every name-sorted list Gum saves (project references, state variables).
    /// Culture-independent, so a project saves identically on every machine. Invariant rather
    /// than ordinal because it matches the en-US order existing projects were saved in.
    /// </summary>
    public static int CompareNames(string? first, string? second) =>
        string.Compare(first, second, StringComparison.InvariantCulture);

#if NET5_0_OR_GREATER
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Serializes this GumProjectSave instance, which GumCommon's ILLink.Descriptors.xml preserves in full (preserve=\"all\").")]
    [UnconditionalSuppressMessage("AOT", "IL3050",
        Justification = "XmlSerializer falls back to reflection-only serialization when dynamic code is unsupported (Native AOT), so no code is generated at runtime; the IL2026 suppression above covers the trimming side.")]
#endif
    public void Save(string fileName, bool saveElements)
    {
        // Entries are appended in creation order, but loading sorts them, so a project saved
        // unsorted would reorder on its next save after reopening.
        SortElementsAndReferencesByName();

        // No content-sniffing between XML and JSON - the target file's own extension decides the
        // format, symmetric with Load(). Nested elements below follow the same project-wide choice.
        bool isJsonFormat = IsJsonFormat(fileName);
        if (isJsonFormat)
        {
            GumJsonFileSerializer.WriteToFile(fileName, GumJsonFileSerializer.SerializeProject(this));
        }
        else
        {
            FileManager.XmlSerialize(this, fileName, GetProjectSerializer());
        }

        if (saveElements)
        {
            bool useCompact = Version >= (int)GumxVersions.AttributeVersion;
            string directory = FileManager.GetDirectory(fileName);
            string screenExtension = isJsonFormat ? ScreenJsonExtension : ScreenExtension;
            string componentExtension = isJsonFormat ? ComponentJsonExtension : ComponentExtension;

            foreach (var screenSave in Screens)
            {
                // Don't recreate a file the user deleted and whose element is only an in-memory
                // missing-source stub - saving would silently undo the deletion (issue #3369).
                if (screenSave.IsSourceFileMissing) continue;
                screenSave.Save(directory + ElementReference.ScreenSubfolder + "/" + screenSave.Name + "." + screenExtension, useCompact);
            }
            foreach (var componentSave in Components)
            {
                if (componentSave.IsSourceFileMissing) continue;
                componentSave.Save(directory + ElementReference.ComponentSubfolder + "/" + componentSave.Name + "." + componentExtension, useCompact);
            }
            SaveStandardElements(directory, useCompact, isJsonFormat);
        }
    }

    /// <summary>
    /// The bytes <see cref="Save(string, bool)"/> writes for the project file in the given format, without writing it.
    /// The lists are in the order they are in; Save sorts them first.
    /// </summary>
#if NET5_0_OR_GREATER
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Serializes this GumProjectSave instance, which GumCommon's ILLink.Descriptors.xml preserves in full (preserve=\"all\").")]
    [UnconditionalSuppressMessage("AOT", "IL3050",
        Justification = "XmlSerializer falls back to reflection-only serialization when dynamic code is unsupported (Native AOT), so no code is generated at runtime; the IL2026 suppression above covers the trimming side.")]
#endif
    public byte[] GetFileBytes(bool isJsonFormat)
    {
        if (isJsonFormat)
        {
            return GumJsonFileSerializer.GetFileBytes(GumJsonFileSerializer.SerializeProject(this));
        }
        return FileManager.XmlSerializeToBytes(this, GetProjectSerializer());
    }

#if NET5_0_OR_GREATER
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "GumProjectSave is preserved in full by GumCommon's ILLink.Descriptors.xml (preserve=\"all\").")]
    [UnconditionalSuppressMessage("AOT", "IL3050",
        Justification = "XmlSerializer falls back to reflection-only serialization when dynamic code is unsupported (Native AOT), so no code is generated at runtime; the IL2026 suppression above covers the trimming side.")]
#endif
    private XmlSerializer GetProjectSerializer() =>
        Version >= (int)GumxVersions.AttributeVersion
            ? GumFileSerializer.GetGumProjectCompactSerializer()
            : FileManager.GetXmlSerializer(typeof(GumProjectSave));

    public void SaveStandardElements(string directory, bool useCompact = false, bool isJsonFormat = false)
    {
        foreach (var standardElement in StandardElements)
        {
            // A missing-source standard is an in-memory stub for a .gutx the user removed (and
            // declined to recreate). Persisting it here would silently recreate the file - and
            // from a default reconstruction, not the original - overriding the user's intent
            // and churning version control (issue #3369).
            if (standardElement.IsSourceFileMissing) continue;

            const int maxNumberOfTries = 6;
            const int msBetweenSaves = 100;
            int numberOfTimesTried = 0;

            bool succeeded = false;
            Exception? exception = null;

            string standardExtension = isJsonFormat ? StandardJsonExtension : StandardExtension;
            while (numberOfTimesTried < maxNumberOfTries)
            {
                try
                {
                    standardElement.Save(directory + ElementReference.StandardSubfolder + "/" + standardElement.Name + "." + standardExtension, useCompact);

                    succeeded = true;
                    break;
                }
                catch (Exception e)
                {
                    exception = e;
                    System.Threading.Thread.Sleep(msBetweenSaves);
                    numberOfTimesTried++;
                }
            }

            if (!succeeded)
            {
                throw exception!;
            }

        }
    }


    public void ReactToRenamed(ElementSave element, InstanceSave? instance, string oldName)
    {
        if (instance == null)
        {
            List<ElementReference>? listToSearch = null;

            if (element is ScreenSave)
            {
                listToSearch = ScreenReferences;
            }
            else if (element is ComponentSave)
            {
                listToSearch = ComponentReferences;
            }
            else if (element is StandardElementSave)
            {
                listToSearch = StandardElementReferences;
            }

            if(listToSearch != null)
            {
                foreach (ElementReference reference in listToSearch)
                {
                    if (reference.Name == oldName)
                    {
                        reference.Name = element.Name;
                    }
                }
            }
        }
    }

    #endregion

}

/// <summary>
/// One DTCG design token file in <see cref="GumProjectSave.DesignTokenFiles"/>: the alias rows use
/// (<c>{Brand:color.primary}</c>) and the file's path relative to the .gumx.
/// </summary>
public class DesignTokenFileReference
{
    [XmlAttribute]
    public string Alias { get; set; } = string.Empty;

    [XmlAttribute]
    public string Path { get; set; } = string.Empty;
}
