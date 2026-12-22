using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Expressions;
using Gum.Managers;
using Gum.ProjectServices.Upgrading;
using Gum.StateAnimation.SaveClasses;
using GumRuntime;
using Shouldly;
using GumxVersions = Gum.DataTypes.GumProjectSave.GumxVersions;

namespace Gum.ProjectServices.Tests.Upgrading;

/// <summary>What Gum warns about before it raises a project's version (#9460).</summary>
public class ProjectUpgradeCheckerTests : BaseTestClass
{
    private readonly UpgradeTestProject _test = new UpgradeTestProject();
    private readonly ProjectUpgradeChecker _checker = new ProjectUpgradeChecker();

    public override void Dispose()
    {
        ElementSaveExtensions.CustomResolveDesignTokens = null;
        DesignTokenValues.CustomGetCurrent = null;
        _test.Dispose();
        base.Dispose();
    }

    private IReadOnlyList<ProjectUpgradeWarning> CheckFrom(GumxVersions version)
    {
        _test.SaveAtVersion((int)version);
        return _checker.Check(_test.Project, GumProjectSave.NativeVersion).Warnings;
    }

    [Fact]
    public void Check_AProjectNothingAffects_HasNoWarningsFromAnyVersion()
    {
        _test.AddInstance("Title", "Text", "Text", "Score [Color=Red]10[/Color]");

        for (int version = GumProjectSave.NativeVersion - 1; version >= 1; version--)
        {
            CheckFrom((GumxVersions)version).ShouldBeEmpty();
        }
    }

    [Fact]
    public void Check_DoesNotChangeTheProject()
    {
        _test.AddInstance("Title", "Text", "Text", "[Wave]Hi[/Wave]");
        _test.SaveAtVersion(2);
        Dictionary<string, string> before = _test.ReadFiles();

        _checker.Check(_test.Project, GumProjectSave.NativeVersion);
        _test.Project.Save(_test.FilePath, saveElements: true);

        _test.ReadFiles().ShouldBe(before);
    }

    [Fact]
    public void Check_LeavesTheBuiltInDefaultStatesOnTheOpenProject()
    {
        AddSpacingToken();
        _test.SaveAtVersion(11);
        StateSave builtIn = StandardElementsManager.Self.GetDefaultStateFor("Text")!;
        ElementSave? owner = builtIn.ParentContainer;

        _checker.Check(_test.Project, GumProjectSave.NativeVersion);

        builtIn.ParentContainer.ShouldBeSameAs(owner);
    }

    [Fact]
    public void Check_EffectTag_InADefaultStateAndACategoryState_NamesBothOwnersAndTheState()
    {
        StateSaveCategory category = new StateSaveCategory { Name = "Moods" };
        StateSave happy = new StateSave { Name = "Happy", ParentContainer = _test.Screen };
        category.States.Add(happy);
        _test.Screen.Categories.Add(category);
        _test.AddInstance("Title", "Text", "Text", "[Wave]Hi[/Wave]");
        _test.AddInstance("Mood", "Text", "Text", "[shake]Yay[/shake]", happy);

        string warning = CheckFrom(GumxVersions.RaiseChildrenEventsExpansion).ShouldHaveSingleItem().Text;

        warning.ShouldContain("[Shake], [Wave], which will start animating");
        warning.ShouldContain("MainScreen.Title");
        warning.ShouldContain("MainScreen.Mood (state Happy)");
    }

    [Fact]
    public void Check_EffectTag_SetThroughAnExposedVariable_NamesTheInstance()
    {
        ComponentSave label = new ComponentSave { Name = "Label", BaseType = "Container" };
        label.States.Add(new StateSave { Name = "Default", ParentContainer = label });
        label.Instances.Add(new InstanceSave { Name = "Inner", BaseType = "Text", ParentContainer = label });
        label.DefaultState!.Variables.Add(new VariableSave { Name = "Inner.Text", Type = "string", ExposedAsName = "Caption", Value = "x", SetsValue = true });
        _test.Project.Components.Add(label);
        _test.Project.ComponentReferences.Add(new ElementReference { Name = "Label", ElementType = ElementType.Component });
        _test.AddInstance("Greeting", "Label", "Caption", "[Wave]Hi[/Wave]");

        CheckFrom(GumxVersions.RaiseChildrenEventsExpansion).ShouldHaveSingleItem().Text.ShouldContain("MainScreen.Greeting");
    }

    [Fact]
    public void Check_EffectTag_InALocalizationFile_NamesTheKeyInAnyLanguage()
    {
        _test.WriteFile("Strings.csv", "Key,English,French\nT_Hello,Hi,[Wave]Salut[/Wave]\nT_Bye,Bye,Au revoir\n");
        _test.Project.LocalizationFiles.Add("Strings.csv");

        string warning = CheckFrom(GumxVersions.RaiseChildrenEventsExpansion).ShouldHaveSingleItem().Text;

        warning.ShouldContain("localization");
        warning.ShouldContain("T_Hello");
        warning.ShouldNotContain("T_Bye");
    }

