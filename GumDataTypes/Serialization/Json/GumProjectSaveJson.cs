using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace Gum.DataTypes.Serialization.Json;

/// <summary>
/// JSON-serializable shape of <see cref="GumProjectSave"/>. Mirrors exactly the surface the XML
/// serializer covers today (every non-<c>[XmlIgnore]</c> property) — <see cref="GumProjectSave.Screens"/>,
/// <see cref="GumProjectSave.Components"/>, <see cref="GumProjectSave.StandardElements"/>,
/// <see cref="GumProjectSave.Behaviors"/>, and <see cref="GumProjectSave.ElementAnimations"/> are all
/// populated later from the reference lists below, not part of this DTO. The legacy
/// <c>LocalizationFile</c>/<c>LocalizationFilesArray</c> XML back-compat shim has no JSON equivalent —
/// <see cref="GumProjectSave.LocalizationFiles"/> serializes as a plain list.
/// </summary>
internal sealed class GumProjectSaveJson
{
    public string FontRanges { get; set; } = "";
    /// <summary>Per-family ranges. Null (and so omitted) until a family has its own entry; <see cref="FontRanges"/> carries the global one.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public List<FontRangeEntry>? FontRangeEntries { get; set; }
    public int FontSpacingVertical { get; set; }
    public int FontSpacingHorizontal { get; set; }
    public bool UseFontCharacterFile { get; set; }
    public bool AutoSizeFontOutputs { get; set; }
    public FontGeneratorType FontGenerator { get; set; }
    public int Version { get; set; }
    public int DefaultCanvasWidth { get; set; }
    public int DefaultCanvasHeight { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public List<CustomCanvasSize>? CustomCanvasSizes { get; set; }
    public bool ShowOutlines { get; set; }
    public bool ShowCanvasOutline { get; set; }
    public bool ShowRuler { get; set; }
    public bool ShowCheckerBackground { get; set; }
    public string TextureFilter { get; set; } = "";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool SnapLayoutToWholePixels { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool UseFontOversampling { get; set; }
    public bool ConvertVariablesOnUnitTypeChange { get; set; }
    public bool RestrictToUnitValues { get; set; }
    public bool SnapToGrid { get; set; }
    public int GridSize { get; set; }
    public bool RestrictFileNamesForAndroid { get; set; }
    private List<GuideRectangle> _guides = new List<GuideRectangle>();
    public List<GuideRectangle> Guides { get => _guides; set => _guides = value ?? throw JsonNullCollection.For(nameof(Guides)); }
    private List<string> _favoriteComponents = new List<string>();
    public List<string> FavoriteComponents { get => _favoriteComponents; set => _favoriteComponents = value ?? throw JsonNullCollection.For(nameof(FavoriteComponents)); }
    /// <summary>Null (and so omitted) unless <c>gumcli pack --shake</c> trimmed elements.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public List<string>? TrimmedElements { get; set; }
    public string ParentProjectRoot { get; set; } = "";
    /// <summary>Null (and so omitted) unless the project references an engine profile.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string? EngineProfile { get; set; }
    private List<string> _localizationFiles = new List<string>();
    public List<string> LocalizationFiles { get => _localizationFiles; set => _localizationFiles = value ?? throw JsonNullCollection.For(nameof(LocalizationFiles)); }
    public bool ShowLocalizationInGum { get; set; }
    public int CurrentLanguageIndex { get; set; }
    /// <summary>Null (and so omitted) unless the project lists design token files.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public List<DesignTokenFileReference>? DesignTokenFiles { get; set; }
    /// <summary>Null (and so omitted) at the default of 16.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float? DesignTokenRemBase { get; set; }
    /// <summary>Omitted when false, the default.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool PackFontsIntoSharedAtlas { get; set; }
    private List<ElementReferenceJson> _screenReferences = new List<ElementReferenceJson>();
    public List<ElementReferenceJson> ScreenReferences { get => _screenReferences; set => _screenReferences = value ?? throw JsonNullCollection.For(nameof(ScreenReferences)); }
    private List<ElementReferenceJson> _componentReferences = new List<ElementReferenceJson>();
    public List<ElementReferenceJson> ComponentReferences { get => _componentReferences; set => _componentReferences = value ?? throw JsonNullCollection.For(nameof(ComponentReferences)); }
    private List<ElementReferenceJson> _standardElementReferences = new List<ElementReferenceJson>();
    public List<ElementReferenceJson> StandardElementReferences { get => _standardElementReferences; set => _standardElementReferences = value ?? throw JsonNullCollection.For(nameof(StandardElementReferences)); }
    private List<BehaviorReferenceJson> _behaviorReferences = new List<BehaviorReferenceJson>();
    public List<BehaviorReferenceJson> BehaviorReferences { get => _behaviorReferences; set => _behaviorReferences = value ?? throw JsonNullCollection.For(nameof(BehaviorReferences)); }
    public string SinglePixelTextureFile { get; set; } = "";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int? SinglePixelTextureTop { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int? SinglePixelTextureLeft { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int? SinglePixelTextureRight { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int? SinglePixelTextureBottom { get; set; }
    private List<CustomPropertySaveJson> _customProperties = new List<CustomPropertySaveJson>();
    public List<CustomPropertySaveJson> CustomProperties { get => _customProperties; set => _customProperties = value ?? throw JsonNullCollection.For(nameof(CustomProperties)); }
}

internal static class GumProjectSaveJsonMapper
{
    public static GumProjectSaveJson ToJson(GumProjectSave source)
    {
        return new GumProjectSaveJson
        {
            FontRanges = source.FontRanges,
            FontRangeEntries = source.ShouldSerializeFontRangeEntriesArray() ? source.FontRangeEntriesArray.ToList() : null,
            FontSpacingVertical = source.FontSpacingVertical,
            FontSpacingHorizontal = source.FontSpacingHorizontal,
            UseFontCharacterFile = source.UseFontCharacterFile,
            AutoSizeFontOutputs = source.AutoSizeFontOutputs,
            FontGenerator = source.FontGenerator,
            Version = source.Version,
            DefaultCanvasWidth = source.DefaultCanvasWidth,
            DefaultCanvasHeight = source.DefaultCanvasHeight,
            CustomCanvasSizes = source.CustomCanvasSizes,
            ShowOutlines = source.ShowOutlines,
            ShowCanvasOutline = source.ShowCanvasOutline,
            ShowRuler = source.ShowRuler,
            ShowCheckerBackground = source.ShowCheckerBackground,
            TextureFilter = source.TextureFilter,
            SnapLayoutToWholePixels = source.SnapLayoutToWholePixels,
            UseFontOversampling = source.UseFontOversampling,
            ConvertVariablesOnUnitTypeChange = source.ConvertVariablesOnUnitTypeChange,
            RestrictToUnitValues = source.RestrictToUnitValues,
            SnapToGrid = source.SnapToGrid,
            GridSize = source.GridSize,
            RestrictFileNamesForAndroid = source.RestrictFileNamesForAndroid,
            Guides = new List<GuideRectangle>(source.Guides),
            FavoriteComponents = new List<string>(source.FavoriteComponents),
            TrimmedElements = source.TrimmedElements.Count > 0 ? new List<string>(source.TrimmedElements) : null,
            ParentProjectRoot = source.ParentProjectRoot,
            EngineProfile = source.ShouldSerializeEngineProfile() ? source.EngineProfile : null,
            LocalizationFiles = new List<string>(source.LocalizationFiles),
            ShowLocalizationInGum = source.ShowLocalizationInGum,
            CurrentLanguageIndex = source.CurrentLanguageIndex,
            DesignTokenFiles = source.ShouldSerializeDesignTokenFiles() ? new List<DesignTokenFileReference>(source.DesignTokenFiles) : null,
            DesignTokenRemBase = source.ShouldSerializeDesignTokenRemBase() ? source.DesignTokenRemBase : null,
            PackFontsIntoSharedAtlas = source.PackFontsIntoSharedAtlas,
            ScreenReferences = source.ScreenReferences.Select(ElementReferenceJsonMapper.ToJson).ToList(),
            ComponentReferences = source.ComponentReferences.Select(ElementReferenceJsonMapper.ToJson).ToList(),
            StandardElementReferences = source.StandardElementReferences.Select(ElementReferenceJsonMapper.ToJson).ToList(),
            BehaviorReferences = source.BehaviorReferences.Select(BehaviorReferenceJsonMapper.ToJson).ToList(),
            SinglePixelTextureFile = source.SinglePixelTextureFile,
            SinglePixelTextureTop = source.SinglePixelTextureTop,
            SinglePixelTextureLeft = source.SinglePixelTextureLeft,
            SinglePixelTextureRight = source.SinglePixelTextureRight,
            SinglePixelTextureBottom = source.SinglePixelTextureBottom,
            CustomProperties = source.CustomProperties.Select(CustomPropertySaveJsonMapper.ToJson).ToList(),
        };
    }

    public static GumProjectSave FromJson(GumProjectSaveJson dto)
    {
        GumProjectSave result = new GumProjectSave
        {
            FontRanges = dto.FontRanges,
            FontSpacingVertical = dto.FontSpacingVertical,
            FontSpacingHorizontal = dto.FontSpacingHorizontal,
            UseFontCharacterFile = dto.UseFontCharacterFile,
            AutoSizeFontOutputs = dto.AutoSizeFontOutputs,
            FontGenerator = dto.FontGenerator,
            Version = dto.Version,
            DefaultCanvasWidth = dto.DefaultCanvasWidth,
            DefaultCanvasHeight = dto.DefaultCanvasHeight,
            CustomCanvasSizes = dto.CustomCanvasSizes,
            ShowOutlines = dto.ShowOutlines,
            ShowCanvasOutline = dto.ShowCanvasOutline,
            ShowRuler = dto.ShowRuler,
            ShowCheckerBackground = dto.ShowCheckerBackground,
            TextureFilter = dto.TextureFilter,
            SnapLayoutToWholePixels = dto.SnapLayoutToWholePixels,
            UseFontOversampling = dto.UseFontOversampling,
            ConvertVariablesOnUnitTypeChange = dto.ConvertVariablesOnUnitTypeChange,
            RestrictToUnitValues = dto.RestrictToUnitValues,
            SnapToGrid = dto.SnapToGrid,
            GridSize = dto.GridSize,
            RestrictFileNamesForAndroid = dto.RestrictFileNamesForAndroid,
            Guides = new List<GuideRectangle>(dto.Guides),
            FavoriteComponents = new List<string>(dto.FavoriteComponents),
            TrimmedElements = dto.TrimmedElements != null ? new List<string>(dto.TrimmedElements) : new List<string>(),
            ParentProjectRoot = dto.ParentProjectRoot,
            EngineProfile = dto.EngineProfile ?? string.Empty,
            ShowLocalizationInGum = dto.ShowLocalizationInGum,
            CurrentLanguageIndex = dto.CurrentLanguageIndex,
            DesignTokenFiles = dto.DesignTokenFiles != null ? new List<DesignTokenFileReference>(dto.DesignTokenFiles) : new List<DesignTokenFileReference>(),
            DesignTokenRemBase = dto.DesignTokenRemBase ?? GumProjectSave.DefaultDesignTokenRemBase,
            PackFontsIntoSharedAtlas = dto.PackFontsIntoSharedAtlas,
            SinglePixelTextureFile = dto.SinglePixelTextureFile,
            SinglePixelTextureTop = dto.SinglePixelTextureTop,
            SinglePixelTextureLeft = dto.SinglePixelTextureLeft,
            SinglePixelTextureRight = dto.SinglePixelTextureRight,
            SinglePixelTextureBottom = dto.SinglePixelTextureBottom,
        };

        if (dto.FontRangeEntries != null)
        {
            result.FontRangeEntriesArray = dto.FontRangeEntries.ToArray();
        }

        result.LocalizationFiles = new List<string>(dto.LocalizationFiles);
        result.ScreenReferences = dto.ScreenReferences.Select(ElementReferenceJsonMapper.FromJson).ToList();
        result.ComponentReferences = dto.ComponentReferences.Select(ElementReferenceJsonMapper.FromJson).ToList();
        result.StandardElementReferences = dto.StandardElementReferences.Select(ElementReferenceJsonMapper.FromJson).ToList();
        result.BehaviorReferences = dto.BehaviorReferences.Select(BehaviorReferenceJsonMapper.FromJson).ToList();
        result.CustomProperties = dto.CustomProperties.Select(CustomPropertySaveJsonMapper.FromJson).ToList();

        return result;
    }
}
