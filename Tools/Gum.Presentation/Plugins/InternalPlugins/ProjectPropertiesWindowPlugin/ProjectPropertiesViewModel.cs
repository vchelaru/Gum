using Gum.DataTypes;
using Gum.Mvvm;
using Gum.Wireframe;
using System;
using System.Collections.Generic;
using ToolsUtilities;
using Color = System.Drawing.Color;
using Matrix = System.Numerics.Matrix4x4;

namespace Gum.Plugins.PropertiesWindowPlugin;

public enum TextureFilter
{
    Linear,
    Point,
}
public class ProjectPropertiesViewModel : ViewModel
{

    GumProjectSave? gumProject;

    public bool ShowOutlines
    {
        get => Get<bool>(); 
        set => Set(value); 
    }

    public TextureFilter TextureFilter
    {
        get => Get<TextureFilter>();
        set => Set(value);
    }

    /// <summary>Whether layout rounds to whole pixels, on the canvas and in the game.</summary>
    public bool SnapLayoutToWholePixels
    {
        get => Get<bool>();
        set => Set(value);
    }

    /// <summary>Whether zoomed text is redrawn at its size on screen, on the canvas and in the game.</summary>
    public bool UseFontOversampling
    {
        get => Get<bool>();
        set => Set(value);
    }

    public bool ShowCanvasOutline
    {
        get => Get<bool>();
        set => Set(value);
    }

    public bool ShowCheckerBackground
    {
        get => Get<bool>();
        set => Set(value);
    }

    public bool RestrictToUnitValues
    {
        get => Get<bool>();
        set => Set(value);
    }

    public int CanvasWidth
    {
        get => Get<int>();
        set => Set(value); 
    }

    public int CanvasHeight
    {
        get => Get<int>();
        set => Set(value);
    }


    public bool RestrictFileNamesForAndroid
    {
        get => Get<bool>(); 
        set => Set(value); 
    }

    public List<string> LocalizationFiles
    {
        get
        {
            // Initialize lazily so mutations (e.g. list.Add(...)) on a freshly-constructed
            // VM persist. Returning a new list each call would let caller changes fall
            // on the floor.
            var list = Get<List<string>>();
            if (list == null)
            {
                list = new List<string>();
                SetWithoutNotifying(list);
            }
            return list;
        }
        set => Set(value);
    }

    public int LanguageIndex
    {
        get => Get<int>();
        set => Set(value);
    }

    public string LanguageName
    {
        get => Get<string>();
        set => Set(value);
    }

    /// <summary>
    /// Syncs LanguageName from the current LanguageIndex without triggering property-change side effects.
    /// </summary>
    public void UpdateLanguageNameFromIndex(IReadOnlyList<string> languages)
    {
        IsUpdatingFromModel = true;
        LanguageName = LanguageIndex > 0 && LanguageIndex <= languages.Count
            ? languages[LanguageIndex - 1]
            : string.Empty;
        IsUpdatingFromModel = false;
    }

    public bool ShowLocalization
    {
        get => Get<bool>();
        set => Set(value);
    }

    public string SinglePixelTextureFile
    {
        get => Get<string>();
        set => Set(value);
    }

    /// <summary>
    /// The project's engine profile (.gumengine) as saved: a path relative to the project file, forward slashes, empty for none.
    /// </summary>
    public string EngineProfile
    {
        get => Get<string>() ?? string.Empty;
        set => Set(value ?? string.Empty);
    }

    public int? SinglePixelTextureTop
    {
        get => Get<int?>();
        set => Set(value);
    }

    public int? SinglePixelTextureLeft
    {
        get => Get<int?>();
        set => Set(value);
    }

    public int? SinglePixelTextureRight
    {
        get => Get<int?>();
        set => Set(value);
    }

    public int? SinglePixelTextureBottom
    {
        get => Get<int?>();
        set => Set(value);
    }

    /// <summary>
    /// The languages the loaded localization files define, for the Language choice; empty without
    /// localization. Set by the plugin; view state, not a project setting.
    /// </summary>
    public IReadOnlyList<string> AvailableLanguages
    {
        get => Get<IReadOnlyList<string>>() ?? Array.Empty<string>();
        set => Set(value);
    }

    /// <summary>
    /// Raised by <see cref="NotifyReloaded"/> after this view model is refilled from the project, so
    /// a view that builds its fields from the members (the WPF property grid) can rebuild them.
    /// </summary>
    public event Action? Reloaded;

