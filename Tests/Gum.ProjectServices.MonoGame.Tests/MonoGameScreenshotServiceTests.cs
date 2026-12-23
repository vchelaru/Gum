using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices;
using Gum.ProjectServices.MonoGame;
using Gum.ProjectServices.Screenshot;
using Shouldly;
using SkiaSharp;

namespace Gum.ProjectServices.MonoGame.Tests;

/// <summary>
/// Tests for <see cref="MonoGameScreenshotService"/>, the monogame-backed (default) implementation
/// of <see cref="IScreenshotService"/> behind <c>gumcli screenshot</c>.
/// </summary>
/// <remarks>
/// <see cref="TakeScreenshot_FilledCircleScreen_WritesPngWithFillColorInExpectedRegion"/> pins the
/// fix for #4403: Circle instances (Apos.Shapes-backed on the monogame runtime) rendered with the
/// renderable's construction defaults — transparent fill, 1px white stroke — instead of the state's
/// actual fill/stroke, because <c>MonoGameScreenshotService</c> never called
/// <c>ShapeRenderer.Self.Initialize()</c>. Rectangle instances were unaffected since a plain
/// (non-rounded) Rectangle doesn't route through Apos.Shapes.
/// </remarks>
public class MonoGameScreenshotServiceTests : IDisposable
{
    private readonly string _tempDirectory;

