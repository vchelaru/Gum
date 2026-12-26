using Avalonia.Headless.XUnit;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Expressions;
using RenderingLibrary.Graphics;
using Shouldly;
using WpfDataUi.DataTypes;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>
/// The rows of a shader's parameters, when a category state applied on top of Default sets the container's
/// <c>ShaderParameters</c> text: read-only, and Make Default still takes the parameter out of Default's text (#9922).
/// </summary>
public class ForcedCategoryShaderRowScenarioTests : IDisposable
{
    private const string TextName = "Box.ShaderParameters";

    public void Dispose() => ShaderParameterReader.Reader = null;

    // Bad__Name can't be a saved variable's name, so its row edits the text itself.
    [AvaloniaTheory]
    [InlineData("Thickness")]
    [InlineData("Tint")]
    [InlineData("Bad__Name")]
    public void MakeDefault_OnACoveredShaderParameter_TakesItOutOfTheText_AndUndoRestoresIt(string parameter)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ShowCoveredParameters(grid);
        string before = Text(grid);
        grid.Member(parameter).IsReadOnly.ShouldBeTrue();

        grid.PickRowMenuItem(parameter, "Make Default");

        ShaderParameterCollection left = ShaderParameterText.Parse(Text(grid), null);
        foreach (string name in new[] { "Thickness", "Tint", "Bad__Name" })
        {
            left.TryGetValue(name, out _).ShouldBe(name != parameter, name);
        }

        grid.Undo();
        Text(grid).ShouldBe(before);
    }

    [AvaloniaTheory]
    [InlineData("Thickness")]
    [InlineData("Tint")]
    [InlineData("Bad__Name")]
    public void MakeDefault_OnACoveredShaderParameterOfALockedInstance_IsNotOffered(string parameter)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        InstanceSave box = ShowCoveredParameters(grid);
        box.Locked = true;
        grid.GridManager.RefreshEntireGrid(force: true);
        grid.Settle();

        // Read from the row: Bad__Name's menu is empty then, so it never opens.
        InstanceMember row = grid.Member(parameter);
        row.SupportsMakeDefault.ShouldBeFalse();
        row.ContextMenuEvents.Keys.ShouldNotContain("Make Default");
    }

    private static string Text(VariableGridHarness grid) =>
        (string)VariableGridHarness.StoredValue(grid.SelectedState.SelectedElement!, TextName)!;

    private static InstanceSave ShowCoveredParameters(VariableGridHarness grid)
    {
        GumExpressionService.Initialize();
        return ShaderVectorRowScenarioTests.ShowAVectorParameter(grid, arrange: card =>
        {
            Func<object, IReadOnlyList<ShaderParameterInfo>?> declared = ShaderParameterReader.Reader!;
            ShaderParameterReader.Reader = effect => declared(effect)!
                .Append(new ShaderParameterInfo("Bad__Name", ShaderParameterKind.Float, 1, ShaderParameterValue.FromFloat(1f))).ToList();
            ForcedCategoryRowScenarioTests.AddButtonBehavior(grid, card);
            StateSaveCategory category = grid.Project.AddCategory(card, "ButtonCategory");
            ShaderParameterCollection parameters = new ShaderParameterCollection();
            parameters.Set("Thickness", ShaderParameterValue.FromFloat(4f));
            parameters.Set("Tint", ShaderParameterValue.FromVector4(0.5f, 0.6f, 0.7f, 0.8f));
            parameters.Set("Bad__Name", ShaderParameterValue.FromFloat(3f));
            string text = ShaderParameterText.Format(parameters);
            card.GetDefaultStateOrThrow().SetValue(TextName, text, "string");
            grid.Project.AddState(card, category, "Enabled").SetValue(TextName, "Thickness=9.0", "string");
            grid.Project.AddState(card, category, "Disabled").SetValue(TextName, "Thickness=8.0", "string");
        });
    }
}
