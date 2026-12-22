using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.Plugins.PropertiesWindowPlugin;
using Shouldly;
using WpfDataUi.DataTypes;

namespace Gum.Presentation.Tests;

/// <summary>The Project > Canvas page's layout: sections, one row per setting, a hint under every row.</summary>
public class CanvasRowsTests
{
    private readonly ProjectPropertiesViewModel _viewModel = new ProjectPropertiesViewModel();
    private readonly CanvasRows _sut;

    public CanvasRowsTests()
    {
        _viewModel.SetFrom(new GumProjectSave());
        _sut = new CanvasRows(_viewModel);
    }

    [Fact]
    public void BuildCategories_GroupsTheSixSettingsIntoCanvasSizeAndGuides()
    {
        List<MemberCategory> sections = _sut.BuildCategories();

        sections.Select(section => section.Name).ShouldBe(new[] { "Canvas size", "Guides" });
        sections[0].Members.Select(member => member.Name).ShouldBe(new[] { "CanvasWidth", "CanvasHeight" });
        sections[1].Members.Select(member => member.Name).ShouldBe(new[] { "ShowOutlines", "ShowCanvasOutline", "ShowCheckerBackground", "RestrictToUnitValues" });
    }

    [Fact]
    public void BuildCategories_GivesEveryRowAHintAndTheSharedRowShape()
    {
        IEnumerable<InstanceMember> rows = _sut.BuildCategories().SelectMany(section => section.Members);

        rows.ShouldAllBe(member => !string.IsNullOrEmpty(member.DetailText));
        rows.ShouldAllBe(member => member.IsSpaciousRow);
        rows.ShouldAllBe(member => member.FirstGridLength == Gum.SettingsWindow.SettingsRows.LabelColumnWidth);
    }

    [Fact]
    public void SearchTerms_AreTheLabelAndHintOfEveryRow()
    {
        string[] terms = _sut.SearchTerms().ToArray();

        terms.ShouldContain("Canvas width");
        terms.ShouldContain("Show checker background");
        terms.ShouldContain("Show checkerboard");
        terms.ShouldContain("Snap to whole numbers");
        terms.Length.ShouldBe(16);
    }

    [Fact]
    public void Reloaded_IsRaisedWhenTheViewModelIsRefilledFromTheProject()
    {
        int rebuilds = 0;
        _sut.Reloaded += () => rebuilds++;

        _viewModel.NotifyReloaded();

        rebuilds.ShouldBe(1);
    }
}
