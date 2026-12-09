using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Shouldly;

namespace Gum.ProjectServices.Tests;

/// <summary>Rewriting every row that reads a token when the token is renamed or moved (#9018).</summary>
public class DesignTokenReferenceRewriteTests
{
    private readonly GumProjectSave _project = new GumProjectSave();
    private readonly ComponentSave _card;
    private readonly StateSave _highlighted;
    private readonly ScreenSave _screen;
    private readonly StandardElementSave _text;

    public DesignTokenReferenceRewriteTests()
    {
        _card = new ComponentSave { Name = "Card", BaseType = "Container" };
        _card.States.Add(new StateSave { Name = "Default", ParentContainer = _card });
        _project.Components.Add(_card);
        AddReferences(_card.DefaultState!, "Background", "FillColor = {Design:colors.primary}", "Width = {Design:numbers.padding} * 2");
        AddReferences(_card.DefaultState!, null, "Height = {Design:colors.primaryDark}", "// Y = {Design:colors.primary}");
        StateSaveCategory category = new StateSaveCategory { Name = "Look" };
        _highlighted = new StateSave { Name = "Highlighted", ParentContainer = _card };
        category.States.Add(_highlighted);
        _card.Categories.Add(category);
        AddReferences(_highlighted, "Background", "Color = {Design:colors.primary}.Red + {Other:colors.primary}.Red");

        _screen = new ScreenSave { Name = "Main" };
        StateSave screenState = new StateSave { Name = "Default", ParentContainer = _screen };
        screenState.Variables.Add(new VariableSave
        {
            Name = "Title.Text", Type = "string", SetsValue = true,
            Value = "[Color={Design:colors.primary}]Hi[/Color] [Color={Design:colors.primaryDark}]!",
        });
        _screen.States.Add(screenState);
        _project.Screens.Add(_screen);

        _text = new StandardElementSave { Name = "Text" };
        StateSave textState = new StateSave { Name = "Default", ParentContainer = _text };
        _text.States.Add(textState);
        AddReferences(textState, null, "Red = {Design:colors.primary}.Red");
        _project.StandardElements.Add(_text);
    }

    private static void AddReferences(StateSave state, string? owner, params string[] lines) =>
        state.VariableLists.Add(new VariableListSave<string>
        {
            Name = owner == null ? "VariableReferences" : owner + ".VariableReferences",
            Type = "string",
            Value = lines.ToList(),
        });

    private static List<string> Lines(StateSave state, string name) =>
        (List<string>)state.VariableLists.Single(list => list.Name == name).ValueAsIList!;

    private string TitleText => (string)_screen.DefaultState!.Variables.Single().Value!;

    [Fact]
    public void Plan_ShouldRewriteEveryRowAndTextTagOfTheToken_InEveryElementAndState_AndNothingElse()
    {
        IReadOnlyList<DesignTokenRowRewrite> rewrites = DesignTokenUsages.PlanRewrite(_project, "{Design:colors.primary}", "{Design:brand.main}");

        rewrites.Select(rewrite => rewrite.After).ShouldBe(new[]
        {
            "[Color={Design:brand.main}]Hi[/Color] [Color={Design:colors.primaryDark}]!",
            "FillColor = {Design:brand.main}",
            "Color = {Design:brand.main}.Red + {Other:colors.primary}.Red",
            "Red = {Design:brand.main}.Red",
        }, ignoreOrder: true);
        // Planning changes nothing.
        Lines(_card.DefaultState!, "Background.VariableReferences")[0].ShouldBe("FillColor = {Design:colors.primary}");
    }

