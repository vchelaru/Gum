using System.Runtime.InteropServices;
using Gum.ProjectServices;
using Shouldly;
using SkiaSharp;

namespace Gum.Cli.Tests;

/// <summary>An empty Parent that <c>gumcli edit</c> writes shows in <c>gumcli screenshot</c> (#9574).</summary>
public class EmptyParentEditAndScreenshotTests : BaseTestClass
{
    // Badge puts its red Icon in Box, 40 to the right. The edit takes it out, on an instance or in a derived component.
    [Theory]
    [InlineData("skia", null, null, 45)]
    [InlineData("skia", "Card", "Front.IconParent", 5)]
    [InlineData("skia", "Derived", "Icon.Parent", 5)]
    [InlineData("raylib", null, null, 45)]
    [InlineData("raylib", "Card", "Front.IconParent", 5)]
    [InlineData("raylib", "Derived", "Icon.Parent", 5)]
    public void Screenshot_AfterAnEditThatEmptiesTheParent_ShowsTheInstanceInItsComponent(
        string backend, string? element, string? variable, int iconX)
    {
        // raylib's window hangs on macOS (see ScreenshotCommandTests).
        if (backend == "raylib" && !RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            return;
        }

        string projectPath = Path.Combine(TempDirectory, "Project.gumx");
        new ProjectCreator().Create(projectPath);
        string operations = """
            { "op": "addComponent", "name": "Badge" },
            { "op": "addInstance", "element": "Badge", "name": "Icon", "type": "Rectangle" },
            { "op": "addInstance", "element": "Badge", "name": "Box", "type": "Container" },
            { "op": "setVariable", "element": "Badge", "name": "Box.X", "value": 40 },
            { "op": "setVariable", "element": "Badge", "name": "Icon.Width", "value": 10 },
            { "op": "setVariable", "element": "Badge", "name": "Icon.Height", "value": 10 },
            { "op": "setVariable", "element": "Badge", "name": "Icon.IsFilled", "value": true },
            { "op": "setVariable", "element": "Badge", "name": "Icon.FillRed", "value": 255 },
            { "op": "setVariable", "element": "Badge", "name": "Icon.FillGreen", "value": 0 },
            { "op": "setVariable", "element": "Badge", "name": "Icon.FillBlue", "value": 0 },
            { "op": "setVariable", "element": "Badge", "name": "Icon.Parent", "value": "Box" },
            { "op": "exposeVariable", "element": "Badge", "instance": "Icon", "variable": "Parent", "name": "IconParent" },
            { "op": "addComponent", "name": "Derived", "baseType": "Badge" },
            { "op": "addComponent", "name": "Card" },
            { "op": "addInstance", "element": "Card", "name": "Front", "type": "Badge" }
            """;
        if (element != null)
        {
            operations += $$""", { "op": "setVariable", "element": "{{element}}", "name": "{{variable}}", "value": "" }""";
        }
        string operationsPath = Path.Combine(TempDirectory, "ops.json");
        File.WriteAllText(operationsPath, $$"""{ "version": 1, "operations": [ {{operations}} ] }""");
        CliTestHelper edit = CliTestHelper.Run("edit", projectPath, operationsPath);
        edit.ExitCode.ShouldBe(0, edit.StandardError + edit.StandardOutput);

        string outputPath = Path.Combine(TempDirectory, "Shown.png");
        CliTestHelper result = CliTestHelper.Run("screenshot", projectPath, element ?? "Card", "--output", outputPath,
            "--backend", backend, "--background", "000000", "--width", "100", "--height", "50");

        result.ExitCode.ShouldBe(0, result.StandardError);
        using SKBitmap bitmap = SKBitmap.Decode(outputPath);
        new[] { 5, 45 }.Where(x => bitmap.GetPixel(x, 5).Red == 255).ShouldBe(new[] { iconX });
    }
}