    [Fact]
    public void Check_AMissingLocalizationFile_WarnsThatItWasNotRead()
    {
        _test.Project.LocalizationFiles.Add("Missing.csv");

        CheckFrom(GumxVersions.RaiseChildrenEventsExpansion).ShouldHaveSingleItem().Text.ShouldContain("could not read");
    }

    [Fact]
    public void Check_ManyNames_ShortensTheTextAndKeepsTheFullText()
    {
        for (int i = 0; i < 100; i++)
        {
            _test.AddInstance($"Line{i}", "Text", "Text", "[Wave]Hi[/Wave]");
        }

        ProjectUpgradeWarning warning = CheckFrom(GumxVersions.RaiseChildrenEventsExpansion).ShouldHaveSingleItem();

        warning.IsShortened.ShouldBeTrue();
        warning.Text.ShouldEndWith("MainScreen.Line4 and 95 more");
        warning.FullText.ShouldEndWith("MainScreen.Line99");
    }

    [Theory]
    [InlineData("Font", "Fonts/Orbitron.ttf")]
    [InlineData("Text", "[Font=Fonts/Orbitron.otf]Hi[/Font]")]
    public void Check_AFontFile_WarnsOnlyWhenCrossingVersion6(string variable, string value)
    {
        _test.AddInstance("Title", "Text", variable, value);

        CheckFrom(GumxVersions.FontCachePathHash).ShouldBeEmpty();
        string warning = CheckFrom(GumxVersions.ColorOperationExpansion).ShouldHaveSingleItem().Text;
        warning.ShouldContain("FontCache");
        warning.ShouldContain("MainScreen.Title");
    }

    [Fact]
    public void Check_AFontFileInATranslation_NamesEachInstance_AlsoBesideADirectOne()
    {
        _test.WriteFile("Strings.csv", "Key,English\nT_Hello,[Font=Fonts/Orbitron.ttf]Hi[/Font]\n");
        _test.Project.LocalizationFiles.Add("Strings.csv");
        _test.AddInstance("Greeting", "Text", "Text", "T_Hello");

        CheckFrom(GumxVersions.ColorOperationExpansion).ShouldHaveSingleItem().Text.ShouldEndWith(": MainScreen.Greeting");

        _test.AddInstance("Direct", "Text", "Font", "Fonts/Orbitron.ttf");
        string warning = CheckFrom(GumxVersions.ColorOperationExpansion).ShouldHaveSingleItem().Text;
        warning.ShouldContain("MainScreen.Greeting");
        warning.ShouldContain("MainScreen.Direct");
    }

    [Fact]
    public void Check_AFontFileOnlyOneBranchOfAReferenceUses_NamesTheInstance()
    {
        _test.AddInstance("Title", "Text", "Font", "Arial");
        _test.Screen.DefaultState!.VariableLists.Add(new VariableListSave<string>
        {
            Name = "Title.VariableReferences", Type = "string",
            Value = new List<string> { "Font = Title.Visible ? \"Arial\" : \"Fonts/Orbitron.ttf\"" }
        });

        CheckFrom(GumxVersions.ColorOperationExpansion).ShouldHaveSingleItem().Text.ShouldContain("MainScreen.Title");
    }

    [Fact]
    public void Check_ATagInAVariableThatIsNotText_HasNoWarning()
    {
        _test.AddInstance("Logo", "Sprite", "SourceFile", "Art/[Wave]Logo[/Wave].png");

        CheckFrom(GumxVersions.RaiseChildrenEventsExpansion).ShouldBeEmpty();
    }

    [Fact]
    public void Check_LinkedFiles_NamesThem_AndTheShapeStandards()
    {
        _test.SaveAtVersion(1);
        _test.Project.StandardElementReferences.Single(reference => reference.Name == "Circle").Link = "../Shared/Standards/Circle.gutx";

        IReadOnlyList<ProjectUpgradeWarning> warnings = _checker.Check(_test.Project, 3).Warnings;

        warnings.Count.ShouldBe(2);
        warnings.ShouldAllBe(warning => warning.Text.Contains("Circle"));
        warnings.ShouldContain(warning => warning.Text.Contains("outline"));
    }

    [Fact]
    public void Check_AnAnimationFileAwayFromItsElement_WarnsThatItStopsPlaying()
    {
        new ElementAnimationsSave().Save(_test.WriteFile("Components/MainScreenAnimations.ganx", ""));

        string warning = CheckFrom(GumxVersions.PolygonFillExpansion).ShouldHaveSingleItem().Text;

        warning.ShouldContain("stop playing");
        warning.ShouldContain("MainScreen");
    }

