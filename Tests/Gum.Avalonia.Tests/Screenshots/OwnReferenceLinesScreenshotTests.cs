using AvaloniaDataUi.Controls;
using Gum.Avalonia.Tests.Harness;
using Gum.Avalonia.Tests.VariableGrid;
using Gum.DataTypes;
using Gum.DataTypes.Variables;

namespace Gum.Avalonia.Tests.Screenshots;

/// <summary>
/// An instance whose component state holds <c>Width = Height</c>, before and after <c>X = Y</c> is added to the instance
/// (<c>GUM_SCREENSHOT_DIR=&lt;folder&gt; dotnet test --filter OwnReferenceLinesScreenshotTests</c>).
/// </summary>
[Trait("Category", PrScreenshot.Category)]
public class OwnReferenceLinesScreenshotTests
{
    [Fact]
    public void InstanceOfAStyledComponent_ShowsItsOwnLines() => PrScreenshot.Run(() =>
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave icon = grid.Project.AddComponent("Icon");
        StateSave unique = grid.Project.AddState(icon, grid.Project.AddCategory(icon, "Style"), "Unique");
        unique.SetValue("Height", 44f, "float");
        unique.SetValue("Width", 44f, "float");
        unique.VariableLists.Add(new VariableListSave<string>
        {
            Name = "VariableReferences",
            Type = "string",
            Value = new List<string> { "Width = Height" },
        });
        ComponentSave card = grid.Project.AddComponent("Card");
        InstanceSave one = grid.Project.AddInstance(card, "One", "Icon");
        card.GetDefaultStateOrThrow().SetValue("One.StyleState", "Unique", "Style");
        grid.Select(card);
        grid.Select(one);
        PrScreenshot.SaveWindowAtZoomLevels(grid.Input.Window, "9558-selected");

        string shown = grid.Editor<StringListTextBoxDisplay>("VariableReferences").EditorTextBox.Text ?? "";
        grid.TypeLinesAndApply("VariableReferences", shown.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Append("X = Y").ToArray());
        PrScreenshot.SaveWindowAtZoomLevels(grid.Input.Window, "9558-line-added");
    });
}