    [Fact]
    public void Apply_ShouldWriteTheRewrites_AndApplyingBackwardShouldRestoreEveryRow()
    {
        IReadOnlyList<DesignTokenRowRewrite> rewrites = DesignTokenUsages.PlanRewrite(_project, "{Design:colors.primary}", "{Design:brand.main}");

        DesignTokenUsages.ApplyRewrites(_project, rewrites, forward: true).ShouldBe(new ElementSave[] { _screen, _card, _text }, ignoreOrder: true);

        Lines(_card.DefaultState!, "Background.VariableReferences")[0].ShouldBe("FillColor = {Design:brand.main}");
        Lines(_highlighted, "Background.VariableReferences")[0].ShouldBe("Color = {Design:brand.main}.Red + {Other:colors.primary}.Red");
        TitleText.ShouldBe("[Color={Design:brand.main}]Hi[/Color] [Color={Design:colors.primaryDark}]!");
        Lines(_text.DefaultState!, "VariableReferences")[0].ShouldBe("Red = {Design:brand.main}.Red");

        DesignTokenUsages.ApplyRewrites(_project, rewrites, forward: false);

        Lines(_card.DefaultState!, "Background.VariableReferences")[0].ShouldBe("FillColor = {Design:colors.primary}");
        Lines(_highlighted, "Background.VariableReferences")[0].ShouldBe("Color = {Design:colors.primary}.Red + {Other:colors.primary}.Red");
        TitleText.ShouldBe("[Color={Design:colors.primary}]Hi[/Color] [Color={Design:colors.primaryDark}]!");
    }

    [Fact]
    public void Apply_ShouldLeaveARowThatChangedSince_AndReportIt()
    {
        IReadOnlyList<DesignTokenRowRewrite> rewrites = DesignTokenUsages.PlanRewrite(_project, "{Design:colors.primary}", "{Design:brand.main}");
        Lines(_card.DefaultState!, "Background.VariableReferences")[0] = "FillColor = Red";

        DesignTokenUsages.ApplyRewrites(_project, rewrites, forward: true, out int skipped);

        skipped.ShouldBe(1);
        Lines(_card.DefaultState!, "Background.VariableReferences")[0].ShouldBe("FillColor = Red");
        TitleText.ShouldStartWith("[Color={Design:brand.main}]");
    }

    [Theory]
    [InlineData("{ Design:colors.primary }")]
    [InlineData("{Design: colors.primary}")]
    [InlineData("{Design :colors.primary}")]
    public void Plan_ShouldMatchAReferenceWrittenWithSpaces_AndWriteTheNewOneWithout(string written)
    {
        GumProjectSave project = new GumProjectSave();
        ComponentSave button = new ComponentSave { Name = "Button", BaseType = "Container" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = button };
        button.States.Add(state);
        AddReferences(state, null, $"Red = {written}.Red");
        state.Variables.Add(new VariableSave { Name = "Label.Text", Type = "string", SetsValue = true, Value = $"[Color={written}]a[/Color]" });
        project.Components.Add(button);

        DesignTokenUsages.Find(project, "{Design:colors.primary}").Count.ShouldBe(2);
        DesignTokenUsages.CountByReference(project)["{Design:colors.primary}"].ShouldBe(2);
        DesignTokenUsages.ApplyRewrites(project, DesignTokenUsages.PlanRewrite(project, "{Design:colors.primary}", "{Design:colors.base}"), forward: true);

        Lines(state, "VariableReferences")[0].ShouldBe("Red = {Design:colors.base}.Red");
        state.Variables.Single().Value.ShouldBe("[Color={Design:colors.base}]a[/Color]");
    }

    [Fact]
    public void Plan_ShouldLeaveTokensThatOnlyShareAPrefix_OtherAliases_AndStringLiterals()
    {
        AddReferences(_highlighted, null,
            "X = {Design:colors.primary}.Red + {Design:colors.primary2}.Red + {Design:colorsDark.primary}.Red + {Brand:colors.primary}.Red",
            "Y = \"{Design:colors.primary}\"");

        DesignTokenUsages.ApplyRewrites(_project, DesignTokenUsages.PlanRewrite(_project, "{Design:colors.primary}", "{Design:colors.base}"), forward: true);

        Lines(_highlighted, "VariableReferences").ShouldBe(new[]
        {
            "X = {Design:colors.base}.Red + {Design:colors.primary2}.Red + {Design:colorsDark.primary}.Red + {Brand:colors.primary}.Red",
            "Y = \"{Design:colors.primary}\"",
        });
    }
}