    /// <summary>Raised when the user closes the Project Properties tab from its own Close button.</summary>
    public event Action? CloseRequested;

    /// <summary>Tells views the view model was refilled from the project. Called by the plugin.</summary>
    public void NotifyReloaded() => Reloaded?.Invoke();

    /// <summary>Asks the plugin to close the tab.</summary>
    public void RequestClose() => CloseRequested?.Invoke();

    public bool IsUpdatingFromModel { get; private set; }

    /// <summary>The project's font generator, which the Fonts page edits. Not public, or a grid would give it a row.</summary>
    internal FontGeneratorType FontGenerator => gumProject?.FontGenerator ?? FontGeneratorType.KernSmith;

    public void SetFrom(GumProjectSave gumProject)
    {
        IsUpdatingFromModel = true;

        {
            this.gumProject = gumProject;

            ShowOutlines = gumProject.ShowOutlines;
            try
            {
                TextureFilter =  (TextureFilter)Enum.Parse(typeof(TextureFilter),this.gumProject.TextureFilter);
            }
            catch
            {
                TextureFilter = TextureFilter.Point;
            }
            SnapLayoutToWholePixels = gumProject.SnapLayoutToWholePixels;
            UseFontOversampling = gumProject.UseFontOversampling;
            ShowCanvasOutline = gumProject.ShowCanvasOutline;
            ShowCheckerBackground = gumProject.ShowCheckerBackground;

            RestrictToUnitValues = gumProject.RestrictToUnitValues;
            CanvasHeight = gumProject.DefaultCanvasHeight;
            CanvasWidth = gumProject.DefaultCanvasWidth;
            RestrictFileNamesForAndroid = gumProject.RestrictFileNamesForAndroid;

            LocalizationFiles = new List<string>(this.gumProject.LocalizationFiles);
            LanguageIndex = gumProject.CurrentLanguageIndex;
            ShowLocalization = gumProject.ShowLocalizationInGum;

            EngineProfile = gumProject.EngineProfile;

            SinglePixelTextureFile = gumProject.SinglePixelTextureFile;
            SinglePixelTextureLeft = gumProject.SinglePixelTextureLeft;
            SinglePixelTextureRight = gumProject.SinglePixelTextureRight;
            SinglePixelTextureTop = gumProject.SinglePixelTextureTop;
            SinglePixelTextureBottom = gumProject.SinglePixelTextureBottom;
        }

        IsUpdatingFromModel = false;

    }

    public void ApplyToModelObjects()
    {
        // Nothing to apply to until SetFrom has supplied the project.
        if (gumProject is null)
        {
            return;
        }

        this.gumProject.ShowOutlines = ShowOutlines;
        this.gumProject.ShowCanvasOutline = ShowCanvasOutline;
        this.gumProject.ShowCheckerBackground = ShowCheckerBackground;
        GraphicalUiElement.ShowLineRectangles = ShowOutlines;
        GraphicalUiElement.CanvasWidth = CanvasWidth;
        GraphicalUiElement.CanvasHeight = CanvasHeight;


        this.gumProject.TextureFilter = TextureFilter.ToString();
        this.gumProject.SnapLayoutToWholePixels = SnapLayoutToWholePixels;
        this.gumProject.UseFontOversampling = UseFontOversampling;
        this.gumProject.RestrictToUnitValues = RestrictToUnitValues;
        this.gumProject.DefaultCanvasHeight = CanvasHeight;
        this.gumProject.DefaultCanvasWidth = CanvasWidth;
        this.gumProject.RestrictFileNamesForAndroid = RestrictFileNamesForAndroid;

        this.gumProject.LocalizationFiles = new List<string>(LocalizationFiles);
        this.gumProject.CurrentLanguageIndex = LanguageIndex;
        this.gumProject.ShowLocalizationInGum = ShowLocalization;

        this.gumProject.EngineProfile = EngineProfile;

        this.gumProject.SinglePixelTextureFile = SinglePixelTextureFile;
        this.gumProject.SinglePixelTextureTop = SinglePixelTextureTop;
        this.gumProject.SinglePixelTextureBottom = SinglePixelTextureBottom;
        this.gumProject.SinglePixelTextureLeft = SinglePixelTextureLeft;
        this.gumProject.SinglePixelTextureRight = SinglePixelTextureRight;
    }


}
