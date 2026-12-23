using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.Plugins.FontsPlugin;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.ProjectServices.FontGeneration;
using Gum.Services;
using Gum.SettingsWindow;
using Moq;
using Shouldly;
using WpfDataUi.DataTypes;

namespace Gum.Presentation.Tests.SettingsWindow;

/// <summary>The rows of the Project > Fonts page: which settings get a row, their labels, and the OS rule.</summary>
public class FontsRowsTests
{
    private static FontsViewModel CreateViewModel()
    {
        FontsViewModel viewModel = new FontsViewModel();
        viewModel.SetFrom(new GumProjectSave());
        return viewModel;
    }

    private static IOperatingSystemInfo Os(bool isWindows, string name) =>
        Mock.Of<IOperatingSystemInfo>(info => info.IsWindows == isWindows && info.DisplayName == name);

    private static InstanceMember Row(FontsRows rows, string name) =>
        rows.BuildCategories().SelectMany(section => section.Members).Single(member => member.Name == name);

    [Fact]
    public void Sections_AreCharacterRangesThenGeneration_WithTheSettingsAsRows()
    {
        FontsRows rows = new FontsRows(CreateViewModel(), Os(true, "Windows"));

        var sections = rows.BuildCategories();

        sections.Select(section => section.Name).ShouldBe(new[] { "Character ranges", "Generation" });
        sections[0].Members.Select(member => member.Name).ShouldBe(new[] { nameof(FontsViewModel.UseFontCharacterFile), "FontRanges" });
        sections[1].Members.Select(member => member.Name).ShouldBe(new[]
        {
            nameof(FontsViewModel.FontGenerator),
            nameof(FontsViewModel.UseFontOversampling),
            nameof(FontsViewModel.FontSpacingHorizontal),
            nameof(FontsViewModel.FontSpacingVertical),
            nameof(FontsViewModel.AutoSizeFontOutputs),
            nameof(FontsViewModel.PackFontsIntoSharedAtlas),
        });
        sections[1].Members.Select(member => member.DisplayName).ShouldBe(new[]
        {
            "Font Generator", "Zoomed text", "Font Spacing Horizontal", "Font Spacing Vertical", "Auto-Size Font Outputs", "Shared font atlas",
        });
        Row(rows, nameof(FontsViewModel.FontGenerator)).CustomOptions
            .ShouldBe(new object[] { FontGeneratorType.BmFont, FontGeneratorType.KernSmith });
        sections.SelectMany(section => section.Members).ShouldAllBe(member => !member.SupportsMakeDefault);
    }

    [Fact]
    public void EveryRow_HasAHint_AndTheSharedRowShape()
    {
        FontsRows rows = new FontsRows(CreateViewModel(), Os(true, "Windows"));

        InstanceMember[] members = rows.BuildCategories().SelectMany(section => section.Members).ToArray();

        members.ShouldAllBe(member => !string.IsNullOrEmpty(member.DetailText) && member.IsSpaciousRow);
        Row(rows, "FontRanges").PreferredDisplayer.ShouldBe(typeof(GumDisplayers.FontRanges));
    }

    [Fact]
    public void EachRow_ReadsAndWritesTheViewModelSetting()
    {
        FontsViewModel viewModel = CreateViewModel();
        FontsRows rows = new FontsRows(viewModel, Os(true, "Windows"));

        Row(rows, nameof(FontsViewModel.FontSpacingHorizontal)).Value = 4;
        Row(rows, nameof(FontsViewModel.FontSpacingVertical)).Value = 5;
        Row(rows, nameof(FontsViewModel.AutoSizeFontOutputs)).Value = true;
        Row(rows, nameof(FontsViewModel.UseFontCharacterFile)).Value = true;
        Row(rows, nameof(FontsViewModel.FontGenerator)).Value = FontGeneratorType.KernSmith;

        (viewModel.FontSpacingHorizontal, viewModel.FontSpacingVertical).ShouldBe((4, 5));
        viewModel.AutoSizeFontOutputs.ShouldBeTrue();
        viewModel.UseFontCharacterFile.ShouldBeTrue();
        viewModel.FontGenerator.ShouldBe(FontGeneratorType.KernSmith);
        Row(rows, nameof(FontsViewModel.FontSpacingHorizontal)).Value.ShouldBe(4);
        Row(rows, "FontRanges").Value.ShouldBeSameAs(viewModel);
    }

