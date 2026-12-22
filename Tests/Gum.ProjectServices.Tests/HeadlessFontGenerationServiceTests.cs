using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices.FontGeneration;
using Moq;
using RenderingLibrary.Graphics.Fonts;
using Shouldly;
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using ToolsUtilities;

namespace Gum.ProjectServices.Tests;

public class HeadlessFontGenerationServiceTests : BaseTestClass
{
    private readonly HeadlessFontGenerationService _sut;

    public HeadlessFontGenerationServiceTests()
    {
        _sut = new HeadlessFontGenerationService(new NoOpFontFileGenerator());

        // Add font defaults to the Text standard element's Default state so
        // inheritance tests can resolve Font/FontSize via GetValueRecursive.
        StandardElementSave textStandard = Project.StandardElements.First(e => e.Name == "Text");
        StateSave textDefault = textStandard.DefaultState;
        textDefault.Variables.Add(new VariableSave { SetsValue = true, Name = "Font", Value = "Arial" });
        textDefault.Variables.Add(new VariableSave { SetsValue = true, Name = "FontSize", Value = 18 });

        ObjectFinder.Self.GumProjectSave = Project;
    }

    // -------------------------------------------------------------------------
    // Helpers
    // -------------------------------------------------------------------------

    /// <summary>
    /// Creates a state directly under an element (sets ParentContainer), adds it to the
    /// element's States list, and returns it.
    /// </summary>
    private static StateSave AddState(ElementSave element, string name = "Default")
    {
        StateSave state = new StateSave { Name = name };
        state.ParentContainer = element;
        element.States.Add(state);
        return state;
    }

    /// <summary>
    /// Creates a state inside a named category on an element and returns it.
    /// </summary>
    private static StateSave AddCategoryState(ElementSave element, string categoryName, string stateName)
    {
        StateSaveCategory category = element.Categories.FirstOrDefault(c => c.Name == categoryName)
            ?? new StateSaveCategory { Name = categoryName };

        if (!element.Categories.Contains(category))
        {
            element.Categories.Add(category);
        }

        StateSave state = new StateSave { Name = stateName };
        state.ParentContainer = element;
        category.States.Add(state);
        return state;
    }

    /// <summary>
    /// Adds a Text instance named <paramref name="instanceName"/> to <paramref name="element"/>.
    /// </summary>
    private static InstanceSave AddTextInstance(ElementSave element, string instanceName = "Label")
    {
        InstanceSave instance = new InstanceSave { Name = instanceName, BaseType = "Text" };
        element.Instances.Add(instance);
        return instance;
    }

    private static void SetVar(StateSave state, string name, object value)
    {
        state.Variables.Add(new VariableSave { SetsValue = true, Name = name, Value = value });
    }

    // -------------------------------------------------------------------------
    // CollectRequiredFonts — basic collection and deduplication
    // -------------------------------------------------------------------------

    #region CollectRequiredFonts — basic

    [Fact]
    public void CollectRequiredFonts_ShouldReturnEmpty_WhenProjectHasNoElements()
    {
        Dictionary<string, BmfcSave> result = _sut.CollectRequiredFonts(Project, Enumerable.Empty<ElementSave>());

        result.ShouldBeEmpty();
    }

    [Fact]
    public void CollectRequiredFonts_ShouldReturnEmpty_WhenElementHasNoFontVariables()
    {
        ScreenSave screen = new ScreenSave { Name = "EmptyScreen" };
        StateSave state = AddState(screen);
        SetVar(state, "Width", 800);

        Dictionary<string, BmfcSave> result = _sut.CollectRequiredFonts(Project, new[] { screen });

        result.ShouldBeEmpty();
    }

    [Fact]
    public void CollectRequiredFonts_ShouldReturn1Font_WhenDefaultStateHasFontAndSize()
    {
        ScreenSave screen = new ScreenSave { Name = "MainMenu" };
        StateSave state = AddState(screen);
        SetVar(state, "Font", "Arial");
        SetVar(state, "FontSize", 24);

        Dictionary<string, BmfcSave> result = _sut.CollectRequiredFonts(Project, new[] { screen });

        result.ShouldHaveSingleItem();
        BmfcSave font = result.Values.Single();
        font.FontName.ShouldBe("Arial");
        font.FontSize.ShouldBe(24);
    }

    [Fact]
    public void CollectRequiredFonts_ShouldResolvePartialOverride_ViaStandardsInheritance()
    {
        // Forms-Styles shape: a component with a Text-derived instance whose state sets
        // only a subset of font variables. The rest must inherit from the Text standard's
        // default state. Regression guard for the same bug GumProjectDependencyWalker
        // had — both consumers go through FontReferenceCollector now, so this asserts
        // the shared path also handles partial overrides.
        ComponentSave styles = new ComponentSave { Name = "Styles" };
        Project.Components.Add(styles);
        AddTextInstance(styles, "Strong");
        StateSave defaultState = AddState(styles);
        SetVar(defaultState, "Strong.FontSize", 20);
        SetVar(defaultState, "Strong.IsBold", true);

        Dictionary<string, BmfcSave> result = _sut.CollectRequiredFonts(Project, new ElementSave[] { styles });

        string expected = BmfcSave.GetFontCacheFileNameFor(20, "Arial", 0, useFontSmoothing: true, isItalic: false, isBold: true);
        result.Keys.ShouldContain(expected);
    }

    [Fact]
    public void CollectRequiredFonts_ShouldDeduplicate_WhenTwoStatesSpecifySameFontAndSize()
    {
        ScreenSave screen = new ScreenSave { Name = "Screen" };
        StateSave defaultState = AddState(screen, "Default");
        SetVar(defaultState, "Font", "Arial");
        SetVar(defaultState, "FontSize", 18);

        StateSave otherState = AddCategoryState(screen, "SizeCategory", "Large");
        SetVar(otherState, "Font", "Arial");
        SetVar(otherState, "FontSize", 18);

        Dictionary<string, BmfcSave> result = _sut.CollectRequiredFonts(Project, new[] { screen });

        result.ShouldHaveSingleItem();
    }

    [Fact]
    public void CollectRequiredFonts_ShouldDisableObjectFinderCache_SoLaterAdditionsAreVisible()
    {
        // CollectRequiredFonts enables ObjectFinder's cache internally (#4251) to avoid an O(n)
        // linear scan per instance lookup. If it left the cache enabled afterward, a component
        // added to the project post-call would be invisible to GetElementSave, since it would
        // still be resolving against the stale pre-addition snapshot.
        ComponentSave button = new ComponentSave { Name = "Button" };
        Project.Components.Add(button);

        _sut.CollectRequiredFonts(Project, new ElementSave[] { button });

        ComponentSave panel = new ComponentSave { Name = "Panel" };
        Project.Components.Add(panel);

        ObjectFinder.Self.GetElementSave("Panel").ShouldBe(panel);
    }

    [Fact]
    public void CollectRequiredFonts_ShouldReturn2Fonts_WhenTwoStatesHaveDifferentSizes()
    {
        ScreenSave screen = new ScreenSave { Name = "Screen" };
        StateSave defaultState = AddState(screen, "Default");
        SetVar(defaultState, "Font", "Arial");
        SetVar(defaultState, "FontSize", 18);

        StateSave largeState = AddCategoryState(screen, "SizeCategory", "Large");
        SetVar(largeState, "Font", "Arial");
        SetVar(largeState, "FontSize", 32);

        Dictionary<string, BmfcSave> result = _sut.CollectRequiredFonts(Project, new[] { screen });

        result.Count.ShouldBe(2);
        result.Values.ShouldContain(f => f.FontSize == 18);
        result.Values.ShouldContain(f => f.FontSize == 32);
    }

