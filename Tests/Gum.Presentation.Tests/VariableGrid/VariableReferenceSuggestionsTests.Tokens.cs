using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.ProjectServices;
using Shouldly;

namespace Gum.Presentation.Tests.VariableGrid;

/// <summary>#8975: design tokens offered after <c>{</c> on the right side of a VariableReferences line.</summary>
public partial class VariableReferenceSuggestionsTests
{
    private List<DesignTokenInfo> _tokens = new List<DesignTokenInfo>();

    [Fact]
    public void GetSuggestions_ShouldOfferTokenAliases_AfterOpeningBrace()
    {
        _tokens = new List<DesignTokenInfo>
        {
            new DesignTokenInfo("Brand", "size.body", "dimension", "16"),
            new DesignTokenInfo("Brand", "color.primary", "color", "#ff0000"),
            new DesignTokenInfo("Theme", "gap", "number", "4"),
        };

        VariableReferenceSuggestionResult result = _suggestions.GetSuggestions(_component, "MinText", "FontSize = 2 * {", 16);

        result.Items.Select(item => item.Text).ShouldBe(new[] { "Brand", "Theme" });
        result.Items[0].IsContinuation.ShouldBeTrue();
        result.Items[0].InsertText.ShouldBe("{Brand:");
        result.ReplaceStart.ShouldBe(15);
        result.ReplaceLength.ShouldBe(1);
    }

    [Fact]
    public void GetSuggestions_ShouldOfferAliasPaths_FittingTypeFirst_WithClosingBrace()
    {
        _tokens = new List<DesignTokenInfo>
        {
            new DesignTokenInfo("Brand", "color.primary", "color", "#ff0000"),
            new DesignTokenInfo("Brand", "size.body", "dimension", "16"),
            new DesignTokenInfo("Brand", "size.title", "dimension", "24"),
            new DesignTokenInfo("Theme", "gap", "number", "4"),
        };

        VariableReferenceSuggestionResult result = _suggestions.GetSuggestions(_component, "MinText", "FontSize = {Brand:", 18);

        result.Items.Select(item => item.Text).ShouldBe(new[] { "size.body", "size.title", "color.primary" });
        result.Items[2].IsTypeMismatch.ShouldBeTrue();
        VariableReferenceSuggestion body = result.Items[0];
        body.InsertText.ShouldBe("{Brand:size.body}");
        body.IsContinuation.ShouldBeFalse();
        body.Value.ShouldBe("16");
        body.Group.ShouldBe("size");
        result.ReplaceStart.ShouldBe(11);
        result.ReplaceLength.ShouldBe(7);
    }

    [Fact]
    public void GetSuggestions_ShouldFilterTokenPathsByTypedPrefix_AndFitColorRows()
    {
        _tokens = new List<DesignTokenInfo>
        {
            new DesignTokenInfo("Brand", "color.primary", "color", "#ff0000"),
            new DesignTokenInfo("Brand", "color.count", "number", "3"),
            new DesignTokenInfo("Brand", "size.body", "dimension", "16"),
        };

        VariableReferenceSuggestionResult result = _suggestions.GetSuggestions(_component, "MinText", "Color = {brand:COL", 18);

        result.Items.Select(item => item.Text).ShouldBe(new[] { "color.primary", "color.count" });
        result.Items[0].SwatchColor.ShouldBe("#ff0000");
        result.Items[1].IsTypeMismatch.ShouldBeTrue();
    }

    [Theory]
    [InlineData("Font = {Brand:", "fam", "typo")]
    [InlineData("Typography = {Brand:", "typo", "fam")]
    public void GetSuggestions_ShouldFitTokensByTheTypedLeftSide_NotTheRowThePickerWouldWrite(string line, string fits, string dimmed)
    {
        _tokens = new List<DesignTokenInfo>
        {
            new DesignTokenInfo("Brand", "fam", "fontFamily", "Arial"),
            new DesignTokenInfo("Brand", "typo", "typography"),
        };

        VariableReferenceSuggestionResult result = _suggestions.GetSuggestions(_component, "MinText", line, line.Length);

        result.Items.Select(item => (item.Text, item.IsTypeMismatch)).ShouldBe(new[] { (fits, false), (dimmed, true) });
    }

    [Fact]
    public void GetSuggestions_ShouldOfferVariables_AfterAClosedToken()
    {
        _tokens = new List<DesignTokenInfo> { new DesignTokenInfo("Brand", "size.body", "dimension", "16") };

        List<string> texts = Texts("FontSize = {Brand:size.body} + Sli");

        texts.ShouldContain("Slider");
        texts.ShouldNotContain("Brand");
    }
}