    public MonoGameScreenshotServiceTests()
    {
        _tempDirectory = Path.Combine(
            Path.GetTempPath(), "GumMonoGameScreenshotTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDirectory);
    }

    [Fact]
    public void TakeScreenshot_FilledCircleScreen_WritesPngWithFillColorInExpectedRegion()
    {
        string projectPath = Path.Combine(_tempDirectory, "Project.gumx");

        ProjectCreator creator = new ProjectCreator();
        GumProjectSave project = creator.Create(projectPath);

        ScreenSave screen = new ScreenSave { Name = "Screen" };
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(defaultState);

        InstanceSave instance = new InstanceSave
        {
            Name = "CircleInstance",
            BaseType = "Circle",
            ParentContainer = screen,
        };
        screen.Instances.Add(instance);

        // Covers only the top-left quadrant of the 200x150 render, so a point inside the circle's
        // fill (50,50) and a point clearly outside (150,120) can be distinguished.
        defaultState.Variables.Add(new VariableSave { Name = "CircleInstance.X", Type = "float", Value = 0f, SetsValue = true });
        defaultState.Variables.Add(new VariableSave { Name = "CircleInstance.Y", Type = "float", Value = 0f, SetsValue = true });
        defaultState.Variables.Add(new VariableSave { Name = "CircleInstance.Width", Type = "float", Value = 100f, SetsValue = true });
        defaultState.Variables.Add(new VariableSave { Name = "CircleInstance.Height", Type = "float", Value = 100f, SetsValue = true });
        defaultState.Variables.Add(new VariableSave { Name = "CircleInstance.IsFilled", Type = "bool", Value = true, SetsValue = true });
        defaultState.Variables.Add(new VariableSave { Name = "CircleInstance.FillRed", Type = "int", Value = 255, SetsValue = true });
        defaultState.Variables.Add(new VariableSave { Name = "CircleInstance.FillGreen", Type = "int", Value = 0, SetsValue = true });
        defaultState.Variables.Add(new VariableSave { Name = "CircleInstance.FillBlue", Type = "int", Value = 0, SetsValue = true });
        defaultState.Variables.Add(new VariableSave { Name = "CircleInstance.FillAlpha", Type = "int", Value = 255, SetsValue = true });
        defaultState.Variables.Add(new VariableSave { Name = "CircleInstance.StrokeWidth", Type = "float", Value = 0f, SetsValue = true });

        project.Screens.Add(screen);
        project.ScreenReferences.Add(new ElementReference
        {
            Name = "Screen",
            ElementType = ElementType.Screen,
        });

        project.Save(projectPath, saveElements: true);

        string outputPath = Path.Combine(_tempDirectory, "Screen.png");
        MonoGameScreenshotService service = new MonoGameScreenshotService();

        ScreenshotResult result = service.TakeScreenshot(new ScreenshotRequest
        {
            ProjectPath = projectPath,
            ElementName = "Screen",
            OutputPath = outputPath,
            Width = 200,
            Height = 150,
        });

        result.Success.ShouldBeTrue(result.ErrorMessage);
        File.Exists(outputPath).ShouldBeTrue();

        using SKBitmap bitmap = SKBitmap.Decode(outputPath);
        bitmap.Width.ShouldBe(200);
        bitmap.Height.ShouldBe(150);

        SKColor inside = bitmap.GetPixel(50, 50);
        inside.Red.ShouldBeInRange((byte)245, (byte)255);
        inside.Green.ShouldBeLessThan((byte)10);
        inside.Blue.ShouldBeLessThan((byte)10);
        inside.Alpha.ShouldBeInRange((byte)245, (byte)255);

        // Outside the circle the background clear must stay fully transparent.
        SKColor outside = bitmap.GetPixel(150, 120);
        outside.Alpha.ShouldBeLessThan((byte)10);
    }

    // An IsRenderTarget container bakes into its own render target mid-draw. Switching the device
    // away from the screenshot's target and back must not discard what was already drawn there,
    // or the background clear comes back black.
    [Fact]
    public void TakeScreenshot_ScreenWithRenderTargetContainer_KeepsBackgroundColor()
    {
        string projectPath = Path.Combine(_tempDirectory, "Project.gumx");

        ProjectCreator creator = new ProjectCreator();
        GumProjectSave project = creator.Create(projectPath);

        ScreenSave screen = new ScreenSave { Name = "Screen" };
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(defaultState);
        screen.Instances.Add(new InstanceSave { Name = "RenderTargetContainer", BaseType = "Container", ParentContainer = screen });
        defaultState.Variables.Add(new VariableSave { Name = "RenderTargetContainer.Width", Type = "float", Value = 50f, SetsValue = true });
        defaultState.Variables.Add(new VariableSave { Name = "RenderTargetContainer.Height", Type = "float", Value = 50f, SetsValue = true });
        defaultState.Variables.Add(new VariableSave { Name = "RenderTargetContainer.IsRenderTarget", Type = "bool", Value = true, SetsValue = true });

        project.Screens.Add(screen);
        project.ScreenReferences.Add(new ElementReference { Name = "Screen", ElementType = ElementType.Screen });
        project.Save(projectPath, saveElements: true);

        string outputPath = Path.Combine(_tempDirectory, "Screen.png");
        ScreenshotResult result = new MonoGameScreenshotService().TakeScreenshot(new ScreenshotRequest
        {
            ProjectPath = projectPath,
            ElementName = "Screen",
            OutputPath = outputPath,
            Width = 200,
            Height = 150,
            BackgroundColor = new ScreenshotColor(0, 0, 255, 255),
        });

        result.Success.ShouldBeTrue(result.ErrorMessage);
        using SKBitmap bitmap = SKBitmap.Decode(outputPath);
        SKColor outsideContainer = bitmap.GetPixel(150, 120);
        outsideContainer.Blue.ShouldBeGreaterThan((byte)245);
        outsideContainer.Red.ShouldBeLessThan((byte)10);
    }

    // The project sits in one folder and its art beside it, as a game keeps them.
    [Theory]
    [InlineData("Sprite", "Project.gumx")]
    [InlineData("NineSlice", "Project.gumj")]
    public void TakeScreenshot_FileOutsideTheProjectFolderWithCustomRect_DrawsTheSlice(string type, string projectFile)
    {
        string spritesFolder = Path.Combine(_tempDirectory, "Sprites");
        Directory.CreateDirectory(spritesFolder);
        // Left half red, right half blue.
        using (SKBitmap sheet = new SKBitmap(8, 4))
        {
            sheet.Erase(SKColors.Red);
            sheet.Erase(SKColors.Blue, new SKRectI(4, 0, 8, 4));
            using FileStream stream = File.Create(Path.Combine(spritesFolder, "sheet.png"));
            sheet.Encode(stream, SKEncodedImageFormat.Png, 100).ShouldBeTrue();
        }
        string projectPath = Path.Combine(_tempDirectory, "Project", projectFile);
        Directory.CreateDirectory(Path.GetDirectoryName(projectPath)!);
        GumProjectSave project = new ProjectCreator().Create(projectPath);
        ScreenSave screen = new ScreenSave { Name = "Screen" };
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(defaultState);
        screen.Instances.Add(new InstanceSave { Name = "Slice", BaseType = type, ParentContainer = screen });
        defaultState.SetValue("Slice.SourceFile", "../Sprites/sheet.png", "string");
        defaultState.SetValue("Slice.TextureAddress", TextureAddress.Custom, "TextureAddress");
        defaultState.SetValue("Slice.TextureLeft", 4, "int");
        defaultState.SetValue("Slice.TextureTop", 0, "int");
        defaultState.SetValue("Slice.TextureWidth", 4, "int");
        defaultState.SetValue("Slice.TextureHeight", 4, "int");
        defaultState.SetValue("Slice.X", 10f, "float");
        defaultState.SetValue("Slice.Y", 10f, "float");
        defaultState.SetValue("Slice.Width", 4f, "float");
        defaultState.SetValue("Slice.WidthUnits", DimensionUnitType.Absolute, "DimensionUnitType");
        defaultState.SetValue("Slice.Height", 4f, "float");
        defaultState.SetValue("Slice.HeightUnits", DimensionUnitType.Absolute, "DimensionUnitType");
        project.Screens.Add(screen);
        project.ScreenReferences.Add(new ElementReference { Name = "Screen", ElementType = ElementType.Screen });
        project.Save(projectPath, saveElements: true);
        string outputPath = Path.Combine(_tempDirectory, "Screen.png");

        ScreenshotResult result = new MonoGameScreenshotService().TakeScreenshot(new ScreenshotRequest
        {
            ProjectPath = projectPath,
            ElementName = "Screen",
            OutputPath = outputPath,
            Width = 32,
            Height = 32,
            BackgroundColor = new ScreenshotColor(0, 0, 0, 255),
        });

        result.Success.ShouldBeTrue(result.ErrorMessage);
        using SKBitmap bitmap = SKBitmap.Decode(outputPath);
        for (int y = 0; y < 32; y++)
        {
            for (int x = 0; x < 32; x++)
            {
                bool isInside = x is >= 10 and < 14 && y is >= 10 and < 14;
                bitmap.GetPixel(x, y).ShouldBe(isInside ? SKColors.Blue : SKColors.Black, $"at ({x}, {y})");
            }
        }
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
    }
}