    [Fact]
    public void CollectRequiredFonts_ShouldReturn2Fonts_WhenOutlineThicknessDiffers()
    {
        ScreenSave screen = new ScreenSave { Name = "Screen" };
        StateSave defaultState = AddState(screen, "Default");
        SetVar(defaultState, "Font", "Arial");
        SetVar(defaultState, "FontSize", 24);
        SetVar(defaultState, "OutlineThickness", 0);

        StateSave outlineState = AddCategoryState(screen, "StyleCategory", "Outlined");
        SetVar(outlineState, "Font", "Arial");
        SetVar(outlineState, "FontSize", 24);
        SetVar(outlineState, "OutlineThickness", 2);

        Dictionary<string, BmfcSave> result = _sut.CollectRequiredFonts(Project, new[] { screen });

        result.Count.ShouldBe(2);
        result.Values.ShouldContain(f => f.OutlineThickness == 0);
        result.Values.ShouldContain(f => f.OutlineThickness == 2);
    }

    [Fact]
    public void CollectRequiredFonts_ShouldAccumulateFonts_AcrossMultipleElements()
    {
        ScreenSave screen1 = new ScreenSave { Name = "Screen1" };
        StateSave state1 = AddState(screen1);
        SetVar(state1, "Font", "Arial");
        SetVar(state1, "FontSize", 18);

        ScreenSave screen2 = new ScreenSave { Name = "Screen2" };
        StateSave state2 = AddState(screen2);
        SetVar(state2, "Font", "Verdana");
        SetVar(state2, "FontSize", 24);

        Dictionary<string, BmfcSave> result = _sut.CollectRequiredFonts(Project, new[] { screen1, screen2 });

        result.Count.ShouldBe(2);
        result.Values.ShouldContain(f => f.FontName == "Arial" && f.FontSize == 18);
        result.Values.ShouldContain(f => f.FontName == "Verdana" && f.FontSize == 24);
    }

    #endregion

    #region CollectRequiredFonts — shared cache

    // The tool's error checks and file walk collect the same fonts first; a scan of the unchanged project
    // reuses that collection, and generation then edits its own copies (it resolves FontFile).
    [Fact]
    public void CollectRequiredFonts_ShouldReuseTheSharedCollection_AndReturnCopiesEachTime()
    {
        ScreenSave screen = new ScreenSave { Name = "MainMenu" };
        StateSave state = AddState(screen);
        SetVar(state, "Font", "Fonts/Title.ttf");
        SetVar(state, "FontSize", 24);
        SharedFontReferenceCacheSource source = new SharedFontReferenceCacheSource();
        HeadlessFontGenerationService sut = new HeadlessFontGenerationService(new NoOpFontFileGenerator(), callbacks: null, source);

        Dictionary<string, BmfcSave> first = sut.CollectRequiredFonts(Project, new[] { screen });
        first.Values.Single().FontFile = "/absolute/Fonts/Title.ttf";
        Dictionary<string, BmfcSave> second = sut.CollectRequiredFonts(Project, new[] { screen });

        source.Cache.CollectionCount.ShouldBe(1);
        second.Values.Single().FontFile.ShouldBe("Fonts/Title.ttf");
    }

