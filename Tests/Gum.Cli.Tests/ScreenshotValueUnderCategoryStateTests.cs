using Gum.DataTypes;
using Gum.ProjectServices;
using Gum.Tests.Shared;
using Shouldly;
using SkiaSharp;

namespace Gum.Cli.Tests;

/// <summary>
/// <c>gumcli screenshot</c> draws the Width a game shows when a Forms control's category states set it too. A game runs the
/// same cases in <c>ValueUnderCategoryStateInGameTests</c> in MonoGameGum.Tests.
/// </summary>
public class ScreenshotValueUnderCategoryStateTests : BaseTestClass
{
    [Theory]
    [InlineData("ButtonStandard")]
    [InlineData("ScrollBar")]
    [InlineData("TextBox")]
    public void Screenshot_WidthOfAControlInAPanel_IsTheOneAGameShows(string control)
    {
        ValueUnderCategoryStateCase stateCase = ValueUnderCategoryStateCase.All.First(item => item.Control == control);
        string projectPath = Path.Combine(TempDirectory, "Project.gumx");
        new FormsTemplateCreator().Create(projectPath);
        GumProjectSave project = GumProjectSave.Load(projectPath, out _)!;
        (_, ElementSave element, InstanceSave? instance, string row, ScreenSave screen, bool shows) =
            stateCase.AddTo(project).Single(item => item.Place == "in Panel");
        ValueUnderCategoryStateCase.SetOwn(element, instance, row);
        project.ComponentReferences.Add(new ElementReference { Name = element.Name, ElementType = ElementType.Component });
        project.ScreenReferences.Add(new ElementReference { Name = screen.Name, ElementType = ElementType.Screen });
        project.Save(projectPath, saveElements: true);
        string outputPath = Path.Combine(TempDirectory, "Screen.png");

        CliTestHelper result = CliTestHelper.Run("screenshot", projectPath, screen.Name, "--output", outputPath,
            "--backend", "skia", "--background", "FF00FF", "--width", "200", "--height", "200");

        result.ExitCode.ShouldBe(0, result.StandardError);
        using SKBitmap bitmap = SKBitmap.Decode(outputPath);
        int drawnWidth = Enumerable.Range(0, bitmap.Width).Last(x =>
            Enumerable.Range(0, bitmap.Height).Any(y => bitmap.GetPixel(x, y) != SKColors.Magenta)) + 1;
        ((float)drawnWidth).ShouldBe(shows ? ValueUnderCategoryStateCase.Own : ValueUnderCategoryStateCase.InStates, tolerance: 1);
    }
}