    [Fact]
    public void Check_AnAnimationFileBesideItsElement_HasNoWarning()
    {
        new ElementAnimationsSave().Save(_test.WriteFile("Screens/MainScreenAnimations.ganx", ""));

        CheckFrom(GumxVersions.PolygonFillExpansion).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(GumxVersions.AttributeVersion, "Gum can't check fonts, gradients or text set in your game's code.")]
    [InlineData(GumxVersions.ShapeVariableExpansion, "Gum can't check fonts or text set in your game's code.")]
    [InlineData(GumxVersions.FontCachePathHash, "Gum can't check text set in your game's code.")]
    [InlineData(GumxVersions.BbCodeTextEffects, "")]
    public void Check_NotesWhatIsSetInCode_OnlyWhenAVersionItAppliesToIsCrossed(GumxVersions from, string expected)
    {
        _test.SaveAtVersion((int)from);

        _checker.Check(_test.Project, GumProjectSave.NativeVersion).UncheckedNote.ShouldBe(expected);
    }

    private void AddSpacingToken()
    {
        GumExpressionService.Initialize();
        DesignTokenResolution.Install();
        _test.WriteFile("Brand.tokens.json", """{ "spacing": { "md": { "$type": "dimension", "$value": { "value": 16, "unit": "px" } } } }""");
        _test.Project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Brand", Path = "Brand.tokens.json" });
    }

    [Fact]
    public void Check_AVariableReadingOneThatReadsADesignToken_IsNamedToo_AndTheUpgradeChangesExactlyThose()
    {
        AddSpacingToken();
        ComponentSave styles = new ComponentSave { Name = "Styles", BaseType = "Container" };
        styles.States.Add(new StateSave { Name = "Default", ParentContainer = styles });
        styles.DefaultState!.Variables.Add(new VariableSave { Name = "Width", Type = "float", Value = 5f, SetsValue = true });
        styles.DefaultState.VariableLists.Add(new VariableListSave<string>
        {
            Name = "VariableReferences", Type = "string", Value = new List<string> { "Width = {Brand:spacing.md}" }
        });
        _test.Project.Components.Add(styles);
        _test.Project.ComponentReferences.Add(new ElementReference { Name = "Styles", ElementType = ElementType.Component });
        _test.Screen.Instances.Add(new InstanceSave { Name = "Reader", BaseType = "Container", ParentContainer = _test.Screen });
        _test.Screen.DefaultState!.Variables.Add(new VariableSave { Name = "Reader.Width", Type = "float", Value = 5f, SetsValue = true });
        _test.Screen.DefaultState.VariableLists.Add(new VariableListSave<string>
        {
            Name = "Reader.VariableReferences", Type = "string", Value = new List<string> { "Width = Components/Styles.Width" }
        });

        string warning = CheckFrom(GumxVersions.ExplicitAnimationFileReferences).ShouldHaveSingleItem().Text;

        warning.ShouldContain("Styles.Width");
        warning.ShouldContain("MainScreen.Reader.Width");
        styles.DefaultState.GetValue("Width").ShouldBe(5f);
        UpgradeTestProject.CreateUpgrader().Upgrade(_test.FilePath, GumProjectSave.NativeVersion).ShouldBeNull();
        GumProjectSave upgraded = GumProjectSave.Load(_test.FilePath, out _)!;
        upgraded.Components.Single().DefaultState!.GetValue("Width").ShouldBe(16f);
        upgraded.Screens.Single().DefaultState!.GetValue("Reader.Width").ShouldBe(16f);
    }

    [Fact]
    public void Check_ADesignTokenRow_NamesOnlyTheVariableWhoseValueChanges()
    {
        AddSpacingToken();
        foreach ((string name, float width) in new[] { ("Changing", 5f), ("Same", 16f) })
        {
            _test.Screen.Instances.Add(new InstanceSave { Name = name, BaseType = "Container", ParentContainer = _test.Screen });
            _test.Screen.DefaultState!.Variables.Add(new VariableSave { Name = $"{name}.Width", Type = "float", Value = width, SetsValue = true });
            _test.Screen.DefaultState.VariableLists.Add(new VariableListSave<string>
            {
                Name = $"{name}.VariableReferences", Type = "string", Value = new List<string> { "Width = {Brand:spacing.md}" }
            });
        }

        string warning = CheckFrom(GumxVersions.ExplicitAnimationFileReferences).ShouldHaveSingleItem().Text;

        warning.ShouldContain("MainScreen.Changing.Width");
        warning.ShouldNotContain("Same");
        _test.Screen.DefaultState!.GetValue("Changing.Width").ShouldBe(5f);
    }
}
