using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using MonoGameGum.TestsCommon;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// A Ratio size shares out the space its siblings leave. Through one pass over a parent's children the parent works
/// that space and the siblings' ratios out once per axis instead of once per Ratio child, so a row of Ratio children
/// costs linear work. The result has to be what walking the siblings gives.
/// </summary>
public class RatioSiblingTotalsTests : BaseTestClass
{
    public enum Shape
    {
        RowOfRatioWidths,
        ColumnOfRatioHeights,
        ParentlessRatioWidths,
        ParentlessRatioWidthsWithHeightsFromWidths,
        InsertAtFrontWithRelativeFirstPass,
        ResizeRowWithHeightsFromWidths,
        RowLaidOutAgainInItsOwnPass,
    }

    public enum Scenario
    {
        HiddenSiblings,
        IgnoredSiblingInStack,
        SelfIgnoredInStack,
        IgnoredSiblingInRegularParent,
        StackSpacing,
        ZeroAndNegativeWeights,
        MinAndMaxClamp,
        AutoGrid,
        ParentlessChildren,
        StrayParentlessChildLaidOutInPass,
        SnappedToWholePixels,
        RelativeFirstPass,
        CallbackChangesLaterSiblingWidth,
        CallbackHidesLaterSibling,
        CallbackChangesLaterSiblingUnits,
        CallbackChangesSuspendedLaterSibling,
        CallbackChangesGlobalFontScale,
        SiblingResizedBetweenRatioChildren,
        RatioHeightsInColumn,
        RatioInRegularParent,
        ReversedRowWithSpacing,
        ReversedAutoGrid,
        ReversalTurnedOffOnARatioColumn,
    }

    private static ContainerRuntime Make(DimensionUnitType widthUnits, float width, DimensionUnitType heightUnits, float height)
    {
        ContainerRuntime element = new();
        element.WidthUnits = widthUnits;
        element.Width = width;
        element.HeightUnits = heightUnits;
        element.Height = height;
        return element;
    }

    private static ContainerRuntime MakeHost(ChildrenLayout layout, float width, float height)
    {
        ContainerRuntime host = Make(DimensionUnitType.Absolute, width, DimensionUnitType.Absolute, height);
        host.ChildrenLayout = layout;
        return host;
    }

