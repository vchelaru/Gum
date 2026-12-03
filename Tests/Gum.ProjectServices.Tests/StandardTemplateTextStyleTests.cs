using System;
using System.IO;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Shouldly;

namespace Gum.ProjectServices.Tests;

/// <summary>
/// The Standard Forms template draws its text at 18, regular for text and bold for buttons, the same as
/// code-only V3 (#8471). Checks the reference each control reads and the value saved from it.
/// </summary>
public class StandardTemplateTextStyleTests
{
    [Theory]
    [InlineData("Controls/ButtonStandard", "TextInstance.", "Strong", true)]
    [InlineData("Controls/ButtonConfirm", "TextInstance.", "Strong", true)]
    [InlineData("Controls/ButtonDeny", "TextInstance.", "Strong", true)]
    [InlineData("Controls/ToggleButton", "TextInstance.", "Strong", true)]
    [InlineData("Controls/Label", "", "Normal", false)]
    [InlineData("Controls/CheckBox", "TextInstance.", "Normal", false)]
    [InlineData("Controls/TextBox", "TextInstance.", "Normal", false)]
    public void Text_ShouldReadTheStyleAndSave18(string componentName, string prefix, string expectedStyle, bool expectedBold)
    {
        StandardElementsManager.Self.Initialize();
        string projectPath = Path.Combine(FindRepoRoot(),
            "Tools", "Gum.ProjectServices", "Templates", "FormsTemplate", "GumProject.gumx");
        ProjectLoadResult result = new ProjectLoader().Load(projectPath);
        result.Success.ShouldBeTrue();
        StateSave state = result.Project!.Components.Single(c => c.Name == componentName).DefaultState!;

        VariableListSave references = state.VariableLists.Single(v => v.Name == prefix + "VariableReferences");
        references.ValueAsIList!.Cast<string>().ShouldContain($"FontSize = Components/Styles.{expectedStyle}.FontSize", componentName);
        Convert.ToInt32(state.GetValue(prefix + "FontSize")).ShouldBe(18, componentName);
        ((bool?)state.GetValue(prefix + "IsBold") ?? false).ShouldBe(expectedBold, componentName);
    }

    private static string FindRepoRoot()
    {
        string? current = AppContext.BaseDirectory;
        while (current != null)
        {
            if (Directory.Exists(Path.Combine(current, "Tools", "Gum.ProjectServices", "Templates")))
            {
                return current;
            }
            current = Path.GetDirectoryName(current);
        }
        throw new InvalidOperationException("could not locate repo root from " + AppContext.BaseDirectory);
    }
}
