using Gum.DataTypes;
using Gum.Forms.Controls;
using Shouldly;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// Every shipped ComboBox template carries sample text for the tool's canvas, and the control clears it
/// when it is created, so a game never shows it (#9454).
/// </summary>
public class ComboBoxSampleTextTests : FileThemeInputTestBase
{
    // Read from disk so a new theme is covered without editing this class. "" is the standard template.
    public static IEnumerable<object[]> ShippedThemes() =>
        Directory.GetDirectories(Path.Combine(LocateRepoRoot(), "Tools", "Gum.ProjectServices", "Templates", "FormsThemes"))
            .Select(directory => Path.GetFileName(directory))
            .Prepend("")
            .Select(theme => new object[] { theme });

    [Theory]
    [MemberData(nameof(ShippedThemes))]
    public void ComboBox_TemplateHasSampleText_ControlStartsEmpty(string theme)
    {
        GumProjectSave project = LoadTheme(theme);
        ComponentSave template = project.Components.Single(item => item.Name == ComponentName(project, "ComboBox"));

        ComboBox comboBox = Place<ComboBox>(project, "ComboBox");

        template.DefaultState.GetValue("TextInstance.Text").ShouldBe("(Sample Item)", Label(theme));
        comboBox.Text.ShouldBeNullOrEmpty(Label(theme));
    }
}