    // The siblings visited by the layout a shape measures, built with n Ratio children.
    private static int MeasureVisits(Shape shape, int n)
    {
        switch (shape)
        {
            case Shape.RowOfRatioWidths:
            case Shape.ColumnOfRatioHeights:
                {
                    bool isRow = shape == Shape.RowOfRatioWidths;
                    ContainerRuntime host = MakeHost(isRow ? ChildrenLayout.LeftToRightStack : ChildrenLayout.TopToBottomStack, 1000, 1000);
                    for (int i = 0; i < n; i++)
                    {
                        host.AddChild(isRow
                            ? Make(DimensionUnitType.Ratio, 1, DimensionUnitType.Absolute, 10)
                            : Make(DimensionUnitType.Absolute, 10, DimensionUnitType.Ratio, 1));
                    }
                    for (int i = 0; i < 3; i++)
                    {
                        host.AddChild(Make(DimensionUnitType.Absolute, 5, DimensionUnitType.Absolute, 5));
                    }
                    return WorkCounters.Measure(() => host.UpdateLayout()).RatioSiblingVisits;
                }
            case Shape.ParentlessRatioWidths:
                {
                    GraphicalUiElement screen = new GraphicalUiElement(null);
                    for (int i = 0; i < n; i++)
                    {
                        Make(DimensionUnitType.Ratio, 1, DimensionUnitType.Absolute, 10).ElementGueContainingThis = screen;
                    }
                    Make(DimensionUnitType.Absolute, 5, DimensionUnitType.Absolute, 5).ElementGueContainingThis = screen;
                    return WorkCounters.Measure(() => screen.UpdateLayout()).RatioSiblingVisits;
                }
            case Shape.ParentlessRatioWidthsWithHeightsFromWidths:
                {
                    // Each child's height follows its width, so the screen lays every child out in the pass that
                    // sizes the siblings Ratio widths read, before the normal pass.
                    GraphicalUiElement screen = new GraphicalUiElement(null);
                    for (int i = 0; i < n; i++)
                    {
                        Make(DimensionUnitType.Ratio, 1, DimensionUnitType.PercentageOfOtherDimension, 50).ElementGueContainingThis = screen;
                    }
                    return WorkCounters.Measure(() => screen.UpdateLayout()).RatioSiblingVisits;
                }
            case Shape.RowLaidOutAgainInItsOwnPass:
                {
                    // Resizing the first child lays the whole row out again inside the row's pass. The Ratio children
                    // after it still share totals.
                    ContainerRuntime host = MakeHost(ChildrenLayout.LeftToRightStack, 1000, 100);
                    ContainerRuntime trigger = Make(DimensionUnitType.PercentageOfParent, 10, DimensionUnitType.Absolute, 10);
                    host.AddChild(trigger);
                    for (int i = 0; i < n; i++)
                    {
                        host.AddChild(Make(DimensionUnitType.Ratio, 1, DimensionUnitType.Absolute, 10));
                    }
                    bool armed = false;
                    trigger.SizeChanged += (_, _) =>
                    {
                        if (armed)
                        {
                            armed = false;
                            host.StackSpacing = 1;
                        }
                    };
                    armed = true;
                    return WorkCounters.Measure(() => host.Width = 1200).RatioSiblingVisits;
                }
            case Shape.InsertAtFrontWithRelativeFirstPass:
                {
                    // Each Ratio child's height follows its width, so the pass that sizes the siblings Ratio widths
                    // read lays every child out before the normal pass.
                    ContainerRuntime host = MakeHost(ChildrenLayout.LeftToRightStack, 1000, 100);
                    ContainerRuntime sized = Make(DimensionUnitType.RelativeToChildren, 0, DimensionUnitType.Absolute, 10);
                    sized.AddChild(Make(DimensionUnitType.Absolute, 40, DimensionUnitType.Absolute, 10));
                    host.AddChild(sized);
                    for (int i = 0; i < n; i++)
                    {
                        host.AddChild(Make(DimensionUnitType.Ratio, 1, DimensionUnitType.PercentageOfOtherDimension, 50));
                    }
                    ContainerRuntime inserted = Make(DimensionUnitType.Ratio, 1, DimensionUnitType.PercentageOfOtherDimension, 50);
                    return WorkCounters.Measure(() => host.Children.Insert(0, inserted)).RatioSiblingVisits;
                }
            case Shape.ResizeRowWithHeightsFromWidths:
                {
                    // Every child's height changes with its width, which the Ratio widths do not read.
                    ContainerRuntime host = MakeHost(ChildrenLayout.LeftToRightStack, 1000, 100);
                    for (int i = 0; i < n; i++)
                    {
                        host.AddChild(Make(DimensionUnitType.Ratio, 1, DimensionUnitType.PercentageOfOtherDimension, 50));
                    }
                    return WorkCounters.Measure(() => host.Width = 1200).RatioSiblingVisits;
                }
            default:
                throw new ArgumentOutOfRangeException(nameof(shape));
        }
    }

    [Theory]
    [InlineData(Shape.RowOfRatioWidths)]
    [InlineData(Shape.ColumnOfRatioHeights)]
    [InlineData(Shape.ParentlessRatioWidths)]
    [InlineData(Shape.ParentlessRatioWidthsWithHeightsFromWidths)]
    [InlineData(Shape.InsertAtFrontWithRelativeFirstPass)]
    [InlineData(Shape.ResizeRowWithHeightsFromWidths)]
    [InlineData(Shape.RowLaidOutAgainInItsOwnPass)]
    public void RatioChildren_VisitSiblingsLinearly(Shape shape)
    {
        int visitsAt100 = MeasureVisits(shape, 100);
        int visitsAt400 = MeasureVisits(shape, 400);

        visitsAt100.ShouldBeGreaterThan(0);
        // Four times the children: about four times the visits when linear, sixteen when every child walks the rest.
        visitsAt400.ShouldBeLessThan(5 * visitsAt100);
    }

