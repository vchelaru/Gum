using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices;
using Gum.Cli.Tests.EndToEnd;
using Shouldly;
using SkiaSharp;

namespace Gum.Cli.Tests;

/// <summary>
/// <c>gumcli screenshot --scale</c> (#8246) and <c>--set</c> (#8247), rendered through the headless skia backend.
/// Renders run gumcli as its own process: an in-process render builds its visuals from whatever runtime
/// types another backend's test registered earlier in this process.
/// </summary>
public class ScreenshotScaleAndOverrideTests : BaseTestClass
{
    [Fact]
    public void Screenshot_WithScale_UpscalesWithNearestNeighbor()
    {
        string projectPath = CreatePanelProject(withReference: false);
        string outputPath = Path.Combine(TempDirectory, "Panel.png");

        GumCliProcess result = GumCliProcess.Run(TempDirectory,
            "screenshot", projectPath, "Panel", "--output", outputPath, "--backend", "skia",
            "--background", "000000", "--width", "40", "--height", "16", "--scale", "3");

        result.ExitCode.ShouldBe(0, result.StandardError);
        using SKBitmap bitmap = SKBitmap.Decode(outputPath);
        bitmap.Width.ShouldBe(120);
        bitmap.Height.ShouldBe(48);
        // The 32-wide fill ends at source column 31, which covers output columns 93 to 95.
        bitmap.GetPixel(95, 47).ShouldBe(SKColors.White);
        bitmap.GetPixel(96, 0).ShouldBe(SKColors.Black);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-2")]
    [InlineData("1.5")]
    [InlineData("big")]
    public void Screenshot_WithInvalidScale_ReturnsExitCode2(string scale)
    {
        string projectPath = CreatePanelProject(withReference: false);

        CliTestHelper result = CliTestHelper.Run(
            "screenshot", projectPath, "Panel", "--backend", "skia", "--scale", scale);

        result.ExitCode.ShouldBe(2);
        result.StandardError.ShouldContain($"Invalid --scale value '{scale}'");
    }

    [Theory]
    [InlineData("Panel", "Width=50", 50)]
    [InlineData("Screen", "Panel.Width=50", 50)]
    [InlineData("Panel", "SizeState=Big", 80)]
    [InlineData("Screen", "Panel.SizeState=Big", 80)]
    [InlineData("FrameScreen", "Frame.Inner.SizeState=Big", 80)]
    [InlineData("FrameScreen", "Frame.Inner.Fill.Width=8", 40)]
    public void Screenshot_WithSet_RendersOverriddenValueWithoutSaving(string element, string set, int expectedWidth)
    {
        string projectPath = CreatePanelProject(withReference: false);
        Dictionary<string, string> filesBefore = ReadProjectFiles();

        GumCliProcess result = RenderWithSets(projectPath, element, out SKBitmap bitmap, set);

        using (bitmap)
        {
            result.ExitCode.ShouldBe(0, result.StandardError);
            bitmap.GetPixel(expectedWidth - 2, 8).ShouldBe(SKColors.White);
            bitmap.GetPixel(expectedWidth + 2, 8).ShouldBe(SKColors.Black);
        }
        ReadProjectFiles().ShouldBe(filesBefore);
    }

    // A category named like a GumCommon enum types its selector with that name, which must still take state names.
    [Theory]
    [InlineData("InputDevice", "Panel")]
    [InlineData("InputDevice", "Screen")]
    [InlineData("Orientation", "Panel")]
    [InlineData("Orientation", "Screen")]
    [InlineData("Foo", "Panel")]
    public void Screenshot_WithSetOnCategoryNamedLikeAType_RendersTheState(string categoryName, string element)
    {
        string projectPath = CreatePanelProject(withReference: false, sizeCategoryName: categoryName);
        string set = (element == "Screen" ? "Panel." : "") + categoryName + "State=Big";

        GumCliProcess result = RenderWithSets(projectPath, element, out SKBitmap bitmap, set);

        using (bitmap)
        {
            result.ExitCode.ShouldBe(0, result.StandardError);
            bitmap.GetPixel(78, 8).ShouldBe(SKColors.White);
            bitmap.GetPixel(82, 8).ShouldBe(SKColors.Black);
        }
    }

    [Theory]
    [InlineData("Screen", "Panel.Fill.Visible=false")]
    [InlineData("Frame", "Inner.Fill.Visible=false")]
    [InlineData("FrameScreen", "Frame.Inner.Fill.Visible=false")]
    public void Screenshot_WithSetThroughNestedInstances_RendersOverriddenValueWithoutSaving(string element, string set)
    {
        string projectPath = CreatePanelProject(withReference: false);
        Dictionary<string, string> filesBefore = ReadProjectFiles();

        GumCliProcess plain = RenderWithSets(projectPath, element, out SKBitmap plainBitmap);
        using (plainBitmap)
        {
            plain.ExitCode.ShouldBe(0, plain.StandardError);
            plainBitmap.GetPixel(10, 8).ShouldBe(SKColors.White);
        }
        GumCliProcess result = RenderWithSets(projectPath, element, out SKBitmap bitmap, set);
        using (bitmap)
        {
            result.ExitCode.ShouldBe(0, result.StandardError);
            bitmap.GetPixel(10, 8).ShouldBe(SKColors.Black);
        }
        ReadProjectFiles().ShouldBe(filesBefore);
    }

    // DeepScreen stores the value in its Default state, or in the state Narrow of its category Preview.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Screenshot_WithStoredValueThreeInstancesDeep_DrawsItLikeSet(bool inCategoryState)
    {
        const string name = "Outer.Frame.Inner.Fill.Width";
        string projectPath = CreatePanelProject(withReference: false);
        AddDeepScreen(projectPath, inCategoryState ? null : name, inCategoryState ? name : null);
        GumCliProcess stored = RenderWithSets(projectPath, "DeepScreen", out SKBitmap storedBitmap,
            inCategoryState ? new[] { "PreviewState=Narrow" } : Array.Empty<string>());
        AddDeepScreen(projectPath, defaultVariable: null, categoryVariable: null);
        GumCliProcess set = RenderWithSets(projectPath, "DeepScreen", out SKBitmap setBitmap, name + "=8");

        using (storedBitmap)
        using (setBitmap)
        {
            stored.ExitCode.ShouldBe(0, stored.StandardError);
            set.ExitCode.ShouldBe(0, set.StandardError);
            // Fill is as wide as the 32-wide panel plus its Width.
            storedBitmap.GetPixel(38, 8).ShouldBe(SKColors.White);
            storedBitmap.GetPixel(42, 8).ShouldBe(SKColors.Black);
            storedBitmap.Bytes.ShouldBe(setBitmap.Bytes);
        }
    }

    [Fact]
    public void Screenshot_WithSetOnScreenCategory_RendersTheState()
    {
        string projectPath = CreatePanelProject(withReference: false);
        AddKindsScreen(projectPath);

        GumCliProcess result = RenderWithSets(projectPath, "KindsScreen", out SKBitmap bitmap, "PreviewTopState=ShowA");

        using (bitmap)
        {
            result.ExitCode.ShouldBe(0, result.StandardError);
            bitmap.GetPixel(30, 8).ShouldBe(SKColors.White, "A is shown");
            bitmap.GetPixel(66, 8).ShouldBe(SKColors.Black, "B stays hidden");
        }
    }

    [Theory]
    [InlineData("Narrow", 8)]
    [InlineData("Wide", 40)]
    public void Screenshot_WithTwoScreenCategorySets_AppliesBoth(string innerState, int expectedWidth)
    {
        string projectPath = CreatePanelProject(withReference: false);
        AddKindsScreen(projectPath);
        string top = "PreviewTopState=ShowA";
        string inner = "PreviewInnerState=" + innerState;

        GumCliProcess result = RenderWithSets(projectPath, "KindsScreen", out SKBitmap bitmap, top, inner);
        GumCliProcess swapped = RenderWithSets(projectPath, "KindsScreen", out SKBitmap swappedBitmap, inner, top);

        using (bitmap)
        using (swappedBitmap)
        {
            result.ExitCode.ShouldBe(0, result.StandardError);
            swapped.ExitCode.ShouldBe(0, swapped.StandardError);
            bitmap.GetPixel(30, 8).ShouldBe(SKColors.White, "A is shown");
            bitmap.GetPixel(64 + expectedWidth - 2, 8).ShouldBe(SKColors.White, "B is shown");
            bitmap.GetPixel(64 + expectedWidth + 2, 8).ShouldBe(SKColors.Black, "B ends at its state's width");
            swappedBitmap.Bytes.ShouldBe(bitmap.Bytes);
        }
    }

    // Screen KindsScreen holds two hidden Panels, A at X 0 and B at X 64, and two categories: PreviewTop shows A, and
    // PreviewInner shows B with its Fill 8 (Narrow) or 40 (Wide) wide.
    private static void AddKindsScreen(string projectPath)
    {
        GumProjectSave project = new ProjectLoader().Load(projectPath).Project!;
        ScreenSave screen = new ScreenSave { Name = "KindsScreen" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(state);
        screen.Instances.Add(new InstanceSave { Name = "A", BaseType = "Panel", ParentContainer = screen });
        screen.Instances.Add(new InstanceSave { Name = "B", BaseType = "Panel", ParentContainer = screen });
        state.SetValue("A.Visible", false, "bool");
        state.SetValue("B.Visible", false, "bool");
        state.SetValue("B.X", 64f, "float");
        state.SetValue("B.Fill.WidthUnits", DimensionUnitType.Absolute, "DimensionUnitType");

        StateSave showA = new StateSave { Name = "ShowA", ParentContainer = screen };
        showA.SetValue("A.Visible", true, "bool");
        screen.Categories.Add(new StateSaveCategory { Name = "PreviewTop", States = { showA } });

        StateSaveCategory inner = new StateSaveCategory { Name = "PreviewInner" };
        foreach ((string name, float width) in new[] { ("Narrow", 8f), ("Wide", 40f) })
        {
            StateSave innerState = new StateSave { Name = name, ParentContainer = screen };
            innerState.SetValue("B.Visible", true, "bool");
            innerState.SetValue("B.Fill.Width", width, "float");
            inner.States.Add(innerState);
        }
        screen.Categories.Add(inner);

        project.Screens.Add(screen);
        project.ScreenReferences.Add(new ElementReference { Name = "KindsScreen", ElementType = ElementType.Screen });
        project.Save(projectPath, saveElements: true);
    }

    // Component Outer holds a Frame, and DeepScreen an Outer. Replaces the ones an earlier call added.
    private static void AddDeepScreen(string projectPath, string? defaultVariable, string? categoryVariable)
    {
        GumProjectSave project = new ProjectLoader().Load(projectPath).Project!;
        project.Screens.RemoveAll(item => item.Name == "DeepScreen");
        project.ScreenReferences.RemoveAll(item => item.Name == "DeepScreen");
        if (project.Components.All(item => item.Name != "Outer"))
        {
            ComponentSave outer = new ComponentSave { Name = "Outer", BaseType = "Container" };
            outer.States.Add(new StateSave { Name = "Default", ParentContainer = outer });
            outer.Instances.Add(new InstanceSave { Name = "Frame", BaseType = "Frame", ParentContainer = outer });
            project.Components.Add(outer);
            project.ComponentReferences.Add(new ElementReference { Name = "Outer", ElementType = ElementType.Component });
        }
        ScreenSave screen = new ScreenSave { Name = "DeepScreen" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(state);
        screen.Instances.Add(new InstanceSave { Name = "Outer", BaseType = "Outer", ParentContainer = screen });
        StateSave narrow = new StateSave { Name = "Narrow", ParentContainer = screen };
        screen.Categories.Add(new StateSaveCategory { Name = "Preview", States = { narrow } });
        if (defaultVariable != null)
        {
            state.SetValue(defaultVariable, 8f, "float");
        }
        if (categoryVariable != null)
        {
            narrow.SetValue(categoryVariable, 8f, "float");
        }
        project.Screens.Add(screen);
        project.ScreenReferences.Add(new ElementReference { Name = "DeepScreen", ElementType = ElementType.Screen });
        project.Save(projectPath, saveElements: true);
    }

    [Theory]
    [InlineData("Frame.Missing.Fill.Visible=false", "\"Frame\" has no instance named \"Missing\".")]
    [InlineData("Frame.Inner.Missing.Visible=false", "\"Panel\" has no instance named \"Missing\".")]
    [InlineData("Frame.Inner.Fill.Bogus=5", "\"Rectangle\" has no variable named \"Bogus\", so \"Frame.Inner.Fill.Bogus\" cannot be set.")]
    [InlineData("Frame.Inner.Bogus=5", "\"Panel\" has no variable named \"Bogus\", so \"Frame.Inner.Bogus\" cannot be set.")]
    [InlineData("Frame.Inner.SizeState=Huge", "\"Huge\" is not a state of category \"Size\", so \"Frame.Inner.SizeState\" cannot be set.")]
    public void Screenshot_WithNestedSetThatCannotApply_NamesTheBadSegment(string set, string expectedError)
    {
        string projectPath = CreatePanelProject(withReference: false);

        GumCliProcess result = RenderWithSets(projectPath, "FrameScreen", out SKBitmap? bitmap, set);

        bitmap?.Dispose();
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain($"--set {set}: {expectedError}");
    }

    [Fact]
    public void Screenshot_WithSetOnReferencedVariable_UpdatesReferencingVariable()
    {
        string projectPath = CreatePanelProject(withReference: true);

        GumCliProcess result = RenderWithSets(projectPath, "Panel", out SKBitmap bitmap, "BarWidth=60");

        using (bitmap)
        {
            result.ExitCode.ShouldBe(0, result.StandardError);
            // Width = BarWidth, so the stored width of 32 follows BarWidth to 60.
            bitmap.GetPixel(58, 8).ShouldBe(SKColors.White);
            bitmap.GetPixel(62, 8).ShouldBe(SKColors.Black);
        }
    }

    [Fact]
    public void Screenshot_WithSetNumberOnStringVariable_AppliesItAsText()
    {
        string projectPath = CreatePanelProject(withReference: true, label: "");
        GumCliProcess overridden = RenderWithSets(projectPath, "Panel", out SKBitmap overriddenBitmap, "Label=123");
        GumCliProcess empty = RenderWithSets(projectPath, "Panel", out SKBitmap emptyBitmap);
        CreatePanelProject(withReference: true, label: "123");
        GumCliProcess stored = RenderWithSets(projectPath, "Panel", out SKBitmap storedBitmap);

        using (overriddenBitmap)
        using (emptyBitmap)
        using (storedBitmap)
        {
            overridden.ExitCode.ShouldBe(0, overridden.StandardError);
            empty.ExitCode.ShouldBe(0, empty.StandardError);
            stored.ExitCode.ShouldBe(0, stored.StandardError);
            // Label is exposed as Caption.Text, so the override must draw the same text a stored "123" draws.
            overriddenBitmap.Bytes.ShouldBe(storedBitmap.Bytes);
            overriddenBitmap.Bytes.ShouldNotBe(emptyBitmap.Bytes);
        }
    }

    [Theory]
    [InlineData("Missing.Width=5", "\"Panel\" has no instance named \"Missing\".")]
    [InlineData("Bogus=5", "\"Panel\" has no variable named \"Bogus\".")]
    [InlineData("Fill.Bogus=5", "\"Rectangle\" has no variable named \"Bogus\", so \"Fill.Bogus\" cannot be set.")]
    [InlineData("Width=wide", "\"wide\" is not a valid float value for \"Width\".")]
    [InlineData("SizeState=Huge", "\"Huge\" is not a state of category \"Size\", so \"SizeState\" cannot be set.")]
    [InlineData("State=Typo", "\"Panel\" has no uncategorized state named \"Typo\", so \"State\" cannot be set.")]
    public void Screenshot_WithSetThatCannotApply_ReturnsExitCode1(string set, string expectedError)
    {
        string projectPath = CreatePanelProject(withReference: false);

        GumCliProcess result = RenderWithSets(projectPath, "Panel", out SKBitmap? bitmap, set);

        bitmap?.Dispose();
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain($"--set {set}: {expectedError}");
    }

    [Fact]
    public void Screenshot_WithSetOnScreenCategory_UnknownState_ReturnsExitCode1()
    {
        string projectPath = CreatePanelProject(withReference: false);
        AddKindsScreen(projectPath);

        GumCliProcess result = RenderWithSets(projectPath, "KindsScreen", out SKBitmap? bitmap, "PreviewTopState=Huge");

        bitmap?.Dispose();
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain(
            "--set PreviewTopState=Huge: \"Huge\" is not a state of category \"PreviewTop\", so \"PreviewTopState\" cannot be set.");
    }

    [Fact]
    public void Screenshot_WithSetMissingEquals_ReturnsExitCode2()
    {
        string projectPath = CreatePanelProject(withReference: false);

        CliTestHelper result = CliTestHelper.Run(
            "screenshot", projectPath, "Panel", "--backend", "skia", "--set", "Width");

        result.ExitCode.ShouldBe(2);
        result.StandardError.ShouldContain("Invalid --set value 'Width'");
    }

    // #9455: with the project's whole-pixel layout on, 10.6 draws exactly as 11 does.
    [Fact]
    public void ScreenshotAndSvg_WithWholePixelLayoutInTheProject_DrawOnWholePixels()
    {
        string projectPath = CreatePanelProject(withReference: false);
        (byte[] Png, string Svg) whole = RenderPanelAt(projectPath, "11", snap: "false");
        (byte[] Png, string Svg) fractional = RenderPanelAt(projectPath, "10.6", snap: "false");
        (byte[] Png, string Svg) snapped = RenderPanelAt(projectPath, "10.6", snap: "true");

        fractional.Png.ShouldNotBe(whole.Png);
        fractional.Svg.ShouldNotBe(whole.Svg);
        snapped.Png.ShouldBe(whole.Png);
        snapped.Svg.ShouldBe(whole.Svg);
    }

    private (byte[] Png, string Svg) RenderPanelAt(string projectPath, string x, string snap)
    {
        string operations = Path.Combine(TempDirectory, "ops.json");
        File.WriteAllText(operations, "{ \"version\": 1, \"operations\": [ "
            + "{ \"op\": \"setVariable\", \"element\": \"Screen\", \"name\": \"Panel.X\", \"value\": " + x + " }, "
            + "{ \"op\": \"setProjectProperty\", \"name\": \"SnapLayoutToWholePixels\", \"value\": " + snap + " } ] }");
        CliTestHelper.Run("edit", projectPath, operations).ExitCode.ShouldBe(0);
        GumCliProcess png = RenderWithSets(projectPath, "Screen", out SKBitmap bitmap);
        using (bitmap)
        {
            png.ExitCode.ShouldBe(0, png.StandardError);
            string svgPath = Path.Combine(TempDirectory, "Render.svg");
            GumCliProcess svg = GumCliProcess.Run(TempDirectory, "svg", projectPath, "Screen", "--output", svgPath);
            svg.ExitCode.ShouldBe(0, svg.StandardError);
            return (bitmap.Bytes, File.ReadAllText(svgPath));
        }
    }

    private GumCliProcess RenderWithSets(string projectPath, string element, out SKBitmap bitmap, params string[] sets)
    {
        string outputPath = Path.Combine(TempDirectory, "Render.png");
        List<string> args = new List<string>
        {
            "screenshot", projectPath, element, "--output", outputPath,
            "--backend", "skia", "--background", "000000", "--width", "128", "--height", "16",
        };
        foreach (string set in sets)
        {
            args.Add("--set");
            args.Add(set);
        }

        GumCliProcess result = GumCliProcess.Run(TempDirectory, args.ToArray());
        bitmap = File.Exists(outputPath) ? SKBitmap.Decode(outputPath) : null!;
        return result;
    }

    private Dictionary<string, string> ReadProjectFiles() =>
        Directory.GetFiles(TempDirectory, "*", SearchOption.AllDirectories)
            .Where(path => !path.EndsWith(".png"))
            .ToDictionary(path => path, path => System.Convert.ToBase64String(File.ReadAllBytes(path)));

    /// <summary>
    /// Builds component Panel (Width 32, Height 16, a white filled Rectangle Fill that fills its width, and a
    /// category Size (named <paramref name="sizeCategoryName"/>) whose state Big sets Width to 80) and a Screen with a Panel instance. With
    /// <paramref name="withReference"/>, Panel also has a float custom variable BarWidth = 32 with the reference
    /// <c>Width = BarWidth</c>, and a Text instance Caption at X 64 whose Text is exposed as Label, set to
    /// <paramref name="label"/>. Component Frame holds a Panel instance Inner, and Screen FrameScreen holds a Frame
    /// instance Frame, for paths through nested instances.
    /// </summary>
    private string CreatePanelProject(bool withReference, string label = "", string sizeCategoryName = "Size")
    {
        string projectPath = Path.Combine(TempDirectory, "Project.gumx");
        GumProjectSave project = new ProjectCreator().Create(projectPath);

        ComponentSave panel = new ComponentSave { Name = "Panel", BaseType = "Container" };
        StateSave panelState = new StateSave { Name = "Default", ParentContainer = panel };
        panel.States.Add(panelState);
        panel.Instances.Add(new InstanceSave { Name = "Fill", BaseType = "Rectangle", ParentContainer = panel });
        panelState.Variables.Add(new VariableSave { Name = "Width", Type = "float", Value = 32f, SetsValue = true });
        panelState.Variables.Add(new VariableSave { Name = "Height", Type = "float", Value = 16f, SetsValue = true });
        panelState.Variables.Add(new VariableSave { Name = "Fill.Width", Type = "float", Value = 0f, SetsValue = true });
        panelState.Variables.Add(new VariableSave
        {
            Name = "Fill.WidthUnits", Type = "DimensionUnitType", Value = DimensionUnitType.RelativeToParent, SetsValue = true,
        });
        panelState.Variables.Add(new VariableSave { Name = "Fill.Height", Type = "float", Value = 16f, SetsValue = true });
        panelState.Variables.Add(new VariableSave { Name = "Fill.IsFilled", Type = "bool", Value = true, SetsValue = true });
        if (withReference)
        {
            panelState.Variables.Add(new VariableSave
            {
                Name = "BarWidth", Type = "float", Value = 32f, IsCustomVariable = true, SetsValue = true,
            });
            panel.Instances.Add(new InstanceSave { Name = "Caption", BaseType = "Text", ParentContainer = panel });
            panelState.Variables.Add(new VariableSave { Name = "Caption.X", Type = "float", Value = 64f, SetsValue = true });
            panelState.Variables.Add(new VariableSave
            {
                Name = "Caption.Text", Type = "string", Value = label, ExposedAsName = "Label", SetsValue = true,
            });
            panelState.VariableLists.Add(new VariableListSave<string>
            {
                Name = "VariableReferences", Type = "string", Value = new List<string> { "Width = BarWidth" },
            });
        }

        StateSaveCategory size = new StateSaveCategory { Name = sizeCategoryName };
        StateSave big = new StateSave { Name = "Big", ParentContainer = panel };
        big.Variables.Add(new VariableSave { Name = "Width", Type = "float", Value = 80f, SetsValue = true });
        size.States.Add(big);
        panel.Categories.Add(size);

        ScreenSave screen = new ScreenSave { Name = "Screen" };
        StateSave screenState = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(screenState);
        screen.Instances.Add(new InstanceSave { Name = "Panel", BaseType = "Panel", ParentContainer = screen });

        ComponentSave frame = new ComponentSave { Name = "Frame", BaseType = "Container" };
        frame.States.Add(new StateSave { Name = "Default", ParentContainer = frame });
        frame.Instances.Add(new InstanceSave { Name = "Inner", BaseType = "Panel", ParentContainer = frame });

        ScreenSave frameScreen = new ScreenSave { Name = "FrameScreen" };
        frameScreen.States.Add(new StateSave { Name = "Default", ParentContainer = frameScreen });
        frameScreen.Instances.Add(new InstanceSave { Name = "Frame", BaseType = "Frame", ParentContainer = frameScreen });

        foreach (ComponentSave component in new[] { panel, frame })
        {
            project.Components.Add(component);
            project.ComponentReferences.Add(new ElementReference { Name = component.Name, ElementType = ElementType.Component });
        }
        foreach (ScreenSave screenSave in new[] { screen, frameScreen })
        {
            project.Screens.Add(screenSave);
            project.ScreenReferences.Add(new ElementReference { Name = screenSave.Name, ElementType = ElementType.Screen });
        }
        project.Save(projectPath, saveElements: true);

        return projectPath;
    }
}
