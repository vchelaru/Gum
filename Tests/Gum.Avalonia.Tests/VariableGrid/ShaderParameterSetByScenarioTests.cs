using Avalonia.Headless.XUnit;
using Gum.Avalonia.Plugins.VariableGrid;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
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

    private static Action<ComponentSave> CategorySets(VariableGridHarness grid, string variableName, float value) => card =>
    {
        StateSaveCategory category = grid.Project.AddCategory(card, "Look");
        StateSave hot = grid.Project.AddState(card, category, "Hot");
        hot.SetValue(variableName, value, "float");
    };

    [AvaloniaFact]
    public void ScalarParameter_SetByACategory_SaysSetByTheCategoryOnDefault()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ShaderVectorRowScenarioTests.ShowAVectorParameter(grid, arrange: CategorySets(grid, "Box.Outline_Thickness", 5f));

        grid.Member("Thickness").DetailText.ShouldNotBeNull().ShouldContain("Set by Look");
    }

    [AvaloniaFact]
    public void VectorParameter_OneComponentSetByACategory_SaysSetByTheCategoryOnDefault()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ShaderVectorRowScenarioTests.ShowAVectorParameter(grid, arrange: CategorySets(grid, "Box.Outline_Tint__Y", 0.5f));

        grid.Member("Tint").DetailText.ShouldNotBeNull().ShouldContain("Set by Look");
        ShaderVectorDisplay row = grid.Editor<ShaderVectorDisplay>("Tint");
        row.Hint.IsVisible.ShouldBeTrue();
        row.Hint.Text.ShouldNotBeNull().ShouldContain("Set by Look");
        // Shown once under the row, not under the one field the category sets.
        row.Cells.ShouldAllBe(cell => string.IsNullOrEmpty(cell.InstanceMember!.DetailText));
    }

    [AvaloniaFact]
    public void ScalarParameter_SetByAReference_SaysSetByTheSourceAndIsReadOnly()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ShaderVectorRowScenarioTests.ShowAVectorParameter(grid, arrange: card =>
            card.GetDefaultStateOrThrow().VariableLists.Add(new VariableListSave<string>
            {
                Name = "Box.VariableReferences",
                Type = "string",
                ValueAsIList = new List<string> { "Outline_Thickness = Box.Width" },
            }));

        InstanceMember thickness = grid.Member("Thickness");
        thickness.DetailText.ShouldNotBeNull().ShouldContain("Set by Box.Width");
        thickness.IsReadOnly.ShouldBeTrue();
    }
}
