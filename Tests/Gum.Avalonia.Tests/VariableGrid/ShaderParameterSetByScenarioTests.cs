using Avalonia.Headless.XUnit;
using Gum.Avalonia.Plugins.VariableGrid;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Wireframe;
using GumRuntime;
using Microsoft.Extensions.DependencyInjection;
using RenderingLibrary.Graphics;
using Shouldly;
using WpfDataUi.DataTypes;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>
/// Shader parameter rows say "Set by X" like every other row: the category name when a category state sets the
/// parameter, and the right side when a variable reference sets it.
/// </summary>
public class ShaderParameterSetByScenarioTests : IDisposable
{
    public void Dispose() => ShaderParameterReader.Reader = null;

    // A hint with links is built from runs, so its Text is empty.
    private static string? ShownText(global::Avalonia.Controls.TextBlock hint) => hint.Inlines is { Count: > 0 }
        ? string.Concat(hint.Inlines.OfType<global::Avalonia.Controls.Documents.Run>().Select(run => run.Text))
        : hint.Text;

    private static Action<ComponentSave> CategorySets(VariableGridHarness grid, string variableName, float value) => card =>
    {
        StateSaveCategory category = grid.Project.AddCategory(card, "Look");
        StateSave hot = grid.Project.AddState(card, category, "Hot");
        hot.SetValue(variableName, value, "float");
    };

    private static VariableListSave<string> References(params string[] lines) => new VariableListSave<string>
    {
        Name = "Box.VariableReferences",
        Type = "string",
        ValueAsIList = lines.ToList(),
    };

    private static Action<ComponentSave> ReferenceSets(params string[] lines) => card =>
        card.GetDefaultStateOrThrow().VariableLists.Add(References(lines));

    // The editor rebuilds its scene after some edits, dropping the stand-in for the compiled shader.
    private static void AttachEffect(InstanceSave box)
    {
        GraphicalUiElement representation = new GraphicalUiElement(new InvisibleRenderable { RenderTargetEffect = new object() }) { Tag = box };
        ((WireframeObjectManager)TestAppBuilder.Services.GetRequiredService<IWireframeObjectManager>()).AllIpsos.Add(representation);
    }

    [AvaloniaFact]
    public void NothingSetsTheParameters_NoDetail_AndTheRowsStayEditable()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ShaderVectorRowScenarioTests.ShowAVectorParameter(grid);

