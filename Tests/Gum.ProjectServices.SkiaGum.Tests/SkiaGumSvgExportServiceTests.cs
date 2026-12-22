using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices;
using Gum.ProjectServices.SvgExport;
using Gum.Wireframe;
using RenderingLibrary.Graphics;
using Shouldly;
using System.Globalization;
using System.Xml.Linq;

namespace Gum.ProjectServices.SkiaGum.Tests;

/// <summary>
/// Tests for <see cref="SkiaGumSvgExportService"/>, the SkiaGum-backed implementation of
/// <see cref="ISvgExportService"/> that <c>gumcli svg</c> and the tool's File ▸ Export use.
/// </summary>
public class SkiaGumSvgExportServiceTests : IDisposable
{
    // SVG tags emitted by SkiaSharp's SKSvgCanvas for the various shape draw calls
    // (DrawRoundRect/DrawRect → rect, DrawPath → path, DrawOval/DrawCircle → ellipse/circle,
    // DrawLine → line). A standard shape type that renders nothing produces none of these.
    private static readonly string[] DrawElementTags =
        { "<rect", "<path", "<ellipse", "<circle", "<polygon", "<line", "<image" };

    private readonly string _tempDirectory;

    public SkiaGumSvgExportServiceTests()
    {
        _tempDirectory = Path.Combine(
            Path.GetTempPath(), "GumSvgExportTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDirectory);
    }

    // Regression test for issue #3259: a Rectangle (filled rounded rectangle) instance was
    // dropped entirely from the exported SVG because SkiaGum never registered a runtime for
    // the "Rectangle" standard base type, so no renderable was created to draw.
    [Fact]
    public void ExportSvg_FilledRectangleScreen_ShouldContainShapeElement()
    {
        string svg = ExportScreenWithInstance(
            "Rectangle",
            new VariableSave { Name = "ShapeInstance.X", Type = "float", Value = 10f, SetsValue = true },
            new VariableSave { Name = "ShapeInstance.Y", Type = "float", Value = 10f, SetsValue = true },
            new VariableSave { Name = "ShapeInstance.Width", Type = "float", Value = 100f, SetsValue = true },
            new VariableSave { Name = "ShapeInstance.Height", Type = "float", Value = 80f, SetsValue = true },
            new VariableSave { Name = "ShapeInstance.IsFilled", Type = "bool", Value = true, SetsValue = true },
            new VariableSave { Name = "ShapeInstance.CornerRadius", Type = "float", Value = 18f, SetsValue = true },
            new VariableSave { Name = "ShapeInstance.FillRed", Type = "int", Value = 0, SetsValue = true },
            new VariableSave { Name = "ShapeInstance.FillGreen", Type = "int", Value = 7, SetsValue = true },
            new VariableSave { Name = "ShapeInstance.FillBlue", Type = "int", Value = 255, SetsValue = true },
            new VariableSave { Name = "ShapeInstance.FillAlpha", Type = "int", Value = 255, SetsValue = true });

        bool hasShape = svg.Contains("<rect") || svg.Contains("<path");
        hasShape.ShouldBeTrue(
            $"Expected the exported SVG to contain a rectangle shape element, but it did not.{Environment.NewLine}SVG:{Environment.NewLine}{svg}");
    }

    // Broader guard for the same bug class as #3259 (a shape standard type silently dropped from
    // SVG export because its runtime was never registered in SkiaGum). These are the shape standard
    // types that ProjectCreator seeds into a v3 project AND that self-render a visible outline from
    // nothing but a size — so the exported SVG must contain a draw element. (Arc/ColoredCircle/
    // RoundedRectangle are current shapes too, but not part of a v3 seed — see the Arc test below
    // for how a project that uses one carries its own standard. Container renders nothing by
    // default; Sprite/NineSlice/Polygon/Text need content a bare instance lacks.)
    [Theory]
    [InlineData("Rectangle")]
    [InlineData("Circle")]
    public void ExportSvg_ShapeStandardType_ShouldRenderADrawElement(string baseType)
    {
        string svg = ExportScreenWithInstance(
            baseType,
            new VariableSave { Name = "ShapeInstance.X", Type = "float", Value = 10f, SetsValue = true },
            new VariableSave { Name = "ShapeInstance.Y", Type = "float", Value = 10f, SetsValue = true },
            new VariableSave { Name = "ShapeInstance.Width", Type = "float", Value = 100f, SetsValue = true },
            new VariableSave { Name = "ShapeInstance.Height", Type = "float", Value = 80f, SetsValue = true });

        bool hasDrawElement = DrawElementTags.Any(svg.Contains);
        hasDrawElement.ShouldBeTrue(
            $"Expected the exported SVG for a '{baseType}' instance to contain a draw element, but it did not.{Environment.NewLine}SVG:{Environment.NewLine}{svg}");
    }

    // Arc is a current shapes-library standard type (NOT deprecated — only ColoredRectangle is, per
    // StandardElementsManager._deprecatedStandardTypeNames). Unlike Rectangle/Circle it is not part
    // of ProjectCreator's v3 seed, so a project that uses an Arc ships its own Arc standard element.
    // Seed one with GetArcState's real defaults (Thickness 10, StartAngle 0, SweepAngle 90) and
    // confirm the Arc renders through SkiaGum's SVG export — i.e. its runtime is registered like
    // Rectangle's now is. (A bare Arc instance with no seeded standard exports nothing, but that is
    // a missing-base-element fixture condition, not a render gap.)
    [Fact]
    public void ExportSvg_ArcInstance_WithSeededStandard_ShouldRenderADrawElement()
    {
        StandardElementSave arcStandard = new StandardElementSave { Name = "Arc" };
        StateSave arcState = new StateSave { Name = "Default", ParentContainer = arcStandard };
        arcStandard.States.Add(arcState);
        arcState.Variables.Add(new VariableSave { Name = "Thickness", Type = "float", Value = 10f, SetsValue = true });
        arcState.Variables.Add(new VariableSave { Name = "StartAngle", Type = "float", Value = 0f, SetsValue = true });
        arcState.Variables.Add(new VariableSave { Name = "SweepAngle", Type = "float", Value = 90f, SetsValue = true });

        string svg = ExportScreenWithInstance(
            "Arc",
            new[] { arcStandard },
            new VariableSave { Name = "ShapeInstance.X", Type = "float", Value = 10f, SetsValue = true },
            new VariableSave { Name = "ShapeInstance.Y", Type = "float", Value = 10f, SetsValue = true },
            new VariableSave { Name = "ShapeInstance.Width", Type = "float", Value = 100f, SetsValue = true },
            new VariableSave { Name = "ShapeInstance.Height", Type = "float", Value = 80f, SetsValue = true });

        bool hasDrawElement = DrawElementTags.Any(svg.Contains);
        hasDrawElement.ShouldBeTrue(
            $"Expected the exported SVG for an Arc instance to contain a draw element, but it did not.{Environment.NewLine}SVG:{Environment.NewLine}{svg}");
    }

    // Regression test for issue #3324: SVG export threw
    // "Could not get the default state for type Line" whenever the project contained a Line
    // standard element, because SkiaGum's SystemManagers wired Arc/ColoredCircle/RoundedRectangle/
    // Canvas/Svg/LottieAnimation into CustomGetDefaultState but omitted Line. Like Arc, Line is not
    // part of ProjectCreator's v3 seed, so a project that uses one ships its own Line standard. Seed
    // one with GetLineState's real defaults (IsRounded false, StrokeWidth 2) and confirm the Line
    // both exports without throwing AND renders a draw element (its runtime is now registered, the
    // same #3259-class "silently dropped" gap that the Rectangle/Arc cases above guard against).
    [Fact]
    public void ExportSvg_LineInstance_WithSeededStandard_ShouldRenderADrawElement()
    {
        StandardElementSave lineStandard = new StandardElementSave { Name = "Line" };
        StateSave lineState = new StateSave { Name = "Default", ParentContainer = lineStandard };
        lineStandard.States.Add(lineState);
        lineState.Variables.Add(new VariableSave { Name = "IsRounded", Type = "bool", Value = false, SetsValue = true });
        lineState.Variables.Add(new VariableSave { Name = "StrokeWidth", Type = "float", Value = 2f, SetsValue = true });

        string svg = ExportScreenWithInstance(
            "Line",
            new[] { lineStandard },
            new VariableSave { Name = "ShapeInstance.X", Type = "float", Value = 10f, SetsValue = true },
            new VariableSave { Name = "ShapeInstance.Y", Type = "float", Value = 10f, SetsValue = true },
            new VariableSave { Name = "ShapeInstance.Width", Type = "float", Value = 100f, SetsValue = true },
            new VariableSave { Name = "ShapeInstance.Height", Type = "float", Value = 80f, SetsValue = true });

        bool hasDrawElement = DrawElementTags.Any(svg.Contains);
        hasDrawElement.ShouldBeTrue(
            $"Expected the exported SVG for a Line instance to contain a draw element, but it did not.{Environment.NewLine}SVG:{Environment.NewLine}{svg}");
    }

    // Full coverage for issue #3324 across EVERY extended standard type — the shapes
    // (Arc/ColoredCircle/RoundedRectangle/Line) and the Skia-only types (Canvas/Svg/LottieAnimation).
    // None are in ProjectCreator's v3 seed, so each is seeded as its own standard, which is the exact
    // condition that triggered the crash: GumProjectSave.Initialize calls GetDefaultStateFor for every
    // standard in the project, and any type missing from the SkiaGum SystemManagers' CustomGetDefaultState
    // switch threw "Could not get the default state for type X", failing the whole export. This pins all
    // seven against that regression. (Export-success is the uniform assertion: Canvas/Svg/LottieAnimation
    // render nothing without children or a SourceFile; per-shape render coverage lives in the tests above.)
    [Theory]
    [InlineData("Arc")]
    [InlineData("ColoredCircle")]
    [InlineData("RoundedRectangle")]
    [InlineData("Line")]
    [InlineData("Canvas")]
    [InlineData("Svg")]
    [InlineData("LottieAnimation")]
    public void ExportSvg_ExtendedStandardType_WithSeededStandard_ShouldExportWithoutThrowing(string baseType)
    {
        StandardElementSave standard = new StandardElementSave { Name = baseType };
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = standard };
        standard.States.Add(defaultState);
        defaultState.Variables.Add(new VariableSave { Name = "Visible", Type = "bool", Value = true, SetsValue = true });

        // ExportScreenWithInstance asserts result.Success internally; before the fix this threw
        // InvalidOperationException for any extended type absent from the SystemManagers switch.
        string svg = ExportScreenWithInstance(
            baseType,
            new[] { standard },
            new VariableSave { Name = "ShapeInstance.X", Type = "float", Value = 10f, SetsValue = true },
            new VariableSave { Name = "ShapeInstance.Y", Type = "float", Value = 10f, SetsValue = true },
            new VariableSave { Name = "ShapeInstance.Width", Type = "float", Value = 100f, SetsValue = true },
            new VariableSave { Name = "ShapeInstance.Height", Type = "float", Value = 80f, SetsValue = true });

        svg.ShouldNotBeNullOrEmpty();
    }

