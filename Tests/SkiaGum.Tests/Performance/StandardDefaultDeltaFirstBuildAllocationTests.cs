using Gum.DataTypes;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using MonoGameGum.TestsCommon;
using Shouldly;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Xunit;
using Xunit.Abstractions;

namespace SkiaGum.Tests.Performance;

/// <summary>
/// #8822: the first by-name build of each standard computes its cut default state (StandardDefaultDelta) once per
/// process. That computation stays small next to the build itself.
/// </summary>
public class StandardDefaultDeltaFirstBuildAllocationTests : BaseTestClass
{
    private readonly ITestOutputHelper _output;
    private readonly GumProjectSave? _previousProject = ObjectFinder.Self.GumProjectSave;

    public StandardDefaultDeltaFirstBuildAllocationTests(ITestOutputHelper output)
    {
        _output = output;
        // The stock Text default names a font file the test output does not ship; the base class restores this.
        GraphicalUiElement.AssignedMissingFileBehavior = MissingFileBehavior.ConsumeSilently;
        // An earlier test can leave no runtimes registered; the standards then build as plain visuals with another cut.
        ElementSaveExtensions.Reset();
        new RenderingLibrary.SystemManagers().Initialize();
        StandardDefaultDelta.IsEnabled = true;
        StandardDefaultDelta.Invalidate();
    }

    public override void Dispose()
    {
        StandardDefaultDelta.Invalidate();
        StandardDefaultDelta.IsComputeLogEnabled = false;
        ObjectFinder.Self.GumProjectSave = _previousProject;
        base.Dispose();
    }

    private static List<StandardElementSave> StockStandards(params string[] names)
    {
        var project = new GumProjectSave();
        StandardElementsManager.Self.PopulateProjectWithDefaultStandards(project);
        ObjectFinder.Self.GumProjectSave = project;
        return names.Select(name => project.StandardElements.First(item => item.Name == name)).ToList();
    }

    private static void BuildAll(List<StandardElementSave> standards)
    {
        foreach (StandardElementSave standard in standards)
        {
            standard.ToGraphicalUiElement(global::RenderingLibrary.ISystemManagers.Default, addToManagers: false);
        }
    }

    // Windows Debug reads 2,054,528 bytes; full reflection snapshots of every probe per variable read 22,567,176.
    [Fact]
    public void FirstBuildOfEachStandard_ComputesCutWithLittleAllocation()
    {
        List<StandardElementSave> standards =
            StockStandards("Container", "Sprite", "NineSlice", "Text", "Circle", "Rectangle");

        var stopwatch = Stopwatch.StartNew();
        AllocationResult first = AllocationMeasurer.Measure(() => { StandardDefaultDelta.Invalidate(); BuildAll(standards); },
            warmupIterations: 3, measuredIterations: 1);
        stopwatch.Stop();
        AllocationResult cached = AllocationMeasurer.Measure(() => BuildAll(standards), warmupIterations: 3, measuredIterations: 1);

        long computeBytes = first.TotalBytes - cached.TotalBytes;
        _output.WriteLine($"Standards: {standards.Count}; first build {first.TotalBytes:N0} bytes, cached build " +
            $"{cached.TotalBytes:N0} bytes, cut computation {computeBytes:N0} bytes; " +
            $"4 first builds took {stopwatch.Elapsed.TotalMilliseconds:N1} ms");
        computeBytes.ShouldBeLessThan(3_000_000);
    }

    // The cheaper comparison keeps exactly the variables the full snapshots kept: a kept variable changes the probe,
    // so the next comparison must start from a fresh snapshot, not the one taken before it.
    [Fact]
    public void FirstBuildOfEachStandard_KeepsSameVariablesAsFullSnapshots()
    {
        List<StandardElementSave> standards = StockStandards("Circle", "NineSlice", "Rectangle", "Sprite", "Text");
        StandardDefaultDelta.IsComputeLogEnabled = true;
        StandardDefaultDelta.ComputeLog.Clear();

        BuildAll(standards);

        // Read from the full-snapshot comparison before #8822 changed it. Which runtime type a standard builds depends
        // on what earlier tests registered, and the cut is the same for each, so only the element name is compared.
        StandardDefaultDelta.ComputeLog.Select(line => line.Substring(0, line.IndexOf('/')) + line.Substring(line.IndexOf(':')))
            .ShouldBe(new[]
        {
            "Circle: kept=10 dropped=44 lists=1 [ExposeChildrenEvents,GradientInnerRadius,GradientOuterRadius,GradientX2,GradientY1Units,GradientY2,GradientY2Units,Green2,Red2,StrokeWidth]",
            "NineSlice: kept=4 dropped=28 lists=1 [Animate,Height,SourceFile,Width]",
            "Rectangle: kept=10 dropped=45 lists=1 [ExposeChildrenEvents,GradientInnerRadius,GradientOuterRadius,GradientX2,GradientY1Units,GradientY2,GradientY2Units,Green2,Red2,StrokeWidth]",
            "Sprite: kept=5 dropped=30 lists=1 [Animate,ExposeChildrenEvents,HasEvents,RaiseChildrenEventsOutsideOfBounds,SourceFile]",
            "Text: kept=24 dropped=22 lists=1 [CustomFontFile,DropshadowAlpha,DropshadowBlue,DropshadowBlur,DropshadowGreen,DropshadowOffsetX,DropshadowOffsetY,DropshadowRed,ExposeChildrenEvents,Font,FontScale,FontSize,HasDropshadow,Height,HeightUnits,IsBold,IsItalic,LineHeightMultiplier,OutlineThickness,Text,UseCustomFont,UseFontSmoothing,Width,WidthUnits]",
        });
    }

    [Fact]
    public void FirstBuildOfEachStandard_LogOff_LeavesComputeLogEmpty()
    {
        List<StandardElementSave> standards = StockStandards("Circle", "Text");
        StandardDefaultDelta.IsComputeLogEnabled = false;
        StandardDefaultDelta.ComputeLog.Clear();

        BuildAll(standards);

        StandardDefaultDelta.ComputeLog.ShouldBeEmpty();
    }
}