    [Fact]
    public void ReversedRow_GivesRatioChildrenTheUnreversedWidths_FromTheRightEdge()
    {
        ContainerRuntime host = MakeHost(ChildrenLayout.LeftToRightStack, 400, 100);
        host.ReversesChildren = true;
        host.StackSpacing = 10;
        ContainerRuntime first = Make(DimensionUnitType.Ratio, 1, DimensionUnitType.Absolute, 10);
        ContainerRuntime fixedWidth = Make(DimensionUnitType.Absolute, 90, DimensionUnitType.Absolute, 10);
        ContainerRuntime last = Make(DimensionUnitType.Ratio, 3, DimensionUnitType.Absolute, 10);
        host.AddChild(first);
        host.AddChild(fixedWidth);
        host.AddChild(last);

        host.UpdateLayout();

        // 400 - 90 - 2 * 10 spacing = 290 shared 1:3.
        first.AbsoluteWidth.ShouldBe(72.5f);
        last.AbsoluteWidth.ShouldBe(217.5f);
        first.AbsoluteLeft.ShouldBe(400 - 72.5f);
        fixedWidth.AbsoluteLeft.ShouldBe(400 - 72.5f - 10 - 90);
        last.AbsoluteLeft.ShouldBe(0);
    }

    [Theory]
    [InlineData(Scenario.HiddenSiblings)]
    [InlineData(Scenario.IgnoredSiblingInStack)]
    [InlineData(Scenario.SelfIgnoredInStack)]
    [InlineData(Scenario.IgnoredSiblingInRegularParent)]
    [InlineData(Scenario.StackSpacing)]
    [InlineData(Scenario.ZeroAndNegativeWeights)]
    [InlineData(Scenario.MinAndMaxClamp)]
    [InlineData(Scenario.AutoGrid)]
    [InlineData(Scenario.ParentlessChildren)]
    [InlineData(Scenario.StrayParentlessChildLaidOutInPass)]
    [InlineData(Scenario.SnappedToWholePixels)]
    [InlineData(Scenario.RelativeFirstPass)]
    [InlineData(Scenario.CallbackChangesLaterSiblingWidth)]
    [InlineData(Scenario.CallbackHidesLaterSibling)]
    [InlineData(Scenario.CallbackChangesLaterSiblingUnits)]
    [InlineData(Scenario.CallbackChangesSuspendedLaterSibling)]
    [InlineData(Scenario.CallbackChangesGlobalFontScale)]
    [InlineData(Scenario.SiblingResizedBetweenRatioChildren)]
    [InlineData(Scenario.RatioHeightsInColumn)]
    [InlineData(Scenario.RatioInRegularParent)]
    [InlineData(Scenario.ReversedRowWithSpacing)]
    [InlineData(Scenario.ReversedAutoGrid)]
    [InlineData(Scenario.ReversalTurnedOffOnARatioColumn)]
    public void CachedTotals_LayOutLikeWalkingTheSiblings(Scenario scenario)
    {
        bool cacheBefore = GraphicalUiElement.CacheRatioSiblingTotals;
        try
        {
            GraphicalUiElement.CacheRatioSiblingTotals = false;
            string walked = LayOut(scenario);
            GraphicalUiElement.CacheRatioSiblingTotals = true;
            string cached = LayOut(scenario);

            cached.ShouldBe(walked);
        }
        finally
        {
            GraphicalUiElement.CacheRatioSiblingTotals = cacheBefore;
        }
    }