    // Issue #5406: Forms-template components whose visuals parent a child to an instance with no
    // container renderable threw "Cannot modify the empty collection" during ToGraphicalUiElement.
    [Theory]
    [InlineData("Controls/ButtonStandard")]
    [InlineData("Controls/CheckBox")]
    [InlineData("Controls/TextBox")]
    public void ExportSvg_FormsTemplateComponent_ShouldSucceed(string elementName)
    {
        string projectPath = Path.Combine(_tempDirectory, "FormsProject", "FormsProject.gumx");
        new FormsTemplateCreator().Create(projectPath);
        string outputPath = Path.Combine(_tempDirectory, "forms.svg");

        SvgExportResult result = new SkiaGumSvgExportService().ExportSvg(new SvgExportRequest
        {
            ProjectPath = projectPath,
            ElementName = elementName,
            OutputPath = outputPath,
        });

        result.Success.ShouldBeTrue(result.ErrorMessage);
        DrawElementTags.Any(File.ReadAllText(outputPath).Contains).ShouldBeTrue();
    }

    private string ExportScreenWithInstance(string baseType, params VariableSave[] instanceVariables) =>
        ExportScreenWithInstance(baseType, standardsToSeed: null, instanceVariables);

    /// <summary>
    /// Builds a v3 project on disk (via <see cref="ProjectCreator"/>, which seeds the standard
    /// elements) plus any extra <paramref name="standardsToSeed"/>, with a Screen named "Screen"
    /// containing a single instance named "ShapeInstance" of <paramref name="baseType"/> carrying
    /// the given variables, exports it to SVG, asserts the export succeeded, and returns the SVG
    /// file contents.
    /// </summary>
    private string ExportScreenWithInstance(
        string baseType,
        IEnumerable<StandardElementSave>? standardsToSeed,
        params VariableSave[] instanceVariables)
    {
        string projectPath = Path.Combine(_tempDirectory, "Project.gumx");

        ProjectCreator creator = new ProjectCreator();
        GumProjectSave project = creator.Create(projectPath);

        if (standardsToSeed != null)
        {
            foreach (StandardElementSave standard in standardsToSeed)
            {
                project.StandardElements.Add(standard);
                project.StandardElementReferences.Add(new ElementReference
                {
                    Name = standard.Name,
                    ElementType = ElementType.Standard,
                });
            }
        }

        ScreenSave screen = new ScreenSave { Name = "Screen" };
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(defaultState);

        InstanceSave instance = new InstanceSave
        {
            Name = "ShapeInstance",
            BaseType = baseType,
            ParentContainer = screen,
        };
        screen.Instances.Add(instance);

        foreach (VariableSave variable in instanceVariables)
        {
            defaultState.Variables.Add(variable);
        }

        project.Screens.Add(screen);
        project.ScreenReferences.Add(new ElementReference
        {
            Name = "Screen",
            ElementType = ElementType.Screen,
        });

        project.Save(projectPath, saveElements: true);

        string outputPath = Path.Combine(_tempDirectory, baseType + ".svg");
        SkiaGumSvgExportService service = new SkiaGumSvgExportService();
        SvgExportResult result = service.ExportSvg(new SvgExportRequest
        {
            ProjectPath = projectPath,
            ElementName = "Screen",
            OutputPath = outputPath,
        });

        result.Success.ShouldBeTrue(result.ErrorMessage);

        return File.ReadAllText(outputPath);
    }