        grid.Member("Thickness").DetailText.ShouldBeNull();
        grid.Member("Thickness").IsReadOnly.ShouldBeFalse();
        grid.Member("Tint").DetailText.ShouldBeNull();
        grid.Member("Tint").IsReadOnly.ShouldBeFalse();
        ShaderVectorDisplay row = grid.Editor<ShaderVectorDisplay>("Tint");
        row.Hint.IsVisible.ShouldBeFalse();
        row.Cells.ShouldAllBe(cell => cell.TextBox.IsEffectivelyEnabled);
    }

    [AvaloniaFact]
    public void ScalarParameter_SetByACategory_SaysSetByTheCategoryOnDefault()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ShaderVectorRowScenarioTests.ShowAVectorParameter(grid, arrange: CategorySets(grid, "Box.Outline_Thickness", 5f));

        grid.Member("Thickness").DetailText.ShouldNotBeNull().ShouldContain("Set by Look");
    }

    [AvaloniaTheory]
    [InlineData("Thickness", "Box.Outline_Thickness")]
    [InlineData("Tint", "Box.Outline_Tint__Y")]
    public void ClickingTheCategoryUnderAParameterRow_SelectsTheStateSettingIt(string rowName, string variableName)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ShaderVectorRowScenarioTests.ShowAVectorParameter(grid, arrange: CategorySets(grid, variableName, 0.5f));
        ElementSave card = grid.SelectedState.SelectedElement!;

        grid.ClickDetailLink(rowName, "Look");

        grid.SelectedState.SelectedStateSave.ShouldBe(card.Categories.Single(category => category.Name == "Look").States.Single());
    }

    [AvaloniaFact]
    public void VectorParameter_OneComponentSetByACategory_SaysSetByTheCategoryOnDefault()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ShaderVectorRowScenarioTests.ShowAVectorParameter(grid, arrange: CategorySets(grid, "Box.Outline_Tint__Y", 0.5f));

        grid.Member("Tint").DetailText.ShouldNotBeNull().ShouldContain("Set by Look");
        ShaderVectorDisplay row = grid.Editor<ShaderVectorDisplay>("Tint");
        row.Hint.IsVisible.ShouldBeTrue();
        ShownText(row.Hint).ShouldNotBeNull().ShouldContain("Set by Look");
        // Shown once under the row, not under the one field the category sets.
        row.Cells.ShouldAllBe(cell => string.IsNullOrEmpty(cell.InstanceMember!.DetailText));
    }

    [AvaloniaFact]
    public void SelectingAnotherInstance_ShowsThatInstancesDetail_NotTheLastOne()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        InstanceSave box2 = null!;
        InstanceSave box = ShaderVectorRowScenarioTests.ShowAVectorParameter(grid, arrange: card =>
        {
            CategorySets(grid, "Box.Outline_Tint__Y", 0.5f)(card);
            box2 = grid.Project.AddInstance(card, "Box2", "Container");
            card.GetDefaultStateOrThrow().SetValue("Box2.SourceShaderFile", "Shaders/Outline.slang", "string");
            card.GetDefaultStateOrThrow().SetValue("Box2.IsRenderTarget", true, "bool");
        });
        ShownText(grid.Editor<ShaderVectorDisplay>("Tint").Hint).ShouldNotBeNull().ShouldContain("Set by Look");

        AttachEffect(box2);
        grid.Select(box2);
        grid.Settle();

        grid.Member("Tint").DetailText.ShouldBeNull();
        grid.Editor<ShaderVectorDisplay>("Tint").Hint.IsVisible.ShouldBeFalse();

        AttachEffect(box);
        grid.Select(box);
        grid.Settle();

        ShownText(grid.Editor<ShaderVectorDisplay>("Tint").Hint).ShouldNotBeNull().ShouldContain("Set by Look");
    }

    [AvaloniaFact]
    public void ScalarParameter_SetByAReference_SaysSetByTheSourceAndIsReadOnly()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ShaderVectorRowScenarioTests.ShowAVectorParameter(grid, arrange: ReferenceSets("Outline_Thickness = Box.Width"));

        InstanceMember thickness = grid.Member("Thickness");
        thickness.DetailText.ShouldNotBeNull().ShouldContain("Set by Box.Width");
        thickness.IsReadOnly.ShouldBeTrue();
    }

    [AvaloniaFact]
    public void ScalarParameter_Unlink_RemovesTheReferenceLine_AndTheRowIsEditableAgain()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        InstanceSave box = ShaderVectorRowScenarioTests.ShowAVectorParameter(grid, arrange: ReferenceSets("Outline_Thickness = Box.Width"));
        grid.Member("Thickness").DetailAction.ShouldNotBeNull();

        AttachEffect(box);
        grid.ClickDetailAction("Thickness");
        grid.Settle();
        AttachEffect(box);
        grid.GridManager.RefreshEntireGrid(force: true);
        grid.Settle();

        grid.Member("Thickness").DetailText.ShouldBeNull();
        grid.Member("Thickness").IsReadOnly.ShouldBeFalse();
        grid.TextField("Thickness").IsEffectivelyEnabled.ShouldBeTrue();
    }

    [AvaloniaFact]
    public void VectorParameter_OneComponentSetByAReference_DisablesOnlyThatField_WithLinkAndUnlink()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ShaderVectorRowScenarioTests.ShowAVectorParameter(grid, arrange: ReferenceSets("Outline_Tint__Y = Box.Width"));

        InstanceMember tint = grid.Member("Tint");
        ShaderVectorDisplay row = grid.Editor<ShaderVectorDisplay>("Tint");
        tint.DetailText.ShouldNotBeNull().ShouldContain("Set by Box.Width");
        row.Cells[1].TextBox.IsEffectivelyEnabled.ShouldBeFalse();
        row.Cells[0].TextBox.IsEffectivelyEnabled.ShouldBeTrue();
        tint.DetailAction.ShouldNotBeNull();
    }

    [AvaloniaFact]
    public void VectorParameter_TwoComponentsSetByReferences_ListsBoth_WithNoSingleLinkOrUnlink()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ShaderVectorRowScenarioTests.ShowAVectorParameter(grid,
            arrange: ReferenceSets("Outline_Tint__X = Box.Width", "Outline_Tint__Y = Box.Height"));

        InstanceMember tint = grid.Member("Tint");
        tint.DetailText.ShouldNotBeNull().ShouldContain("Set by Box.Width");
        tint.DetailText.ShouldContain("Set by Box.Height");
        tint.DetailLink.ShouldBeNull();
        tint.DetailAction.ShouldBeNull();
    }

    [AvaloniaFact]
    public void VectorParameter_AComponentSetByAReference_OffersNoMakeDefault_LikeAReferencedRow()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ShaderVectorRowScenarioTests.ShowAVectorParameter(grid, arrange: card =>
        {
            StateSave defaults = card.GetDefaultStateOrThrow();
            defaults.SetValue("Box.Outline_Tint__X", 0.9f, "float");
            defaults.SetValue("Box.Outline_Tint__Y", 0.7f, "float");
            defaults.VariableLists.Add(References("Outline_Tint__Y = Box.Width"));
        });

        // Make Default would clear every component, the user's own X included, while the reference re-sets Y.
        grid.RowMenu("Tint").ShouldNotContain("Make Default");
    }
}