    [Theory]
    [InlineData("Windows", "The program that bakes the font atlases.")]
    [InlineData("macOS", "BMFont only runs on Windows. On macOS, Gum uses KernSmith instead.")]
    [InlineData("Linux", "BMFont only runs on Windows. On Linux, Gum uses KernSmith instead.")]
    public void FontGenerator_ChangesBothWaysOnEveryOs_AndItsHintAndOversamplingFollow(string osName, string expectedBmFontDetail)
    {
        GumProjectSave project = new GumProjectSave { FontGenerator = FontGeneratorType.BmFont };
        FontsViewModel viewModel = new FontsViewModel();
        viewModel.SetFrom(project);
        FontsRows rows = new FontsRows(viewModel, Os(osName == "Windows", osName));

        ShouldShow(FontGeneratorType.BmFont, expectedBmFontDetail);

        Row(rows, nameof(FontsViewModel.FontGenerator)).Value = FontGeneratorType.KernSmith;
        ShouldShow(FontGeneratorType.KernSmith, "The program that bakes the font atlases.");

        Row(rows, nameof(FontsViewModel.FontGenerator)).Value = FontGeneratorType.BmFont;
        ShouldShow(FontGeneratorType.BmFont, expectedBmFontDetail);

        void ShouldShow(FontGeneratorType expected, string expectedDetail)
        {
            InstanceMember generator = Row(rows, nameof(FontsViewModel.FontGenerator));
            generator.IsReadOnly.ShouldBeFalse();
            generator.Value.ShouldBe(expected);
            generator.DetailText.ShouldBe(expectedDetail);
            Row(rows, nameof(FontsViewModel.UseFontOversampling)).IsReadOnly.ShouldBe(expected != FontGeneratorType.KernSmith);
            viewModel.ApplyToModelObjects();
            project.FontGenerator.ShouldBe(expected);
        }
    }

    [Theory]
    [InlineData(FontGeneratorType.KernSmith, true, false)]
    [InlineData(FontGeneratorType.BmFont, true, true)]
    // Off Windows BmFont runs as KernSmith, so the shared atlas applies.
    [InlineData(FontGeneratorType.BmFont, false, false)]
    public void PackFontsIntoSharedAtlas_IsReadOnlyWithANote_WhenFontsAreBakedWithBmFont(
        FontGeneratorType generator, bool isWindows, bool expectedReadOnly)
    {
        FontsViewModel viewModel = CreateViewModel();
        viewModel.FontGenerator = generator;
        FontsRows rows = new FontsRows(viewModel, Os(isWindows, isWindows ? "Windows" : "macOS"));

        InstanceMember member = Row(rows, nameof(FontsViewModel.PackFontsIntoSharedAtlas));
        member.Value = true;

        member.IsReadOnly.ShouldBe(expectedReadOnly);
        member.DetailText.ShouldBe(expectedReadOnly
            ? "Only KernSmith packs fonts into a shared atlas. Set Font Generator to KernSmith to use it."
            : "Packs every generated font into shared 4096x4096 PNG pages, adding a page when one fills, so text using several fonts draws from one texture.");
        viewModel.PackFontsIntoSharedAtlas.ShouldBeTrue();
    }

    [Fact]
    public void UseFontOversampling_IsReadOnlyWithANote_WhileTheProjectUsesBmFont_AndKeepsItsValue()
    {
        const string description = "Redraws zoomed text at its size on screen so it stays sharp, on the canvas and in the game.";
        GumProjectSave project = new GumProjectSave { FontGenerator = FontGeneratorType.KernSmith };
        FontsViewModel viewModel = new FontsViewModel();
        viewModel.SetFrom(project);
        FontsRows rows = new FontsRows(viewModel, Os(true, "Windows"));
        Row(rows, nameof(FontsViewModel.UseFontOversampling)).Value = true;

        viewModel.FontGenerator = FontGeneratorType.BmFont;
        InstanceMember row = Row(rows, nameof(FontsViewModel.UseFontOversampling));
        row.IsReadOnly.ShouldBeTrue();
        row.DetailText.ShouldBe(description + " Needs Font Generator set to KernSmith.");
        viewModel.ApplyToModelObjects();
        project.UseFontOversampling.ShouldBeTrue();
        project.AppliesFontOversampling.ShouldBeFalse();

        viewModel.FontGenerator = FontGeneratorType.KernSmith;
        row = Row(rows, nameof(FontsViewModel.UseFontOversampling));
        row.IsReadOnly.ShouldBeFalse();
        row.DetailText.ShouldBe(description);
        row.Value.ShouldBe(true);
        viewModel.ApplyToModelObjects();
        project.AppliesFontOversampling.ShouldBeTrue();
    }

    [Theory]
    [InlineData("zoomed text")]
    [InlineData("text")]
    [InlineData("font")]
    [InlineData("sharp")]
    [InlineData("oversampling")]
    public void SettingsSearch_FindsTheUseFontOversamplingRow(string search)
    {
        List<MemberCategory> sections = new FontsRows(CreateViewModel(), Os(true, "Windows")).BuildCategories();

        SettingsRows.MarkMatches(sections, search);

        sections.SelectMany(section => section.Members)
            .Single(row => row.Name == nameof(FontsViewModel.UseFontOversampling))
            .IsSearchMatch.ShouldBeTrue();
    }

    [Fact]
    public void Reloaded_IsRaisedWhenTheViewModelIsReloaded()
    {
        FontsViewModel viewModel = CreateViewModel();
        FontsRows rows = new FontsRows(viewModel, Os(true, "Windows"));
        int raised = 0;
        rows.Reloaded += () => raised++;

        viewModel.NotifyReloaded();

        raised.ShouldBe(1);
    }

    [Fact]
    public void SearchTerms_IncludeTheLabelsAndHints()
    {
        string[] terms = new FontsRows(CreateViewModel(), Os(true, "Windows")).SearchTerms().ToArray();

        terms.ShouldContain("Font Spacing Horizontal");
        terms.ShouldContain("Ranges per font");
        terms.ShouldContain("Font character file");
    }
}