    // SkiaGum now defaults MissingFileBehavior to ThrowException (#6889), but an export of a project with a
    // missing image still draws the rest, and leaves the caller's setting (the tool uses ConsumeSilently) alone.
    [Fact]
    public void ExportSvg_SpriteWithMissingImage_ShouldSucceedAndRestoreMissingFileBehavior()
    {
        MissingFileBehavior before = GraphicalUiElement.MissingFileBehavior;
        GraphicalUiElement.MissingFileBehavior = MissingFileBehavior.ConsumeSilently;
        try
        {
            ExportScreenWithInstance(
                "Sprite",
                new VariableSave { Name = "ShapeInstance.SourceFile", Type = "string", Value = "missing.png", SetsValue = true });

            GraphicalUiElement.MissingFileBehavior.ShouldBe(MissingFileBehavior.ConsumeSilently);
        }
        finally
        {
            GraphicalUiElement.MissingFileBehavior = before;
        }
    }

    // An Svg instance whose file is missing or cannot be parsed follows MissingFileBehavior like a Sprite's image (#6903):
    // the export, which consumes silently, still draws the rest instead of failing. The Svg standard must be seeded or
    // no Svg instance is created. (A LottieAnimation instance has no SourceFile route in a project, so it has no case.)
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExportSvg_SvgInstanceWithUnloadableFile_ShouldSucceed(bool fileExists)
    {
        string svgPath = Path.Combine(_tempDirectory, "unloadable.svg");
        if (fileExists)
        {
            File.WriteAllText(svgPath, "this is not an svg document");
        }
        StandardElementSave standard = new StandardElementSave { Name = "Svg" };
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = standard };
        standard.States.Add(defaultState);
        defaultState.Variables.Add(new VariableSave { Name = "Visible", Type = "bool", Value = true, SetsValue = true });