    // Builds the scenario, lays it out, makes its change and returns where everything ended up.
    private static string LayOut(Scenario scenario)
    {
        List<GraphicalUiElement> all = new();
        T Add<T>(GraphicalUiElement host, T child) where T : GraphicalUiElement
        {
            host.AddChild(child);
            all.Add(child);
            return child;
        }
        T AddParentless<T>(GraphicalUiElement screen, T child) where T : GraphicalUiElement
        {
            child.ElementGueContainingThis = screen;
            all.Add(child);
            return child;
        }

        ContainerRuntime host;
        Action change;
        switch (scenario)
        {
            case Scenario.HiddenSiblings:
                {
                    host = MakeHost(ChildrenLayout.LeftToRightStack, 500, 100);
                    Add(host, Make(DimensionUnitType.Absolute, 50, DimensionUnitType.Absolute, 10));
                    Add(host, Make(DimensionUnitType.Ratio, 1, DimensionUnitType.Absolute, 10));
                    ContainerRuntime hiddenAbsolute = Add(host, Make(DimensionUnitType.Absolute, 80, DimensionUnitType.Absolute, 10));
                    Add(host, Make(DimensionUnitType.Ratio, 2, DimensionUnitType.Absolute, 10));
                    ContainerRuntime hiddenRatio = Add(host, Make(DimensionUnitType.Ratio, 3, DimensionUnitType.Absolute, 10));
                    Add(host, Make(DimensionUnitType.Ratio, 1, DimensionUnitType.Absolute, 10));
                    hiddenAbsolute.Visible = false;
                    hiddenRatio.Visible = false;
                    change = () => host.Width = 640;
                    break;
                }
            case Scenario.IgnoredSiblingInStack:
            case Scenario.IgnoredSiblingInRegularParent:
                {
                    host = MakeHost(scenario == Scenario.IgnoredSiblingInStack ? ChildrenLayout.LeftToRightStack : ChildrenLayout.Regular, 500, 100);
                    Add(host, Make(DimensionUnitType.Ratio, 1, DimensionUnitType.Absolute, 10));
                    ContainerRuntime ignored = Add(host, Make(DimensionUnitType.Absolute, 120, DimensionUnitType.Absolute, 10));
                    ContainerRuntime ignoredRatio = Add(host, Make(DimensionUnitType.Ratio, 2, DimensionUnitType.Absolute, 10));
                    Add(host, Make(DimensionUnitType.PercentageOfParent, 10, DimensionUnitType.Absolute, 10));
                    Add(host, Make(DimensionUnitType.Ratio, 1, DimensionUnitType.Absolute, 10));
                    ignored.IgnoredByParentLayout = true;
                    ignoredRatio.IgnoredByParentLayout = true;
                    change = () => host.Width = 700;
                    break;
                }
            case Scenario.SelfIgnoredInStack:
                {
                    host = MakeHost(ChildrenLayout.LeftToRightStack, 500, 100);
                    Add(host, Make(DimensionUnitType.Ratio, 1, DimensionUnitType.Absolute, 10));
                    ContainerRuntime ignoredSelf = Add(host, Make(DimensionUnitType.Ratio, 3, DimensionUnitType.Absolute, 10));
                    Add(host, Make(DimensionUnitType.Absolute, 60, DimensionUnitType.Absolute, 10));
                    Add(host, Make(DimensionUnitType.Ratio, 1, DimensionUnitType.Absolute, 10));
                    ignoredSelf.IgnoredByParentLayout = true;
                    host.StackSpacing = 4;
                    change = () => host.Width = 620;
                    break;
                }
            case Scenario.StackSpacing:
                {
                    host = MakeHost(ChildrenLayout.TopToBottomStack, 100, 500);
                    for (int i = 0; i < 5; i++)
                    {
                        Add(host, Make(DimensionUnitType.Absolute, 10, DimensionUnitType.Ratio, i + 1));
                        Add(host, Make(DimensionUnitType.Absolute, 10, DimensionUnitType.Absolute, 7 * i));
                    }
                    host.StackSpacing = 7;
                    change = () => host.StackSpacing = 3;
                    break;
                }
            case Scenario.ZeroAndNegativeWeights:
                {
                    host = MakeHost(ChildrenLayout.LeftToRightStack, 500, 100);
                    Add(host, Make(DimensionUnitType.Ratio, 0, DimensionUnitType.Absolute, 10));
                    Add(host, Make(DimensionUnitType.Ratio, -1, DimensionUnitType.Absolute, 10));
                    Add(host, Make(DimensionUnitType.Ratio, 2, DimensionUnitType.Absolute, 10));
                    Add(host, Make(DimensionUnitType.Absolute, 30, DimensionUnitType.Absolute, 10));
                    Add(host, Make(DimensionUnitType.Ratio, 3, DimensionUnitType.Absolute, 10));
                    change = () => host.Width = 333;
                    break;
                }
            case Scenario.MinAndMaxClamp:
                {
                    host = MakeHost(ChildrenLayout.LeftToRightStack, 500, 100);
                    ContainerRuntime capped = Add(host, Make(DimensionUnitType.Ratio, 1, DimensionUnitType.Absolute, 10));
                    ContainerRuntime floored = Add(host, Make(DimensionUnitType.Ratio, 1, DimensionUnitType.Absolute, 10));
                    Add(host, Make(DimensionUnitType.Ratio, 2, DimensionUnitType.Absolute, 10));
                    Add(host, Make(DimensionUnitType.Absolute, 25, DimensionUnitType.Absolute, 10));
                    capped.MaxWidth = 60;
                    floored.MinWidth = 200;
                    change = () => host.Width = 260;
                    break;
                }
            case Scenario.AutoGrid:
                {
                    host = MakeHost(ChildrenLayout.AutoGridHorizontal, 400, 300);
                    host.AutoGridHorizontalCells = 3;
                    host.AutoGridVerticalCells = 2;
                    for (int i = 0; i < 5; i++)
                    {
                        Add(host, Make(DimensionUnitType.Ratio, i + 1, DimensionUnitType.Ratio, 1));
                    }
                    change = () => host.Width = 520;
                    break;
                }
            case Scenario.ParentlessChildren:
                {
                    GraphicalUiElement screen = new GraphicalUiElement(null);
                    AddParentless(screen, Make(DimensionUnitType.Absolute, 100, DimensionUnitType.Absolute, 10));
                    AddParentless(screen, Make(DimensionUnitType.Ratio, 1, DimensionUnitType.Ratio, 1));
                    ContainerRuntime sized = AddParentless(screen, Make(DimensionUnitType.RelativeToChildren, 0, DimensionUnitType.RelativeToChildren, 0));
                    sized.AddChild(Make(DimensionUnitType.Absolute, 90, DimensionUnitType.Absolute, 30));
                    AddParentless(screen, Make(DimensionUnitType.Ratio, 2, DimensionUnitType.Ratio, 2));
                    // A child with a parent is not one of the parentless siblings.
                    ContainerRuntime parented = Make(DimensionUnitType.Absolute, 70, DimensionUnitType.Absolute, 70);
                    parented.ElementGueContainingThis = screen;
                    sized.AddChild(parented);
                    screen.UpdateLayout();
                    float canvasWidth = GraphicalUiElement.CanvasWidth;
                    try
                    {
                        GraphicalUiElement.CanvasWidth = canvasWidth + 200;
                        screen.UpdateLayout();
                    }
                    finally
                    {
                        GraphicalUiElement.CanvasWidth = canvasWidth;
                    }
                    return Snapshot(all);
                }
            case Scenario.StrayParentlessChildLaidOutInPass:
                {
                    // Taken out of the screen's list directly, the stray still names the screen as what contains it
                    // but is none of its siblings. It is laid out while the screen's pass is open.
                    GraphicalUiElement screen = new GraphicalUiElement(null);
                    screen.ChildrenLayout = ChildrenLayout.LeftToRightStack;
                    screen.StackSpacing = 10;
                    ContainerRuntime trigger = AddParentless(screen, Make(DimensionUnitType.PercentageOfParent, 10, DimensionUnitType.Absolute, 10));
                    AddParentless(screen, Make(DimensionUnitType.Ratio, 1, DimensionUnitType.Absolute, 10));
                    ContainerRuntime stray = AddParentless(screen, Make(DimensionUnitType.Ratio, 1, DimensionUnitType.Absolute, 10));
                    AddParentless(screen, Make(DimensionUnitType.Absolute, 30, DimensionUnitType.Absolute, 10));
                    AddParentless(screen, Make(DimensionUnitType.Ratio, 2, DimensionUnitType.Absolute, 10));
                    screen.UpdateLayout();
                    screen.ContainedElements.Remove(stray);
                    bool armed = true;
                    trigger.SizeChanged += (_, _) =>
                    {
                        if (armed)
                        {
                            armed = false;
                            // Without updating the parent, which would lay out the screen instead of the stray.
                            stray.UpdateLayout(updateParent: false, updateChildren: true);
                        }
                    };
                    float canvasWidth = GraphicalUiElement.CanvasWidth;
                    try
                    {
                        GraphicalUiElement.CanvasWidth = canvasWidth + 200;
                        screen.UpdateLayout();
                    }
                    finally
                    {
                        GraphicalUiElement.CanvasWidth = canvasWidth;
                    }
                    armed.ShouldBeFalse();
                    return Snapshot(all);
                }
            case Scenario.SnappedToWholePixels:
                {
                    host = MakeHost(ChildrenLayout.LeftToRightStack, 503, 100);
                    host.SnapLayoutToWholePixels = true;
                    Add(host, Make(DimensionUnitType.Ratio, 1, DimensionUnitType.Absolute, 10));
                    Add(host, Make(DimensionUnitType.Absolute, 10.5f, DimensionUnitType.Absolute, 10));
                    Add(host, Make(DimensionUnitType.Ratio, 1, DimensionUnitType.Absolute, 10));
                    Add(host, Make(DimensionUnitType.Ratio, 1, DimensionUnitType.Absolute, 10));
                    change = () => host.Width = 401;
                    break;
                }
            case Scenario.RelativeFirstPass:
                {
                    host = MakeHost(ChildrenLayout.LeftToRightStack, 600, 200);
                    for (int i = 0; i < 3; i++)
                    {
                        ContainerRuntime ratio = Add(host, Make(DimensionUnitType.Ratio, i + 1, DimensionUnitType.RelativeToChildren, 4));
                        ratio.AddChild(Make(DimensionUnitType.Absolute, 5, DimensionUnitType.Absolute, 20 + i));
                        ContainerRuntime sized = Add(host, Make(DimensionUnitType.RelativeToChildren, 2, DimensionUnitType.Absolute, 10));
                        ContainerRuntime content = Make(DimensionUnitType.Absolute, 30 + i, DimensionUnitType.Absolute, 10);
                        sized.AddChild(content);
                    }
                    ContainerRuntime grown = (ContainerRuntime)host.Children[1].Children[0];
                    change = () => grown.Width = 80;
                    break;
                }
            case Scenario.CallbackChangesLaterSiblingWidth:
            case Scenario.CallbackHidesLaterSibling:
            case Scenario.CallbackChangesLaterSiblingUnits:
            case Scenario.CallbackChangesSuspendedLaterSibling:
            case Scenario.CallbackChangesGlobalFontScale:
                {
                    // The sibling between two Ratio children changes the last sibling when it is resized, after the
                    // first Ratio child took its share and before the second one does.
                    host = MakeHost(ChildrenLayout.LeftToRightStack, 600, 100);
                    Add(host, Make(DimensionUnitType.Ratio, 1, DimensionUnitType.Absolute, 10));
                    ContainerRuntime trigger = Add(host, Make(DimensionUnitType.PercentageOfParent, 10, DimensionUnitType.Absolute, 10));
                    Add(host, Make(DimensionUnitType.Ratio, 1, DimensionUnitType.Absolute, 10));
                    DimensionUnitType lastWidthUnits = scenario == Scenario.CallbackChangesGlobalFontScale
                        ? DimensionUnitType.AbsoluteMultipliedByFontScale
                        : DimensionUnitType.Absolute;
                    ContainerRuntime last = Add(host, Make(lastWidthUnits, 50, DimensionUnitType.Absolute, 10));
                    bool armed = false;
                    trigger.SizeChanged += (_, _) =>
                    {
                        if (!armed)
                        {
                            return;
                        }
                        armed = false;
                        switch (scenario)
                        {
                            case Scenario.CallbackChangesLaterSiblingWidth:
                                last.Width = 150;
                                break;
                            case Scenario.CallbackHidesLaterSibling:
                                last.Visible = false;
                                break;
                            case Scenario.CallbackChangesLaterSiblingUnits:
                                last.WidthUnits = DimensionUnitType.PercentageOfParent;
                                break;
                            case Scenario.CallbackChangesSuspendedLaterSibling:
                                // Suspended, the change does not lay anything out until the next layout.
                                last.SuspendLayout();
                                last.Width = 150;
                                break;
                            case Scenario.CallbackChangesGlobalFontScale:
                                // Nothing is laid out: the scale is a field the next sizes read.
                                GraphicalUiElement.GlobalFontScale = 3;
                                break;
                        }
                    };
                    change = () =>
                    {
                        armed = true;
                        float fontScaleBefore = GraphicalUiElement.GlobalFontScale;
                        try
                        {
                            host.Width = 800;
                        }
                        finally
                        {
                            GraphicalUiElement.GlobalFontScale = fontScaleBefore;
                        }
                    };
                    break;
                }
            case Scenario.SiblingResizedBetweenRatioChildren:
                {
                    // All three are sized in the pass before the normal one. The middle one's width follows its
                    // Ratio height, so it changes after the first child took its share of the width.
                    host = MakeHost(ChildrenLayout.LeftToRightStack, 300, 100);
                    Add(host, Make(DimensionUnitType.Ratio, 1, DimensionUnitType.PercentageOfOtherDimension, 50));
                    Add(host, Make(DimensionUnitType.PercentageOfOtherDimension, 100, DimensionUnitType.Ratio, 1));
                    Add(host, Make(DimensionUnitType.Ratio, 1, DimensionUnitType.PercentageOfOtherDimension, 50));
                    change = () => host.Height = 200;
                    break;
                }
            case Scenario.RatioHeightsInColumn:
                {
                    host = MakeHost(ChildrenLayout.TopToBottomStack, 100, 600);
                    Add(host, Make(DimensionUnitType.Absolute, 10, DimensionUnitType.Ratio, 1));
                    Add(host, Make(DimensionUnitType.Absolute, 10, DimensionUnitType.RelativeToParent, -550));
                    Add(host, Make(DimensionUnitType.Absolute, 10, DimensionUnitType.Ratio, 2));
                    Add(host, Make(DimensionUnitType.Absolute, 10, DimensionUnitType.AbsoluteMultipliedByFontScale, 12));
                    Add(host, Make(DimensionUnitType.Absolute, 10, DimensionUnitType.Ratio, 1));
                    change = () => host.Height = 700;
                    break;
                }
            case Scenario.RatioInRegularParent:
                {
                    host = MakeHost(ChildrenLayout.Regular, 400, 300);
                    Add(host, Make(DimensionUnitType.Ratio, 1, DimensionUnitType.Ratio, 2));
                    Add(host, Make(DimensionUnitType.Absolute, 40, DimensionUnitType.PercentageOfParent, 20));
                    Add(host, Make(DimensionUnitType.Ratio, 3, DimensionUnitType.Ratio, 1));
                    change = () => host.Height = 360;
                    break;
                }
            case Scenario.ReversedRowWithSpacing:
                {
                    host = MakeHost(ChildrenLayout.LeftToRightStack, 500, 100);
                    host.ReversesChildren = true;
                    host.StackSpacing = 6;
                    Add(host, Make(DimensionUnitType.Ratio, 1, DimensionUnitType.Absolute, 10));
                    Add(host, Make(DimensionUnitType.Absolute, 50, DimensionUnitType.Absolute, 10));
                    Add(host, Make(DimensionUnitType.Ratio, 2, DimensionUnitType.Absolute, 10));
                    Add(host, Make(DimensionUnitType.Ratio, 1, DimensionUnitType.Absolute, 10));
                    change = () => host.Width = 640;
                    break;
                }
            case Scenario.ReversedAutoGrid:
                {
                    host = MakeHost(ChildrenLayout.AutoGridHorizontal, 400, 300);
                    host.ReversesChildren = true;
                    host.AutoGridHorizontalCells = 3;
                    host.AutoGridVerticalCells = 2;
                    for (int i = 0; i < 5; i++)
                    {
                        Add(host, Make(DimensionUnitType.Ratio, i + 1, DimensionUnitType.Ratio, 1));
                    }
                    change = () => host.Width = 520;
                    break;
                }
            case Scenario.ReversalTurnedOffOnARatioColumn:
                {
                    host = MakeHost(ChildrenLayout.TopToBottomStack, 100, 500);
                    host.ReversesChildren = true;
                    host.StackSpacing = 3;
                    Add(host, Make(DimensionUnitType.Absolute, 10, DimensionUnitType.Ratio, 1));
                    Add(host, Make(DimensionUnitType.Absolute, 10, DimensionUnitType.Absolute, 40));
                    Add(host, Make(DimensionUnitType.Absolute, 10, DimensionUnitType.Ratio, 3));
                    change = () => host.ReversesChildren = false;
                    break;
                }
            default:
                throw new ArgumentOutOfRangeException(nameof(scenario));
        }

        all.Insert(0, host);
        host.UpdateLayout();
        change();
        return Snapshot(all);
    }

    private static string Snapshot(List<GraphicalUiElement> elements)
    {
        StringBuilder builder = new();
        for (int i = 0; i < elements.Count; i++)
        {
            GraphicalUiElement element = elements[i];
            builder.Append(i.ToString(CultureInfo.InvariantCulture))
                .Append(' ').Append(element.AbsoluteLeft.ToString("R", CultureInfo.InvariantCulture))
                .Append(',').Append(element.AbsoluteTop.ToString("R", CultureInfo.InvariantCulture))
                .Append(' ').Append(element.AbsoluteWidth.ToString("R", CultureInfo.InvariantCulture))
                .Append('x').Append(element.AbsoluteHeight.ToString("R", CultureInfo.InvariantCulture))
                .AppendLine();
        }
        return builder.ToString();
    }
}