    // Translated text adds fonts the error checks and file walk never collect.
    [Fact]
    public void CollectRequiredFonts_ShouldNotUseTheSharedCollection_WhenTheProjectIsLocalized()
    {
        string directory = Path.Combine(Path.GetTempPath(), "GumFontShare_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            File.WriteAllText(Path.Combine(directory, "strings.csv"), "id,English\nMENU_PLAY,\"[Font=Verdana]Play[/Font]\"\n");
            Project.FullFileName = Path.Combine(directory, "Project.gumx");
            Project.LocalizationFiles.Add("strings.csv");
            ScreenSave screen = new ScreenSave { Name = "MainMenu" };
            StateSave state = AddState(screen);
            AddTextInstance(screen);
            SetVar(state, "Label.Text", "MENU_PLAY");
            SharedFontReferenceCacheSource source = new SharedFontReferenceCacheSource();
            HeadlessFontGenerationService sut = new HeadlessFontGenerationService(new NoOpFontFileGenerator(), callbacks: null, source);

            Dictionary<string, BmfcSave> result = sut.CollectRequiredFonts(Project, new[] { screen });

            result.Values.ShouldContain(f => f.FontName == "Verdana");
            source.Cache.CollectionCount.ShouldBe(0);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private sealed class SharedFontReferenceCacheSource : IFontReferenceCacheSource
    {
        public Gum.Bundle.FontReferenceCache Cache { get; } = new Gum.Bundle.FontReferenceCache();

        public Gum.Bundle.FontReferenceCache For(GumProjectSave project) => Cache;
    }

    #endregion

    // -------------------------------------------------------------------------
    // CollectRequiredFonts — instance variables
    // -------------------------------------------------------------------------

    #region CollectRequiredFonts — instance variables

    [Fact]
    public void CollectRequiredFonts_ShouldCollectFont_WhenInstanceHasFontAndSizeInComponentState()
    {
        ComponentSave component = new ComponentSave { Name = "HudComponent", BaseType = "Container" };
        StateSave state = AddState(component);
        AddTextInstance(component, "ScoreLabel");

        // Font and FontSize set directly on the instance within this component's state.
        SetVar(state, "ScoreLabel.Font", "Impact");
        SetVar(state, "ScoreLabel.FontSize", 36);

        Dictionary<string, BmfcSave> result = _sut.CollectRequiredFonts(Project, new[] { component });

        result.ShouldHaveSingleItem();
        BmfcSave font = result.Values.Single();
        font.FontName.ShouldBe("Impact");
        font.FontSize.ShouldBe(36);
    }

    [Fact]
    public void CollectRequiredFonts_ShouldCollectBothElementAndInstanceFonts_WhenBothAreSet()
    {
        // A Text-typed element with a font on its own default state...
        ComponentSave component = new ComponentSave { Name = "Panel", BaseType = "Container" };
        StateSave state = AddState(component);
        SetVar(state, "Font", "Arial");
        SetVar(state, "FontSize", 18);

        // ...plus a child Text instance with a different font.
        AddTextInstance(component, "Title");
        SetVar(state, "Title.Font", "Impact");
        SetVar(state, "Title.FontSize", 48);

        Dictionary<string, BmfcSave> result = _sut.CollectRequiredFonts(Project, new[] { component });

        result.Count.ShouldBe(2);
        result.Values.ShouldContain(f => f.FontName == "Arial" && f.FontSize == 18);
        result.Values.ShouldContain(f => f.FontName == "Impact" && f.FontSize == 48);
    }

    [Fact]
    public void CollectRequiredFonts_ShouldReturnEmpty_WhenInstanceHasSizeButNoFont()
    {
        ComponentSave component = new ComponentSave { Name = "Panel", BaseType = "Container" };
        StateSave state = AddState(component);
        // Use a Sprite instance — Sprite has no Font variable in its standard element,
        // so FontSize alone can never produce a font entry.
        component.Instances.Add(new InstanceSave { Name = "Label", BaseType = "Sprite" });

        // Only FontSize — no Font anywhere in the hierarchy — so nothing should be collected.
        SetVar(state, "Label.FontSize", 20);

        Dictionary<string, BmfcSave> result = _sut.CollectRequiredFonts(Project, new[] { component });

        result.ShouldBeEmpty();
    }

    [Fact]
    public void CollectRequiredFonts_ShouldStillCollectFontOfInstanceUntouchedByACategoryState()
    {
        // A category state that overrides one instance says nothing about a sibling instance, so
        // the sibling still resolves its font from the default state. Collection skips (state,
        // instance) pairs the state sets nothing for, and must not lose the sibling's font.
        ComponentSave component = new ComponentSave { Name = "Panel", BaseType = "Container" };
        StateSave defaultState = AddState(component, "Default");
        StateSave largeState = AddCategoryState(component, "SizeCategory", "Large");
        AddTextInstance(component, "Title");
        AddTextInstance(component, "Subtitle");

        SetVar(defaultState, "Title.Font", "Arial");
        SetVar(defaultState, "Title.FontSize", 18);
        SetVar(defaultState, "Subtitle.Font", "Arial");
        SetVar(defaultState, "Subtitle.FontSize", 12);

        // Only Title is touched by the category state.
        SetVar(largeState, "Title.Font", "Arial");
        SetVar(largeState, "Title.FontSize", 32);

        Dictionary<string, BmfcSave> result = _sut.CollectRequiredFonts(Project, new[] { component });

        result.Count.ShouldBe(3);
        result.Values.ShouldContain(f => f.FontSize == 18);
        result.Values.ShouldContain(f => f.FontSize == 12);
        result.Values.ShouldContain(f => f.FontSize == 32);
    }

    [Fact]
    public void CollectRequiredFonts_ShouldReturn2Fonts_WhenInstanceHasDifferentSizePerCategoryState()
    {
        ComponentSave component = new ComponentSave { Name = "Panel", BaseType = "Container" };
        StateSave defaultState = AddState(component, "Default");
        StateSave largeState = AddCategoryState(component, "SizeCategory", "Large");
        AddTextInstance(component, "Label");

        SetVar(defaultState, "Label.Font", "Arial");
        SetVar(defaultState, "Label.FontSize", 18);

        SetVar(largeState, "Label.Font", "Arial");
        SetVar(largeState, "Label.FontSize", 32);

        Dictionary<string, BmfcSave> result = _sut.CollectRequiredFonts(Project, new[] { component });

        result.Count.ShouldBe(2);
        result.Values.ShouldContain(f => f.FontSize == 18);
        result.Values.ShouldContain(f => f.FontSize == 32);
    }

    #endregion

    // -------------------------------------------------------------------------
    // CollectRequiredFonts — inheritance from Text standard element
    // -------------------------------------------------------------------------

    #region CollectRequiredFonts — inheritance

    [Fact]
    public void CollectRequiredFonts_ShouldInheritFont_WhenInstanceFontNotSetInComponentState()
    {
        // The component's state only sets FontSize on the instance.
        // Font should fall through to the Text standard element's default ("Arial").
        ComponentSave component = new ComponentSave { Name = "HudPanel", BaseType = "Container" };
        StateSave state = AddState(component);
        AddTextInstance(component, "Label");

        SetVar(state, "Label.FontSize", 24);
        // Note: "Label.Font" is intentionally not set — should resolve to "Arial" from Text standard.

        Project.Components.Add(component);

        Dictionary<string, BmfcSave> result = _sut.CollectRequiredFonts(Project, new[] { component });

        result.ShouldHaveSingleItem();
        BmfcSave font = result.Values.Single();
        font.FontName.ShouldBe("Arial");
        font.FontSize.ShouldBe(24);
    }

    [Fact]
    public void CollectRequiredFonts_ShouldInheritFontSize_WhenInstanceFontSizeNotSetInComponentState()
    {
        // The component's state only sets Font on the instance.
        // FontSize should fall through to the Text standard element's default (18).
        ComponentSave component = new ComponentSave { Name = "HudPanel", BaseType = "Container" };
        StateSave state = AddState(component);
        AddTextInstance(component, "Label");

        SetVar(state, "Label.Font", "Verdana");
        // Note: "Label.FontSize" is intentionally not set — should resolve to 18 from Text standard.

        Project.Components.Add(component);

        Dictionary<string, BmfcSave> result = _sut.CollectRequiredFonts(Project, new[] { component });

        result.ShouldHaveSingleItem();
        BmfcSave font = result.Values.Single();
        font.FontName.ShouldBe("Verdana");
        font.FontSize.ShouldBe(18);
    }

    [Fact]
    public void CollectRequiredFonts_ShouldReturnEmpty_WhenInstanceHasNoOverridesAndTextStandardHasNoFont()
    {
        // Replace the Text standard with one that has NO font variables.
        Project.StandardElements.Clear();
        StandardElementSave emptyText = new StandardElementSave { Name = "Text" };
        StateSave emptyDefault = new StateSave { Name = "Default" };
        emptyDefault.ParentContainer = emptyText;
        emptyText.States.Add(emptyDefault);
        Project.StandardElements.Add(emptyText);
        ObjectFinder.Self.GumProjectSave = Project;

        ComponentSave component = new ComponentSave { Name = "Panel", BaseType = "Container" };
        AddState(component);
        AddTextInstance(component, "Label");
        Project.Components.Add(component);

        Dictionary<string, BmfcSave> result = _sut.CollectRequiredFonts(Project, new[] { component });

        result.ShouldBeEmpty();
    }

    [Fact]
    public void CollectRequiredFonts_ShouldProduceDifferentFonts_WhenCategoryStateOverridesFontSizeWithInheritedFont()
    {
        // Default state: instance FontSize=18 (Font inherited as "Arial" from Text standard).
        // Category state: instance FontSize=36 (Font still inherited as "Arial").
        // Both fonts should be collected — Arial@18 and Arial@36.
        ComponentSave component = new ComponentSave { Name = "Panel", BaseType = "Container" };
        StateSave defaultState = AddState(component, "Default");
        StateSave largeState = AddCategoryState(component, "SizeCategory", "Large");
        AddTextInstance(component, "Label");

        SetVar(defaultState, "Label.FontSize", 18);
        SetVar(largeState, "Label.FontSize", 36);

        Project.Components.Add(component);

        Dictionary<string, BmfcSave> result = _sut.CollectRequiredFonts(Project, new[] { component });

        result.Count.ShouldBe(2);
        result.Values.ShouldContain(f => f.FontName == "Arial" && f.FontSize == 18);
        result.Values.ShouldContain(f => f.FontName == "Arial" && f.FontSize == 36);
    }

    #endregion

    // -------------------------------------------------------------------------
    // CollectRequiredFonts — component hierarchy (nested Text instances)
    // -------------------------------------------------------------------------

    #region CollectRequiredFonts — component hierarchy

    [Fact]
    public void CollectRequiredFonts_ShouldCollectFontsFromNestedTextInComponent_WhenScreenHasComponentInstance()
    {
        // Component "MyButton" has a Text instance "Label" with Font="Courier", FontSize=18.
        // Screen has an instance of MyButton.
        // CollectRequiredFonts on the screen should find the Courier@18 font.
        ComponentSave component = new ComponentSave { Name = "MyButton", BaseType = "Container" };
        StateSave componentState = AddState(component, "Default");
        AddTextInstance(component, "Label");
        SetVar(componentState, "Label.Font", "Courier");
        SetVar(componentState, "Label.FontSize", 18);
        Project.Components.Add(component);

        ScreenSave screen = new ScreenSave { Name = "MainScreen" };
        StateSave screenState = AddState(screen, "Default");
        screen.Instances.Add(new InstanceSave { Name = "ButtonInstance", BaseType = "MyButton" });
        Project.Screens.Add(screen);

        Dictionary<string, BmfcSave> result = _sut.CollectRequiredFonts(Project, new[] { screen });

        result.Values.ShouldContain(f => f.FontName == "Courier" && f.FontSize == 18);
    }

    [Fact]
    public void CollectRequiredFonts_ShouldResolveExposedFontSize_WhenScreenOverridesIt()
    {
        // Component "MyButton" has Text "Label" with Font="Courier", FontSize=18.
        // Component exposes Label.FontSize as "FontSize".
        // Screen instance overrides FontSize to 36.
        // Should collect Courier@36 (not just Courier@18).
        ComponentSave component = new ComponentSave { Name = "MyButton", BaseType = "Container" };
        StateSave componentState = AddState(component, "Default");
        AddTextInstance(component, "Label");
        SetVar(componentState, "Label.Font", "Courier");
        SetVar(componentState, "Label.FontSize", 18);
        componentState.Variables.Add(new VariableSave
        {
            SetsValue = true,
            Name = "Label.FontSize",
            Value = 18,
            ExposedAsName = "FontSize"
        });
        Project.Components.Add(component);

        ScreenSave screen = new ScreenSave { Name = "MainScreen" };
        StateSave screenState = AddState(screen, "Default");
        screen.Instances.Add(new InstanceSave { Name = "ButtonInstance", BaseType = "MyButton" });
        SetVar(screenState, "ButtonInstance.FontSize", 36);
        Project.Screens.Add(screen);

        Dictionary<string, BmfcSave> result = _sut.CollectRequiredFonts(Project, new[] { screen });

        result.Values.ShouldContain(f => f.FontName == "Courier" && f.FontSize == 36);
    }

    [Fact]
    public void CollectRequiredFonts_ShouldCollectAllSizes_WhenMultipleInstancesOverrideFontSize()
    {
        // Component "MyButton" has Text "Label" with Font="Courier", FontSize=18, exposes FontSize.
        // Screen has 3 instances with different FontSize overrides: 12, 24, 36.
        // Should collect Courier@12, Courier@24, and Courier@36.
        ComponentSave component = new ComponentSave { Name = "MyButton", BaseType = "Container" };
        StateSave componentState = AddState(component, "Default");
        AddTextInstance(component, "Label");
        SetVar(componentState, "Label.Font", "Courier");
        SetVar(componentState, "Label.FontSize", 18);
        componentState.Variables.Add(new VariableSave
        {
            SetsValue = true,
            Name = "Label.FontSize",
            Value = 18,
            ExposedAsName = "FontSize"
        });
        Project.Components.Add(component);

        ScreenSave screen = new ScreenSave { Name = "MainScreen" };
        StateSave screenState = AddState(screen, "Default");
        screen.Instances.Add(new InstanceSave { Name = "Button1", BaseType = "MyButton" });
        screen.Instances.Add(new InstanceSave { Name = "Button2", BaseType = "MyButton" });
        screen.Instances.Add(new InstanceSave { Name = "Button3", BaseType = "MyButton" });
        SetVar(screenState, "Button1.FontSize", 12);
        SetVar(screenState, "Button2.FontSize", 24);
        SetVar(screenState, "Button3.FontSize", 36);
        Project.Screens.Add(screen);

        Dictionary<string, BmfcSave> result = _sut.CollectRequiredFonts(Project, new[] { screen });

        result.Values.ShouldContain(f => f.FontName == "Courier" && f.FontSize == 12);
        result.Values.ShouldContain(f => f.FontName == "Courier" && f.FontSize == 24);
        result.Values.ShouldContain(f => f.FontName == "Courier" && f.FontSize == 36);
    }

    [Fact]
    public void CollectRequiredFonts_ShouldResolveFontFromComponent_WhenScreenDoesNotOverrideFont()
    {
        // Component "MyButton" has Text "Label" with Font="Verdana", FontSize=18, exposes FontSize.
        // Screen overrides FontSize=24 but NOT Font.
        // Should collect Verdana@24 (Font resolved from component, FontSize from screen override).
        ComponentSave component = new ComponentSave { Name = "MyButton", BaseType = "Container" };
        StateSave componentState = AddState(component, "Default");
        AddTextInstance(component, "Label");
        SetVar(componentState, "Label.Font", "Verdana");
        SetVar(componentState, "Label.FontSize", 18);
        componentState.Variables.Add(new VariableSave
        {
            SetsValue = true,
            Name = "Label.FontSize",
            Value = 18,
            ExposedAsName = "FontSize"
        });
        Project.Components.Add(component);

        ScreenSave screen = new ScreenSave { Name = "MainScreen" };
        StateSave screenState = AddState(screen, "Default");
        screen.Instances.Add(new InstanceSave { Name = "ButtonInstance", BaseType = "MyButton" });
        SetVar(screenState, "ButtonInstance.FontSize", 24);
        Project.Screens.Add(screen);

        Dictionary<string, BmfcSave> result = _sut.CollectRequiredFonts(Project, new[] { screen });

        result.Values.ShouldContain(f => f.FontName == "Verdana" && f.FontSize == 24);
    }

    [Fact]
    public void CollectRequiredFonts_ShouldSetFontFile_WhenNestedTextInComponentUsesTtfPath()
    {
        // Component "MyButton" has a Text instance "Label" with Font="Fonts/Custom.ttf" - a
        // bundled .ttf file reference, not a system font family name (#4255's Bubblegum bug is
        // exactly this shape: a themed control's nested TextInstance.Font pointing at a bundled
        // .ttf). Screen has an instance of MyButton, so collection goes through the nested-Text
        // resolution path (TryGetBmfcSaveFromStack), not the direct-instance path (BuildBmfcSave).
        // Both paths must treat a .ttf Font value as a file reference: FontFile set (so the
        // generator loads the file instead of doing a system-font lookup) and FontName reduced to
        // the bare name (matching BuildBmfcSave's behavior for a direct instance).
        ComponentSave component = new ComponentSave { Name = "MyButton", BaseType = "Container" };
        StateSave componentState = AddState(component, "Default");
        AddTextInstance(component, "Label");
        SetVar(componentState, "Label.Font", "Fonts/Custom.ttf");
        SetVar(componentState, "Label.FontSize", 18);
        Project.Components.Add(component);

        ScreenSave screen = new ScreenSave { Name = "MainScreen" };
        StateSave screenState = AddState(screen, "Default");
        screen.Instances.Add(new InstanceSave { Name = "ButtonInstance", BaseType = "MyButton" });
        Project.Screens.Add(screen);

        Dictionary<string, BmfcSave> result = _sut.CollectRequiredFonts(Project, new[] { screen });

        result.Values.ShouldContain(f => f.FontName == "Custom" && f.FontFile == "Fonts/Custom.ttf");
    }

    #endregion

    // -------------------------------------------------------------------------
    // CollectRequiredFonts — variable references
    // -------------------------------------------------------------------------

    #region CollectRequiredFonts — variable references

    [Fact]
    public void CollectRequiredFonts_ShouldCollectBothFonts_WhenVariableReferenceChangesFontAcrossInstances()
    {
        ComponentSave component = new ComponentSave { Name = "Panel", BaseType = "Container" };
        StateSave state = AddState(component);
        AddTextInstance(component, "HeaderText");
        AddTextInstance(component, "BodyText");

        SetVar(state, "HeaderText.Font", "Impact");
        SetVar(state, "HeaderText.FontSize", 24);
        SetVar(state, "BodyText.Font", "Impact"); // hard value from reference
        SetVar(state, "BodyText.FontSize", 18);

        VariableListSave<string> variableReferences = new VariableListSave<string>
        {
            Name = "BodyText.VariableReferences",
            Type = "string"
        };
        variableReferences.ValueAsIList.Add("Font = HeaderText.Font");
        state.VariableLists.Add(variableReferences);

        Dictionary<string, BmfcSave> result = _sut.CollectRequiredFonts(Project, new[] { component });

        result.Values.ShouldContain(f => f.FontName == "Impact" && f.FontSize == 24);
        result.Values.ShouldContain(f => f.FontName == "Impact" && f.FontSize == 18);
    }

    [Fact]
    public void CollectRequiredFonts_ShouldCollectFont_WhenFontSizeSetViaVariableReferenceWithHardValue()
    {
        ComponentSave component = new ComponentSave { Name = "Panel", BaseType = "Container" };
        StateSave state = AddState(component);
        AddTextInstance(component, "HeaderText");
        AddTextInstance(component, "BodyText");

        SetVar(state, "HeaderText.Font", "Arial");
        SetVar(state, "HeaderText.FontSize", 24);
        SetVar(state, "BodyText.Font", "Arial");
        SetVar(state, "BodyText.FontSize", 24); // hard value written by tool when reference was applied

        VariableListSave<string> variableReferences = new VariableListSave<string>
        {
            Name = "BodyText.VariableReferences",
            Type = "string"
        };
        variableReferences.ValueAsIList.Add("FontSize = HeaderText.FontSize");
        state.VariableLists.Add(variableReferences);

        Dictionary<string, BmfcSave> result = _sut.CollectRequiredFonts(Project, new[] { component });

        result.Values.ShouldContain(f => f.FontName == "Arial" && f.FontSize == 24);
    }

    [Fact]
    public void CollectRequiredFonts_ShouldResolveFontSizeFromVariableReference_WhenHardValueNotPresent()
    {
        // BodyText has a variable reference "FontSize = HeaderText.FontSize" but no hard
        // FontSize value. CollectRequiredFonts should resolve the reference and collect
        // Arial@36 for both instances (not Arial@18 from Text standard inheritance).
        ComponentSave component = new ComponentSave { Name = "Panel", BaseType = "Container" };
        StateSave state = AddState(component);
        AddTextInstance(component, "HeaderText");
        AddTextInstance(component, "BodyText");

        SetVar(state, "HeaderText.Font", "Arial");
        SetVar(state, "HeaderText.FontSize", 36);
        SetVar(state, "BodyText.Font", "Arial");
        // Note: BodyText.FontSize is intentionally NOT set — simulates a fresh load
        // where the variable reference has not yet been applied as a hard value.

        VariableListSave<string> variableReferences = new VariableListSave<string>
        {
            Name = "BodyText.VariableReferences",
            Type = "string"
        };
        variableReferences.ValueAsIList.Add("FontSize = HeaderText.FontSize");
        state.VariableLists.Add(variableReferences);

        Project.Components.Add(component);

        Dictionary<string, BmfcSave> result = _sut.CollectRequiredFonts(Project, new[] { component });

        // Both instances should resolve to Arial@36. BodyText's FontSize should come
        // from the variable reference to HeaderText.FontSize, not from Text standard
        // element inheritance (which would give 18).
        result.ShouldHaveSingleItem();
        BmfcSave font = result.Values.Single();
        font.FontName.ShouldBe("Arial");
        font.FontSize.ShouldBe(36);
    }

    [Fact]
    public void CollectRequiredFonts_ShouldCollectBothBranches_WhenFontSetViaConditionalVariableReference()
    {
        // A locale-style ternary: "Font = IsLocaleZh ? "NotoSansCJK" : "Arial"". Only the
        // false branch is active at collection time, but both must be pregenerated - see #4042.
        // GumExpressionService.Initialize() sets process-wide static delegates
        // (ElementSaveExtensions.CustomEvaluateExpression*); reset them afterward so this test
        // doesn't leak Roslyn evaluation into other tests in this class.
        Gum.Expressions.GumExpressionService.Initialize();
        try
        {
            ComponentSave component = new ComponentSave { Name = "Panel", BaseType = "Container" };
            StateSave state = AddState(component);
            AddTextInstance(component, "Label");

            SetVar(state, "IsLocaleZh", false);
            // Type = "string" mirrors what the tool's own VariableReferences apply path
            // authors - EvaluatedSyntax.CastTo needs a concrete desired type to resolve the
            // ternary's string branches (see ApplyVariableReferencesElementSaveTests for the
            // same pattern).
            state.Variables.Add(new VariableSave { SetsValue = true, Name = "Label.Font", Value = "Arial", Type = "string" });
            SetVar(state, "Label.FontSize", 24); // hard value baked in by the currently-false condition

            VariableListSave<string> variableReferences = new VariableListSave<string>
            {
                Name = "Label.VariableReferences",
                Type = "string"
            };
            variableReferences.ValueAsIList.Add("Font = IsLocaleZh ? \"NotoSansCJK\" : \"Arial\"");
            state.VariableLists.Add(variableReferences);

            Project.Components.Add(component);

            Dictionary<string, BmfcSave> result = _sut.CollectRequiredFonts(Project, new[] { component });

            result.Values.ShouldContain(f => f.FontName == "Arial" && f.FontSize == 24);
            result.Values.ShouldContain(f => f.FontName == "NotoSansCJK" && f.FontSize == 24);
        }
        finally
        {
            GumRuntime.ElementSaveExtensions.ClearRegistrations();
        }
    }

    [Fact]
    public void CollectRequiredFonts_ShouldCollectBothCustomTtfBranches_WhenCustomFontFileSetViaConditionalVariableReference()
    {
        // UseCustomFont makes CustomFontFile the font's identity, so a ternary on it is as
        // branch-worthy as one on Font. See the Font-branch test above for the Initialize/reset
        // pattern.
        Gum.Expressions.GumExpressionService.Initialize();
        try
        {
            ComponentSave component = new ComponentSave { Name = "Panel", BaseType = "Container" };
            StateSave state = AddState(component);
            AddTextInstance(component, "Label");

            SetVar(state, "IsLocaleZh", false);
            SetVar(state, "Label.UseCustomFont", true);
            state.Variables.Add(new VariableSave
            {
                SetsValue = true,
                Name = "Label.CustomFontFile",
                Value = "Latin.ttf",
                Type = "string"
            });

            VariableListSave<string> variableReferences = new VariableListSave<string>
            {
                Name = "Label.VariableReferences",
                Type = "string"
            };
            variableReferences.ValueAsIList.Add("CustomFontFile = IsLocaleZh ? \"Cjk.ttf\" : \"Latin.ttf\"");
            state.VariableLists.Add(variableReferences);

            Project.Components.Add(component);

            Dictionary<string, BmfcSave> result = _sut.CollectRequiredFonts(Project, new[] { component });

            result.Values.ShouldContain(f => f.FontFile == "Latin.ttf");
            result.Values.ShouldContain(f => f.FontFile == "Cjk.ttf");
            result.Values.ShouldNotContain(f => f.FontName == "Arial");
        }
        finally
        {
            GumRuntime.ElementSaveExtensions.ClearRegistrations();
        }
    }

    #endregion

    // -------------------------------------------------------------------------
    // CreateFontIfNecessary
    // -------------------------------------------------------------------------

    #region CreateFontIfNecessary

    [Fact]
    public void CreateFontIfNecessary_ShouldThrowPlatformNotSupportedException_WhenNotWindows()
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            return;
        }