        ExportScreenWithInstance(
            "Svg",
            new[] { standard },
            new VariableSave { Name = "ShapeInstance.SourceFile", Type = "string", Value = svgPath, SetsValue = true });
    }

    // Issue #9504: the element laid out against a 1 x 1 canvas, so anything positioned or sized from its parent was wrong.
    [Theory]
    [InlineData(null, null, 640, 360)]
    [InlineData(1000, 500, 1000, 500)]
    [InlineData(1000, null, 1000, 360)]
    public void ExportSvg_ScreenWithAnchoredAndDockedInstances_ShouldLayOutAtTheOutputSize(
        int? requestWidth, int? requestHeight, int expectedWidth, int expectedHeight)
    {
        ScreenSave screen = new ScreenSave { Name = "Screen" };
        StateSave state = AddDefaultState(screen);
        AddRectangle(screen, "Docked", width: 0, height: 0);
        SetVariable(state, "Docked.WidthUnits", "DimensionUnitType", DimensionUnitType.RelativeToParent);
        SetVariable(state, "Docked.HeightUnits", "DimensionUnitType", DimensionUnitType.RelativeToParent);
        AddRectangle(screen, "BottomRight", width: 100, height: 80);
        SetVariable(state, "BottomRight.XUnits", "PositionUnitType", PositionUnitType.PixelsFromRight);
        SetVariable(state, "BottomRight.XOrigin", "HorizontalAlignment", HorizontalAlignment.Right);
        SetVariable(state, "BottomRight.YUnits", "PositionUnitType", PositionUnitType.PixelsFromBottom);
        SetVariable(state, "BottomRight.YOrigin", "VerticalAlignment", VerticalAlignment.Bottom);

        XElement svg = ExportElement(screen, canvasWidth: 640, canvasHeight: 360, requestWidth, requestHeight);

        GetSize(svg).ShouldBe((expectedWidth, expectedHeight));
        GetRectangles(svg).ShouldBe(new[]
        {
            (0f, 0f, (float)expectedWidth, (float)expectedHeight),
            (expectedWidth - 100f, expectedHeight - 80f, 100f, 80f),
        });
    }

    [Fact]
    public void ExportSvg_ComponentSizedToChildren_ShouldUseItsLaidOutSize()
    {
        ComponentSave component = CreateComponent(
            width: 10, DimensionUnitType.RelativeToChildren, height: 20, DimensionUnitType.RelativeToChildren);
        AddRectangle(component, "Child", width: 120, height: 60);

        XElement svg = ExportElement(component, canvasWidth: 640, canvasHeight: 360);

        GetSize(svg).ShouldBe((130, 80));
        GetRectangles(svg).ShouldBe(new[] { (0f, 0f, 120f, 60f) });
    }

    [Theory]
    [InlineData(null, null, 540, 180)]
    [InlineData(1000, 500, 1000, 500)]
    public void ExportSvg_ComponentSizedToParent_ShouldLayOutInTheCanvas(
        int? requestWidth, int? requestHeight, int expectedWidth, int expectedHeight)
    {
        ComponentSave component = CreateComponent(
            width: -100, DimensionUnitType.RelativeToParent, height: 50, DimensionUnitType.PercentageOfParent);
        AddRectangle(component, "Child", width: 0, height: 0);
        SetVariable(component.DefaultState!, "Child.WidthUnits", "DimensionUnitType", DimensionUnitType.RelativeToParent);
        SetVariable(component.DefaultState!, "Child.HeightUnits", "DimensionUnitType", DimensionUnitType.RelativeToParent);

        XElement svg = ExportElement(component, canvasWidth: 640, canvasHeight: 360, requestWidth, requestHeight);

        GetSize(svg).ShouldBe((expectedWidth, expectedHeight));
        float childWidth = (requestWidth ?? 640) - 100;
        float childHeight = (requestHeight ?? 360) / 2f;
        GetRectangles(svg).ShouldBe(new[] { (0f, 0f, childWidth, childHeight) });
    }

    // Unchanged by #9504: a fixed size never depended on the canvas, and the component is drawn at the SVG's origin
    // wherever its own X and Y put it.
    [Fact]
    public void ExportSvg_ComponentWithFixedSize_ShouldUseThatSizeAndDrawAtTheOrigin()
    {
        ComponentSave component = CreateComponent(
            width: 200.5f, DimensionUnitType.Absolute, height: 50, DimensionUnitType.Absolute);
        SetVariable(component.DefaultState!, "X", "float", 30f);
        SetVariable(component.DefaultState!, "Y", "float", 40f);
        AddRectangle(component, "Child", width: 120, height: 25);
        SetVariable(component.DefaultState!, "Child.X", "float", 7f);

        XElement svg = ExportElement(component, canvasWidth: 640, canvasHeight: 360);

        GetSize(svg).ShouldBe((201, 50));
        GetRectangles(svg).ShouldBe(new[] { (7f, 0f, 120f, 25f) });
    }

    private static StateSave AddDefaultState(ElementSave element)
    {
        StateSave state = new StateSave { Name = "Default", ParentContainer = element };
        element.States.Add(state);
        return state;
    }

    private static void SetVariable(StateSave state, string name, string type, object value) =>
        state.Variables.Add(new VariableSave { Name = name, Type = type, Value = value, SetsValue = true });

    private static ComponentSave CreateComponent(
        float width, DimensionUnitType widthUnits, float height, DimensionUnitType heightUnits)
    {
        ComponentSave component = new ComponentSave { Name = "Component", BaseType = "Container" };
        StateSave state = AddDefaultState(component);
        SetVariable(state, "Width", "float", width);
        SetVariable(state, "WidthUnits", "DimensionUnitType", widthUnits);
        SetVariable(state, "Height", "float", height);
        SetVariable(state, "HeightUnits", "DimensionUnitType", heightUnits);
        return component;
    }

    // Filled with no stroke, so the exported rect is exactly the instance's bounds.
    private static void AddRectangle(ElementSave element, string name, float width, float height)
    {
        element.Instances.Add(new InstanceSave { Name = name, BaseType = "Rectangle", ParentContainer = element });
        StateSave state = element.DefaultState!;
        SetVariable(state, name + ".Width", "float", width);
        SetVariable(state, name + ".Height", "float", height);
        SetVariable(state, name + ".IsFilled", "bool", true);
        SetVariable(state, name + ".StrokeWidth", "float", 0f);
    }

    private XElement ExportElement(
        ElementSave element, int canvasWidth, int canvasHeight, int? requestWidth = null, int? requestHeight = null)
    {
        string projectPath = Path.Combine(_tempDirectory, "Project.gumx");
        GumProjectSave project = new ProjectCreator().Create(projectPath);
        project.DefaultCanvasWidth = canvasWidth;
        project.DefaultCanvasHeight = canvasHeight;
        if (element is ScreenSave screen)
        {
            project.Screens.Add(screen);
            project.ScreenReferences.Add(new ElementReference { Name = screen.Name, ElementType = ElementType.Screen });
        }
        else
        {
            project.Components.Add((ComponentSave)element);
            project.ComponentReferences.Add(new ElementReference { Name = element.Name, ElementType = ElementType.Component });
        }
        project.Save(projectPath, saveElements: true);

        string outputPath = Path.Combine(_tempDirectory, "out.svg");
        SvgExportResult result = new SkiaGumSvgExportService().ExportSvg(new SvgExportRequest
        {
            ProjectPath = projectPath,
            ElementName = element.Name,
            OutputPath = outputPath,
            Width = requestWidth,
            Height = requestHeight,
        });
        result.Success.ShouldBeTrue(result.ErrorMessage);
        return XDocument.Load(outputPath).Root!;
    }

    private static (int Width, int Height) GetSize(XElement svg) =>
        ((int)GetNumber(svg, "width"), (int)GetNumber(svg, "height"));

    // Bounds in the SVG's own coordinates, including the translate Skia writes as a transform.
    private static (float X, float Y, float Width, float Height)[] GetRectangles(XElement svg) =>
        svg.Descendants().Where(item => item.Name.LocalName == "rect").Select(rectangle =>
        {
            string transform = (string?)rectangle.Attribute("transform") ?? "translate(0 0)";
            transform.ShouldStartWith("translate(");
            float[] offset = transform["translate(".Length..^1]
                .Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(item => float.Parse(item, CultureInfo.InvariantCulture)).ToArray();
            return (
                GetNumber(rectangle, "x") + offset[0],
                GetNumber(rectangle, "y") + (offset.Length > 1 ? offset[1] : 0),
                GetNumber(rectangle, "width"),
                GetNumber(rectangle, "height"));
        }).ToArray();

    private static float GetNumber(XElement element, string attribute) =>
        float.Parse((string?)element.Attribute(attribute) ?? "0", CultureInfo.InvariantCulture);

    public void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
    }
}