        // The platform gate lives in BmFontExeFileGenerator, not the service itself, so this
        // test wires a service with the real generator (the shared _sut uses NoOpFontFileGenerator,
        // which never throws). CreateFontIfNecessary surfaces the fault through Task.Result, which
        // wraps it in an AggregateException — unwrap to confirm it is the platform gate.
        HeadlessFontGenerationService service =
            new HeadlessFontGenerationService(new BmFontExeFileGenerator());

        BmfcSave bmfcSave = new BmfcSave();
        bmfcSave.FontName = "Arial";
        bmfcSave.FontSize = 24;

        AggregateException exception = Should.Throw<AggregateException>(
            () => service.CreateFontIfNecessary(bmfcSave, projectDirectory: "/tmp/test", autoSizeFontOutputs: false));

        exception.GetBaseException().ShouldBeOfType<PlatformNotSupportedException>();
    }

    #endregion

    // -------------------------------------------------------------------------
    // Size estimation gating (IFontFileGenerator.RequiresSizeEstimation)
    // -------------------------------------------------------------------------

    #region Size estimation gating

    [Fact]
    public void CreateFontIfNecessary_ShouldEstimateSize_WhenGeneratorRequiresSizeEstimation()
    {
        HeadlessFontGenerationService service =
            new HeadlessFontGenerationService(new NoOpFontFileGenerator { RequiresSizeEstimation = true });

        BmfcSave bmfcSave = new BmfcSave();
        bmfcSave.FontName = "Arial";
        bmfcSave.FontSize = 48;

        service.CreateFontIfNecessary(bmfcSave, projectDirectory: "/tmp/test", autoSizeFontOutputs: false);

        bmfcSave.OutputWidth.ShouldBe(1024);
    }

    [Fact]
    public void CreateFontIfNecessary_ShouldNotEstimateSize_WhenGeneratorDoesNotRequireSizeEstimation()
    {
        HeadlessFontGenerationService service =
            new HeadlessFontGenerationService(new NoOpFontFileGenerator { RequiresSizeEstimation = false });

        BmfcSave bmfcSave = new BmfcSave();
        bmfcSave.FontName = "Arial";
        bmfcSave.FontSize = 48;
        bmfcSave.OutputWidth = 999;
        bmfcSave.OutputHeight = 999;

        service.CreateFontIfNecessary(bmfcSave, projectDirectory: "/tmp/test", autoSizeFontOutputs: false);

        bmfcSave.OutputWidth.ShouldBe(999);
        bmfcSave.OutputHeight.ShouldBe(999);
    }

    #endregion

    // -------------------------------------------------------------------------
    // Failure cooldown cache (#4254)
    // -------------------------------------------------------------------------

    #region Concurrent generation (#4799)

    [Fact]
    public async Task CreateAllMissingFontFiles_ShouldGenerateEachFontOnce_WhenTwoPassesOverlap()
    {
        BlockingFontFileGenerator generator = new();
        HeadlessFontGenerationService service = new(generator);

        ScreenSave screen = new() { Name = "Screen" };
        StateSave state = AddState(screen);
        SetVar(state, "Font", "Nunito-Regular");
        SetVar(state, "FontSize", 14);
        Project.Screens.Add(screen);

        Task<int> firstPass = service.CreateAllMissingFontFiles(Project, "/tmp/test");
        await generator.Started.Task;
        Task<int> secondPass = service.CreateAllMissingFontFiles(Project, "/tmp/test");
        generator.Release.SetResult();
        await Task.WhenAll(firstPass, secondPass);

        generator.GeneratedFntPaths.Count(path => path.Contains("Nunito-Regular")).ShouldBe(1);
    }

    [Fact]
    public async Task CreateAllMissingFontFiles_ShouldResolveBackslashFontFileToNativePath()
    {
        // A project saved on Windows can store a .ttf Font value with backslashes. On macOS/Linux
        // a backslash is a file-name character, so the generator must get a native path.
        ControllableFontFileGenerator generator = new();
        HeadlessFontGenerationService service = new(generator);
        string projectDirectory = Path.Combine(Path.GetTempPath(), "GumFontPathTests_" + Guid.NewGuid().ToString("N"));

        ScreenSave screen = new() { Name = "Screen" };
        StateSave state = AddState(screen);
        SetVar(state, "Font", "Fonts\\Custom.ttf");
        SetVar(state, "FontSize", 14);
        Project.Screens.Add(screen);

        await service.CreateAllMissingFontFiles(Project, projectDirectory);

        generator.FontFiles.ShouldContain(Path.Combine(projectDirectory, "Fonts", "Custom.ttf"));
    }

    [Fact]
    public async Task CreateAllMissingFontFiles_ShouldNameAFontFileFromThePathAsTyped_NotFromWhereTheProjectLives()
    {
        // The service resolves the font file to an absolute path for the generator. The cache name's
        // path hash must still come from the path the Text typed (#6007), or the same project generates
        // different file names on every machine and the runtime never finds them.
        Project.Version = GumProjectSave.NativeVersion;
        ControllableFontFileGenerator generator = new();
        HeadlessFontGenerationService service = new(generator);

        ScreenSave screen = new() { Name = "Screen" };
        StateSave state = AddState(screen);
        SetVar(state, "Font", "Fonts\\Custom.ttf");
        SetVar(state, "FontSize", 14);
        Project.Screens.Add(screen);

        string firstDirectory = Path.Combine(Path.GetTempPath(), "GumFontHashA_" + Guid.NewGuid().ToString("N"));
        string secondDirectory = Path.Combine(Path.GetTempPath(), "GumFontHashB_" + Guid.NewGuid().ToString("N"));
        await service.CreateAllMissingFontFiles(Project, firstDirectory);
        await service.CreateAllMissingFontFiles(Project, secondDirectory, forceRecreate: true);

        string expectedFileName = Path.GetFileName(BmfcSave.GetFontCacheFileNameFor(
            14, "Custom", 0, useFontSmoothing: true, fontFilePath: "Fonts\\Custom.ttf", includePathHash: true));
        generator.GeneratedFntPaths
            .Select(path => Path.GetFileName(path)!)
            .Where(name => name.Contains("Custom_ttf"))
            .Distinct()
            .ShouldBe(new[] { expectedFileName });
    }

    [Fact]
    public async Task CreateAllMissingFontFiles_ShouldGenerateExtraFont_WhenNoElementUsesIt()
    {
        ControllableFontFileGenerator generator = new();
        HeadlessFontGenerationService service = new(generator);
        ExtraFontRequest extra = new("Nunito-Regular", 24, IsBold: true, IsItalic: true, OutlineThickness: 2);

        await service.CreateAllMissingFontFiles(Project, "/tmp/test", new[] { extra });

        string expectedFileName = BmfcSave.GetFontCacheFileNameFor(
            24, "Nunito-Regular", 2, useFontSmoothing: true, isItalic: true, isBold: true);
        generator.GeneratedFntPaths
            .Select(path => Path.GetFileName(path.Replace('\\', '/')))
            .ShouldContain(Path.GetFileName(expectedFileName));
    }

    [Fact]
    public async Task CreateAllMissingFontFiles_ShouldGenerateFontOnce_WhenExtraFontIsAlsoUsedByAnElement()
    {
        ControllableFontFileGenerator generator = new();
        HeadlessFontGenerationService service = new(generator);

        ScreenSave screen = new() { Name = "Screen" };
        StateSave state = AddState(screen);
        SetVar(state, "Font", "Nunito-Regular");
        SetVar(state, "FontSize", 14);
        Project.Screens.Add(screen);

        ExtraFontRequest sameAsUsed = new("Nunito-Regular", 14);
        await service.CreateAllMissingFontFiles(Project, "/tmp/test", new[] { sameAsUsed });

        generator.GeneratedFntPaths.Count(path => path.Contains("Font14Nunito-Regular.fnt")).ShouldBe(1);
    }

    [Fact]
    public async Task CreateAllMissingFontFiles_ShouldNameExtraFontFileFromThePathAsTyped_AndGiveGeneratorAnAbsolutePath()
    {
        Project.Version = GumProjectSave.NativeVersion;
        ControllableFontFileGenerator generator = new();
        HeadlessFontGenerationService service = new(generator);
        string projectDirectory = Path.Combine(Path.GetTempPath(), "GumExtraFontTests_" + Guid.NewGuid().ToString("N"));
        ExtraFontRequest extra = new("Fonts/Custom.ttf", 20);

        await service.CreateAllMissingFontFiles(Project, projectDirectory, new[] { extra });

        string expectedFileName = Path.GetFileName(BmfcSave.GetFontCacheFileNameFor(
            20, "Custom", 0, useFontSmoothing: true, fontFilePath: "Fonts/Custom.ttf", includePathHash: true));
        generator.GeneratedFntPaths.Select(path => Path.GetFileName(path)!).ShouldContain(expectedFileName);
        generator.FontFiles.ShouldContain(Path.Combine(projectDirectory, "Fonts", "Custom.ttf"));
    }

    [Fact]
    public async Task CreateAllMissingFontFiles_ShouldReturnNumberOfFontsGenerated()
    {
        ControllableFontFileGenerator generator = new();
        HeadlessFontGenerationService service = new(generator);

        ScreenSave screen = new() { Name = "Screen" };
        StateSave state = AddState(screen);
        SetVar(state, "Font", "Nunito-Regular");
        SetVar(state, "FontSize", 14);
        Project.Screens.Add(screen);

        int generatedCount = await service.CreateAllMissingFontFiles(Project, "/tmp/test");

        generatedCount.ShouldBe(generator.GenerateFontCallCount);
        generatedCount.ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task CreateFontIfNecessary_ShouldGenerateAgain_WhenEarlierGenerationOfTheSameFontHasFinished()
    {
        BlockingFontFileGenerator generator = new();
        HeadlessFontGenerationService service = new(generator);

        ScreenSave screen = new() { Name = "Screen" };
        StateSave state = AddState(screen);
        SetVar(state, "Font", "Nunito-Regular");
        SetVar(state, "FontSize", 14);
        Project.Screens.Add(screen);

        Task<int> bulkPass = service.CreateAllMissingFontFiles(Project, "/tmp/test");
        generator.Release.SetResult();
        await bulkPass;

        // The fake generator writes nothing to disk, so a later request must generate for real
        // rather than being treated as still in flight.
        BmfcSave sameFont = new() { FontName = "Nunito-Regular", FontSize = 14 };
        FontFileStatus status = service.CreateFontIfNecessary(sameFont, projectDirectory: "/tmp/test", autoSizeFontOutputs: false);

        status.ShouldBe(FontFileStatus.Ready);
        generator.GeneratedFntPaths.Count(path => path.Contains("Nunito-Regular")).ShouldBe(2);
    }

    [Fact]
    public async Task CreateFontIfNecessary_ShouldReportGenerating_WhenBulkPassIsAlreadyGeneratingTheSameFont()
    {
        // The wireframe resolves fonts synchronously on the UI thread while the load-time bulk pass
        // generates on background tasks. The sync request must neither start a second generation
        // of the same file nor block on the in-flight one (its continuations need the UI thread).
        BlockingFontFileGenerator generator = new();
        HeadlessFontGenerationService service = new(generator);

        ScreenSave screen = new() { Name = "Screen" };
        StateSave state = AddState(screen);
        SetVar(state, "Font", "Nunito-Regular");
        SetVar(state, "FontSize", 14);
        Project.Screens.Add(screen);

        Task<int> bulkPass = service.CreateAllMissingFontFiles(Project, "/tmp/test");
        await generator.Started.Task;

        BmfcSave sameFont = new() { FontName = "Nunito-Regular", FontSize = 14 };
        FontFileStatus status = service.CreateFontIfNecessary(sameFont, projectDirectory: "/tmp/test", autoSizeFontOutputs: false);

        generator.Release.SetResult();
        await bulkPass;

        status.ShouldBe(FontFileStatus.Generating);
        generator.GeneratedFntPaths.Count(path => path.Contains("Nunito-Regular")).ShouldBe(1);
    }

    #endregion

    #region Failure cooldown cache

    [Fact]
    public void CreateFontIfNecessary_ShouldNotRetryGeneration_WhenPreviousAttemptFailedWithinCooldown()
    {
        ControllableFontFileGenerator generator = new() { ShouldFail = true };
        HeadlessFontGenerationService service = new(generator);

        BmfcSave bmfcSave = new() { FontName = "Nunito-Regular", FontSize = 14 };

        service.CreateFontIfNecessary(bmfcSave, projectDirectory: "/tmp/test", autoSizeFontOutputs: false);
        FontFileStatus second = service.CreateFontIfNecessary(bmfcSave, projectDirectory: "/tmp/test", autoSizeFontOutputs: false);

        generator.GenerateFontCallCount.ShouldBe(1);
        second.ShouldBe(FontFileStatus.Failed);
    }

    [Fact]
    public void CreateFontIfNecessary_ShouldRetryGeneration_WhenCooldownHasElapsed()
    {
        ControllableFontFileGenerator generator = new() { ShouldFail = true };
        TestableHeadlessFontGenerationService service = new(generator);

        BmfcSave bmfcSave = new() { FontName = "Nunito-Regular", FontSize = 14 };

        service.CreateFontIfNecessary(bmfcSave, projectDirectory: "/tmp/test", autoSizeFontOutputs: false);
        service.UtcNowOverride += TestableHeadlessFontGenerationService.FailureCooldownForTests + TimeSpan.FromSeconds(1);
        service.CreateFontIfNecessary(bmfcSave, projectDirectory: "/tmp/test", autoSizeFontOutputs: false);

        generator.GenerateFontCallCount.ShouldBe(2);
    }

    // Clearing the font files for another generator must not leave out a font the old generator failed on.
    [Fact]
    public void CreateFontIfNecessary_ShouldRetryAtOnce_AfterForgetFailedFonts()
    {
        ControllableFontFileGenerator generator = new() { ShouldFail = true };
        HeadlessFontGenerationService service = new(generator);
        BmfcSave bmfcSave = new() { FontName = "Nunito-Regular", FontSize = 14 };
        service.CreateFontIfNecessary(bmfcSave, projectDirectory: "/tmp/test", autoSizeFontOutputs: false);

        service.ForgetFailedFonts();
        service.CreateFontIfNecessary(bmfcSave, projectDirectory: "/tmp/test", autoSizeFontOutputs: false);

        generator.GenerateFontCallCount.ShouldBe(2);
    }

    // The old generator can still be working on a font when the user switches to another one.
    [Fact]
    public async Task CreateFontIfNecessary_ShouldRetryAtOnce_WhenAGenerationFailsAfterForgetFailedFonts()
    {
        TaskCompletionSource<GeneralResponse> running = new();
        Mock<IFontFileGenerator> generator = new();
        generator.Setup(item => item.GenerateFont(It.IsAny<BmfcSave>(), It.IsAny<string>(), true)).Returns(running.Task);
        generator.Setup(item => item.GenerateFont(It.IsAny<BmfcSave>(), It.IsAny<string>(), false)).ReturnsAsync(GeneralResponse.SuccessfulResponse);
        HeadlessFontGenerationService service = new(generator.Object);
        ScreenSave screen = new() { Name = "Screen" };
        StateSave state = AddState(screen);
        SetVar(state, "Font", "Nunito-Regular");
        SetVar(state, "FontSize", 14);
        Project.Screens.Add(screen);
        Task<int> oldGeneration = service.CreateAllMissingFontFiles(Project, "/tmp/test/");

        service.ForgetFailedFonts();
        running.SetResult(GeneralResponse.UnsuccessfulWith("the old generator cannot make it"));
        await oldGeneration;

        BmfcSave sameFont = new() { FontName = "Nunito-Regular", FontSize = 14 };
        service.CreateFontIfNecessary(sameFont, projectDirectory: "/tmp/test/", autoSizeFontOutputs: false).ShouldBe(FontFileStatus.Ready);
    }

    [Fact]
    public void CreateFontIfNecessary_ShouldTryAFontThatFailedInAnotherProject()
    {
        ControllableFontFileGenerator generator = new() { ShouldFail = true };
        HeadlessFontGenerationService service = new(generator);
        BmfcSave bmfcSave = new() { FontName = "Nunito-Regular", FontSize = 14 };

        service.CreateFontIfNecessary(bmfcSave, projectDirectory: "/tmp/first/", autoSizeFontOutputs: false);
        service.CreateFontIfNecessary(bmfcSave, projectDirectory: "/tmp/second/", autoSizeFontOutputs: false);

        generator.GenerateFontCallCount.ShouldBe(2);
    }

    [Fact]
    public async Task CreateAllMissingFontFiles_ShouldBypassCooldown_WhenForceRecreateRequested()
    {
        ControllableFontFileGenerator generator = new() { ShouldFail = true };
        HeadlessFontGenerationService service = new(generator);

        ScreenSave screen = new() { Name = "Screen" };
        StateSave state = AddState(screen);
        SetVar(state, "Font", "Nunito-Regular");
        SetVar(state, "FontSize", 14);
        Project.Screens.Add(screen);

        await service.CreateAllMissingFontFiles(Project, "/tmp/test", forceRecreate: false);
        int callsAfterFirstPass = generator.GenerateFontCallCount;

        // A second, non-forced pass would be suppressed by the cooldown for every font that
        // just failed. forceRecreate: true must bypass that and regenerate everything again —
        // i.e. add exactly as many calls as the first pass made, not zero.
        await service.CreateAllMissingFontFiles(Project, "/tmp/test", forceRecreate: true);

        (generator.GenerateFontCallCount - callsAfterFirstPass).ShouldBe(callsAfterFirstPass);
    }

    #endregion

    // -------------------------------------------------------------------------
    // Generation summary message (#4266): "Created font files" was shown even
    // when every font was already cached and nothing was actually generated.
    // -------------------------------------------------------------------------

    #region Generation summary message

    [Fact]
    public void BuildFontGenerationSummaryMessage_ShouldReportAllUpToDate_WhenNothingWasAttempted()
    {
        string message = HeadlessFontGenerationService.BuildFontGenerationSummaryMessage(
            totalFontCount: 3, attemptedCount: 0, elapsedTime: TimeSpan.FromSeconds(0.4));

        message.ShouldBe("All 3 font files already up to date");
    }

    [Fact]
    public void BuildFontGenerationSummaryMessage_ShouldReportCreatedOnly_WhenEveryFontWasAttempted()
    {
        string message = HeadlessFontGenerationService.BuildFontGenerationSummaryMessage(
            totalFontCount: 3, attemptedCount: 3, elapsedTime: TimeSpan.FromSeconds(0.4));

        message.ShouldBe("Created 3 font files in 0.4 seconds");
    }

    [Fact]
    public void BuildFontGenerationSummaryMessage_ShouldReportBothCounts_WhenOnlySomeFontsWereAttempted()
    {
        string message = HeadlessFontGenerationService.BuildFontGenerationSummaryMessage(
            totalFontCount: 3, attemptedCount: 1, elapsedTime: TimeSpan.FromSeconds(0.4));

        message.ShouldBe("Created 1 font files (2 already up to date) in 0.4 seconds");
    }

    [Fact]
    public async Task CreateAllMissingFontFiles_ShouldReportAlreadyUpToDate_WhenFontFileAlreadyExistsOnDisk()
    {
        // Regression guard for #4266: a cache hit (font file already on disk, nothing
        // generated) must not be reported as "Created font files".
        string projectDirectory = Path.Combine(Path.GetTempPath(), "GumFontGenTest_" + Guid.NewGuid()) + Path.DirectorySeparatorChar;
        Directory.CreateDirectory(projectDirectory);
        try
        {
            ScreenSave screen = new ScreenSave { Name = "Screen" };
            StateSave state = AddState(screen);
            SetVar(state, "Font", "Arial");
            SetVar(state, "FontSize", 14);
            Project.Screens.Add(screen);

            // project.AllElements (walked internally by CreateAllMissingFontFiles) includes the
            // Text standard element itself, whose Default state has its own Font/FontSize
            // (Arial@18, set in this class's constructor) — so 2 fonts are required in total, not 1.
            foreach (BmfcSave requiredFont in new[]
                     {
                         new BmfcSave { FontName = "Arial", FontSize = 14 },
                         new BmfcSave { FontName = "Arial", FontSize = 18 }
                     })
            {
                string cachedFntPath = Path.Combine(projectDirectory, requiredFont.FontCacheFileName);
                Directory.CreateDirectory(Path.GetDirectoryName(cachedFntPath)!);
                File.WriteAllText(cachedFntPath, "cached");
            }

            RecordingFontGenerationCallbacks callbacks = new();
            HeadlessFontGenerationService service = new(new NoOpFontFileGenerator(), callbacks);

            await service.CreateAllMissingFontFiles(Project, projectDirectory, forceRecreate: false);

            callbacks.Messages.ShouldContain("All 2 font files already up to date");
        }
        finally
        {
            Directory.Delete(projectDirectory, recursive: true);
        }
    }

    [Fact]
    public async Task CreateAllMissingFontFiles_ShouldGenerateOnlyTheFontMissingFromDisk()
    {
        // The counterpart to the "already up to date" guard above, and the reason font collection
        // must not drop entries: a font whose .fnt is absent has to be regenerated on load, and the
        // one already cached must not be regenerated.
        string projectDirectory = Path.Combine(Path.GetTempPath(), "GumFontGenTest_" + Guid.NewGuid()) + Path.DirectorySeparatorChar;
        Directory.CreateDirectory(projectDirectory);
        try
        {
            ScreenSave screen = new ScreenSave { Name = "Screen" };
            StateSave state = AddState(screen);
            SetVar(state, "Font", "Arial");
            SetVar(state, "FontSize", 14);
            Project.Screens.Add(screen);

            // Arial@18 comes from the Text standard element (see this class's constructor). Cache
            // that one only, leaving Arial@14 missing.
            BmfcSave cachedFont = new BmfcSave { FontName = "Arial", FontSize = 18 };
            BmfcSave missingFont = new BmfcSave { FontName = "Arial", FontSize = 14 };

            string cachedFntPath = Path.Combine(projectDirectory, cachedFont.FontCacheFileName);
            Directory.CreateDirectory(Path.GetDirectoryName(cachedFntPath)!);
            File.WriteAllText(cachedFntPath, "cached");

            ControllableFontFileGenerator generator = new();
            HeadlessFontGenerationService service = new(generator);

            await service.CreateAllMissingFontFiles(Project, projectDirectory, forceRecreate: false);

            generator.GenerateFontCallCount.ShouldBe(1);
            generator.GeneratedFntPaths.ShouldHaveSingleItem()
                .ShouldEndWith(Path.GetFileName(missingFont.FontCacheFileName));
        }
        finally
        {
            Directory.Delete(projectDirectory, recursive: true);
        }
    }

    #endregion

    // -------------------------------------------------------------------------
    // Windows gate (BmFontExeFileGenerator)
    // -------------------------------------------------------------------------

    #region Windows gate

    [Fact]
    public async Task BmFontExeFileGenerator_GenerateFont_ShouldThrowPlatformNotSupportedException_WhenNotWindows()
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            return;
        }

        BmFontExeFileGenerator generator = new BmFontExeFileGenerator();
        BmfcSave bmfcSave = new BmfcSave();
        bmfcSave.FontName = "Arial";
        bmfcSave.FontSize = 24;

        await Should.ThrowAsync<PlatformNotSupportedException>(
            () => generator.GenerateFont(bmfcSave, outputFntPath: "/tmp/test.fnt", createTask: true));
    }

    #endregion

    // -------------------------------------------------------------------------
    // No-op generator for pure-logic tests
    // -------------------------------------------------------------------------

    /// <summary>
    /// A no-op font file generator that always returns success without performing any I/O.
    /// </summary>
    private sealed class NoOpFontFileGenerator : IFontFileGenerator
    {
        public bool RequiresSizeEstimation { get; init; } = true;

        public Task<GeneralResponse> GenerateFont(BmfcSave bmfcSave, string outputFntPath, bool createTask)
        {
            GeneralResponse response = GeneralResponse.SuccessfulResponse;
            return Task.FromResult(response);
        }
    }

    /// <summary>
    /// A font file generator whose success/failure and call count are controllable, for
    /// exercising the failure-cooldown cache (#4254).
    /// </summary>
    private sealed class ControllableFontFileGenerator : IFontFileGenerator
    {
        public bool RequiresSizeEstimation { get; init; } = false;
        public bool ShouldFail { get; init; }
        public int GenerateFontCallCount { get; private set; }
        public List<string> GeneratedFntPaths { get; } = new();
        public List<string?> FontFiles { get; } = new();

        public Task<GeneralResponse> GenerateFont(BmfcSave bmfcSave, string outputFntPath, bool createTask)
        {
            GenerateFontCallCount++;
            GeneratedFntPaths.Add(outputFntPath);
            FontFiles.Add(bmfcSave.FontFile);
            GeneralResponse response = ShouldFail
                ? GeneralResponse.UnsuccessfulWith("Simulated failure")
                : GeneralResponse.SuccessfulResponse;
            return Task.FromResult(response);
        }
    }

    /// <summary>
    /// A font file generator that signals when generation starts and holds background
    /// (<c>createTask: true</c>) calls until released, so a test can act while a generation is in
    /// flight. Synchronous calls return at once so a regression fails an assertion instead of
    /// deadlocking the test.
    /// </summary>
    private sealed class BlockingFontFileGenerator : IFontFileGenerator
    {
        public bool RequiresSizeEstimation => false;
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public List<string> GeneratedFntPaths { get; } = new();

        public async Task<GeneralResponse> GenerateFont(BmfcSave bmfcSave, string outputFntPath, bool createTask)
        {
            lock (GeneratedFntPaths)
            {
                GeneratedFntPaths.Add(outputFntPath);
            }
            if (createTask)
            {
                Started.TrySetResult();
                await Release.Task;
            }
            return GeneralResponse.SuccessfulResponse;
        }
    }

    /// <summary>
    /// Captures <see cref="IFontGenerationCallbacks.OnOutput"/> messages for assertions.
    /// </summary>
    private sealed class RecordingFontGenerationCallbacks : IFontGenerationCallbacks
    {
        public List<string> Messages { get; } = new();

        public void OnOutput(string message) => Messages.Add(message);
    }

    /// <summary>
    /// Exposes a settable clock so the failure cooldown can be advanced without a real wait.
    /// </summary>
    private sealed class TestableHeadlessFontGenerationService : HeadlessFontGenerationService
    {
        public static readonly TimeSpan FailureCooldownForTests = FailureCooldown;

        public TimeSpan UtcNowOverride = TimeSpan.Zero;

        public TestableHeadlessFontGenerationService(IFontFileGenerator fontFileGenerator)
            : base(fontFileGenerator) { }

        internal override DateTime UtcNow => base.UtcNow + UtcNowOverride;
    }
}
