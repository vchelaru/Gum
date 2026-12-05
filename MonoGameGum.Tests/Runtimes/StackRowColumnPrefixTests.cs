using Gum.Converters;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using RenderingLibrary.Graphics;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// A stack keeps the size of each row or column as the largest child in it so far. Laying the children out in
/// order, it carries that forward instead of walking the earlier siblings again for each child that is smaller
/// than the largest so far; the result has to be what the walk gives.
/// </summary>
public class StackRowColumnPrefixTests : BaseTestClass
{
    public enum Scenario
    {
        TopToBottomDescending,
        LeftToRightRandom,
        WrappedAlignedWithOffsets,
        HiddenAndIgnoredInterspersed,
        SuspendedChildInWrappedStack,
        ChildResizedAfterItWasPlaced,
        ChildMovedToTheNextLineAfterItWasPlaced,
        SuspendedChildLeftInAnEarlierLine,
        ChildSuspendedAndMovedDuringThePass,
        EarlierChildWidenedDuringThePass,
        WidestChildRemovedDuringThePass,
        WideChildInsertedDuringThePass,
        WidestChildRemovedAfterTheLastWasTakenIn,
    }

    private static ContainerRuntime Box(float width, float height)
    {
        ContainerRuntime box = new();
        box.WidthUnits = DimensionUnitType.Absolute;
        box.HeightUnits = DimensionUnitType.Absolute;
        box.Width = width;
        box.Height = height;
        return box;
    }

    // A stack that wraps its boxes into lines and is sized to them across its lines. The box in the middle takes a
    // percent of the stack along the lines and the stack's size across them, so the stack's wrap pass skips it and
    // lays it out only after the stack under test took the stack in. Growing it then pushes the last box onto a new
    // line, which widens the stack after it was taken in.
    private static ContainerRuntime LinesAroundAParentSizedBox(ChildrenLayout layout)
    {
        bool columns = layout == ChildrenLayout.TopToBottomStack;
        ContainerRuntime lines = new();
        lines.ChildrenLayout = layout;
        lines.WrapsChildren = true;
        lines.WidthUnits = columns ? DimensionUnitType.RelativeToChildren : DimensionUnitType.Absolute;
        lines.Width = columns ? 0 : 45;
        lines.HeightUnits = columns ? DimensionUnitType.Absolute : DimensionUnitType.RelativeToChildren;
        lines.Height = columns ? 45 : 0;
        lines.AddChild(columns ? Box(20, 10) : Box(10, 20));
        ContainerRuntime middle = new();
        middle.WidthUnits = columns ? DimensionUnitType.RelativeToParent : DimensionUnitType.PercentageOfParent;
        middle.Width = columns ? 0 : 10;
        middle.HeightUnits = columns ? DimensionUnitType.PercentageOfParent : DimensionUnitType.RelativeToParent;
        middle.Height = columns ? 10 : 0;
        lines.AddChild(middle);
        lines.AddChild(columns ? Box(20, 10) : Box(10, 20));
        return lines;
    }

    private static float[] RandomSizes(int count, int seed)
    {
        Random random = new(seed);
        float[] sizes = new float[count];
        for (int i = 0; i < sizes.Length; i++)
        {
            sizes[i] = random.Next(5, 60);
        }
        return sizes;
    }

    private static ContainerRuntime Build(Scenario scenario)
    {
        ContainerRuntime stack = Box(400, 300);
        switch (scenario)
        {
            case Scenario.TopToBottomDescending:
                stack.ChildrenLayout = ChildrenLayout.TopToBottomStack;
                for (int i = 0; i < 12; i++)
                {
                    stack.AddChild(Box(60 - i * 5, 10));
                }
                break;
            case Scenario.LeftToRightRandom:
                stack.ChildrenLayout = ChildrenLayout.LeftToRightStack;
                foreach (float height in RandomSizes(count: 16, seed: 11))
                {
                    stack.AddChild(Box(10, height));
                }
                break;
            case Scenario.WrappedAlignedWithOffsets:
                {
                    stack.ChildrenLayout = ChildrenLayout.TopToBottomStack;
                    stack.WrapsChildren = true;
                    stack.Height = 100;
                    float[] widths = RandomSizes(count: 24, seed: 23);
                    for (int i = 0; i < widths.Length; i++)
                    {
                        ContainerRuntime child = Box(widths[i], 15 + (i % 3) * 5);
                        if (i % 3 == 1)
                        {
                            child.XOrigin = HorizontalAlignment.Center;
                            child.XUnits = GeneralUnitType.PixelsFromMiddle;
                        }
                        else if (i % 3 == 2)
                        {
                            child.XOrigin = HorizontalAlignment.Right;
                            child.XUnits = GeneralUnitType.PixelsFromLarge;
                        }
                        if (i % 4 == 0)
                        {
                            child.X = 3;
                        }
                        stack.AddChild(child);
                    }
                }
                break;
            case Scenario.HiddenAndIgnoredInterspersed:
                {
                    stack.ChildrenLayout = ChildrenLayout.TopToBottomStack;
                    stack.WrapsChildren = true;
                    stack.Height = 80;
                    float[] widths = RandomSizes(count: 20, seed: 37);
                    for (int i = 0; i < widths.Length; i++)
                    {
                        ContainerRuntime child = Box(widths[i] + (i % 5 == 0 ? 100 : 0), 12);
                        if (i % 5 == 0)
                        {
                            child.Visible = false;
                        }
                        else if (i % 7 == 0)
                        {
                            child.IgnoredByParentLayout = true;
                        }
                        stack.AddChild(child);
                    }
                }
                break;
            case Scenario.SuspendedChildInWrappedStack:
                {
                    stack.ChildrenLayout = ChildrenLayout.TopToBottomStack;
                    stack.WrapsChildren = true;
                    stack.Height = 60;
                    for (int i = 0; i < 12; i++)
                    {
                        stack.AddChild(Box(40 - i * 3, 15));
                    }
                }
                break;
            case Scenario.ChildResizedAfterItWasPlaced:
                stack.ChildrenLayout = ChildrenLayout.TopToBottomStack;
                stack.AddChild(Box(35, 10));
                stack.AddChild(LinesAroundAParentSizedBox(ChildrenLayout.TopToBottomStack));
                stack.AddChild(Box(15, 10));
                stack.AddChild(Box(10, 10));
                break;
            case Scenario.ChildMovedToTheNextLineAfterItWasPlaced:
                stack.ChildrenLayout = ChildrenLayout.TopToBottomStack;
                stack.WrapsChildren = true;
                stack.Height = 110;
                stack.AddChild(Box(35, 80));
                stack.AddChild(LinesAroundAParentSizedBox(ChildrenLayout.LeftToRightStack));
                stack.AddChild(Box(15, 10));
                stack.AddChild(Box(20, 40));
                break;
            case Scenario.SuspendedChildLeftInAnEarlierLine:
                stack.ChildrenLayout = ChildrenLayout.TopToBottomStack;
                stack.WrapsChildren = true;
                stack.Height = 60;
                stack.AddChild(Box(40, 15));
                stack.AddChild(Box(40, 15));
                stack.AddChild(Box(30, 15));
                stack.AddChild(Box(10, 10));
                stack.AddChild(Box(20, 15));
                break;
            case Scenario.ChildSuspendedAndMovedDuringThePass:
                {
                    stack.ChildrenLayout = ChildrenLayout.TopToBottomStack;
                    stack.WrapsChildren = true;
                    stack.Height = 60;
                    for (int i = 0; i < 8; i++)
                    {
                        stack.AddChild(Box(50 - i * 5, 15));
                    }
                }
                break;
            case Scenario.EarlierChildWidenedDuringThePass:
            case Scenario.WidestChildRemovedDuringThePass:
            case Scenario.WideChildInsertedDuringThePass:
            case Scenario.WidestChildRemovedAfterTheLastWasTakenIn:
                stack.ChildrenLayout = ChildrenLayout.TopToBottomStack;
                for (int i = 0; i < 6; i++)
                {
                    stack.AddChild(Box(50 - i * 5, 15));
                }
                break;
        }
        stack.UpdateLayout();
        return stack;
    }

    // Changes made before the layout under test, the same with or without the shortcut.
    private static void Prepare(Scenario scenario, ContainerRuntime stack)
    {
        switch (scenario)
        {
            case Scenario.SuspendedChildInWrappedStack:
                {
                    // Suspended, so its new size is not laid out and the stack's pass skips it.
                    GraphicalUiElement suspended = stack.Children[2];
                    suspended.SuspendLayout();
                    suspended.Width = 90;
                    ((ContainerRuntime)stack.Children[0]).Width = 10;
                }
                break;
            case Scenario.ChildResizedAfterItWasPlaced:
            case Scenario.ChildMovedToTheNextLineAfterItWasPlaced:
                {
                    GraphicalUiElement.IsAllLayoutSuspended = true;
                    try
                    {
                        GraphicalUiElement middle = stack.Children[1].Children[1];
                        if (scenario == Scenario.ChildResizedAfterItWasPlaced)
                        {
                            middle.Height = 70;
                        }
                        else
                        {
                            middle.Width = 70;
                        }
                    }
                    finally
                    {
                        GraphicalUiElement.IsAllLayoutSuspended = false;
                    }
                }
                break;
            case Scenario.SuspendedChildLeftInAnEarlierLine:
                {
                    // The first child grows so the second starts the next column, while the suspended third keeps
                    // its place in the first, and the children after it stack after it.
                    GraphicalUiElement.IsAllLayoutSuspended = true;
                    try
                    {
                        stack.Children[0].Height = 50;
                    }
                    finally
                    {
                        GraphicalUiElement.IsAllLayoutSuspended = false;
                    }
                    stack.Children[2].SuspendLayout();
                }
                break;
            case Scenario.ChildSuspendedAndMovedDuringThePass:
                {
                    // While the pass lays out a later child, the first child is moved without being laid out. Its
                    // line was recorded wider than it now is, and a later child narrower than that reads it again.
                    GraphicalUiElement first = stack.Children[0];
                    GraphicalUiElement trigger = stack.Children[3];
                    GraphicalUiElement.IsAllLayoutSuspended = true;
                    try
                    {
                        trigger.Width = 41;
                    }
                    finally
                    {
                        GraphicalUiElement.IsAllLayoutSuspended = false;
                    }
                    bool done = false;
                    trigger.SizeChanged += (_, _) =>
                    {
                        if (!done)
                        {
                            done = true;
                            first.SuspendLayout();
                            first.X = 30;
                        }
                    };
                }
                break;
            case Scenario.EarlierChildWidenedDuringThePass:
                {
                    // While the pass lays out the second child, the first is widened and laid out on its own, past
                    // the widest the pass has taken in so far, without laying the stack out again.
                    GraphicalUiElement first = stack.Children[0];
                    GraphicalUiElement trigger = stack.Children[1];
                    GraphicalUiElement.IsAllLayoutSuspended = true;
                    try
                    {
                        trigger.Width = 41;
                    }
                    finally
                    {
                        GraphicalUiElement.IsAllLayoutSuspended = false;
                    }
                    bool done = false;
                    trigger.SizeChanged += (_, _) =>
                    {
                        if (!done)
                        {
                            done = true;
                            GraphicalUiElement.IsAllLayoutSuspended = true;
                            try
                            {
                                first.Width = 70;
                            }
                            finally
                            {
                                GraphicalUiElement.IsAllLayoutSuspended = false;
                            }
                            first.UpdateLayout(GraphicalUiElement.ParentUpdateType.None, int.MaxValue);
                        }
                    };
                }
                break;
            case Scenario.WidestChildRemovedDuringThePass:
            case Scenario.WideChildInsertedDuringThePass:
                {
                    // While the pass lays out the third child, the widest is taken out of the stack, or a wider
                    // one put in before it, without laying the stack out again.
                    GraphicalUiElement trigger = stack.Children[2];
                    GraphicalUiElement.IsAllLayoutSuspended = true;
                    try
                    {
                        trigger.Width = 41;
                    }
                    finally
                    {
                        GraphicalUiElement.IsAllLayoutSuspended = false;
                    }
                    bool done = false;
                    trigger.SizeChanged += (_, _) =>
                    {
                        if (!done)
                        {
                            done = true;
                            GraphicalUiElement.IsAllLayoutSuspended = true;
                            try
                            {
                                if (scenario == Scenario.WidestChildRemovedDuringThePass)
                                {
                                    stack.Children.RemoveAt(0);
                                }
                                else
                                {
                                    stack.Children.Insert(0, Box(90, 15));
                                }
                            }
                            finally
                            {
                                GraphicalUiElement.IsAllLayoutSuspended = false;
                            }
                        }
                    };
                }
                break;
            case Scenario.WidestChildRemovedAfterTheLastWasTakenIn:
                {
                    // The third child is taken in, then lays out its own child, which takes the widest out of the
                    // stack. The children after it shift down, so the one the pass took in last is not where it was.
                    ContainerRuntime inner = Box(5, 5);
                    GraphicalUiElement.IsAllLayoutSuspended = true;
                    try
                    {
                        stack.Children[2].AddChild(inner);
                        inner.Width = 6;
                    }
                    finally
                    {
                        GraphicalUiElement.IsAllLayoutSuspended = false;
                    }
                    bool done = false;
                    inner.SizeChanged += (_, _) =>
                    {
                        if (!done)
                        {
                            done = true;
                            GraphicalUiElement.IsAllLayoutSuspended = true;
                            try
                            {
                                stack.Children.RemoveAt(0);
                            }
                            finally
                            {
                                GraphicalUiElement.IsAllLayoutSuspended = false;
                            }
                        }
                    };
                }
                break;
        }
    }

    private static string Snapshot(GraphicalUiElement element)
    {
        StringBuilder builder = new();
        AppendSnapshot(element, "r", builder);
        return builder.ToString();
    }

    private static void AppendSnapshot(GraphicalUiElement element, string path, StringBuilder builder)
    {
        builder.Append(path)
            .Append(' ').Append(element.AbsoluteLeft.ToString("R", CultureInfo.InvariantCulture))
            .Append(',').Append(element.AbsoluteTop.ToString("R", CultureInfo.InvariantCulture))
            .Append(' ').Append(element.AbsoluteWidth.ToString("R", CultureInfo.InvariantCulture))
            .Append('x').Append(element.AbsoluteHeight.ToString("R", CultureInfo.InvariantCulture))
            .Append(" row ").Append(element.StackedRowOrColumnIndex.ToString(CultureInfo.InvariantCulture));
        if (element.StackedRowOrColumnDimensions != null)
        {
            builder.Append(" dims");
            foreach (float dimension in element.StackedRowOrColumnDimensions)
            {
                builder.Append(' ').Append(dimension.ToString("R", CultureInfo.InvariantCulture));
            }
        }
        builder.AppendLine();
        for (int i = 0; i < element.Children.Count; i++)
        {
            AppendSnapshot(element.Children[i], path + "." + i, builder);
        }
    }

    private static string LayOut(Scenario scenario, bool usePrefixPass, bool reversed = false)
    {
        bool before = GraphicalUiElement.UseRowColumnPrefixPass;
        GraphicalUiElement.UseRowColumnPrefixPass = usePrefixPass;
        try
        {
            ContainerRuntime stack = Build(scenario);
            stack.ReversesChildren = reversed;
            Prepare(scenario, stack);
            stack.UpdateLayout();
            return Snapshot(stack);
        }
        finally
        {
            GraphicalUiElement.UseRowColumnPrefixPass = before;
        }
    }

    [Theory]
    [InlineData(Scenario.TopToBottomDescending)]
    [InlineData(Scenario.LeftToRightRandom)]
    [InlineData(Scenario.WrappedAlignedWithOffsets)]
    [InlineData(Scenario.HiddenAndIgnoredInterspersed)]
    [InlineData(Scenario.SuspendedChildInWrappedStack)]
    [InlineData(Scenario.ChildResizedAfterItWasPlaced)]
    [InlineData(Scenario.ChildMovedToTheNextLineAfterItWasPlaced)]
    [InlineData(Scenario.SuspendedChildLeftInAnEarlierLine)]
    [InlineData(Scenario.ChildSuspendedAndMovedDuringThePass)]
    [InlineData(Scenario.EarlierChildWidenedDuringThePass)]
    [InlineData(Scenario.WidestChildRemovedDuringThePass)]
    [InlineData(Scenario.WideChildInsertedDuringThePass)]
    [InlineData(Scenario.WidestChildRemovedAfterTheLastWasTakenIn)]
    public void UpdateLayout_CarriedRowSizes_MatchWalkingTheSiblings(Scenario scenario)
    {
        string walked = LayOut(scenario, usePrefixPass: false);

        string carried = LayOut(scenario, usePrefixPass: true);

        carried.ShouldBe(walked);
    }

    // A reversed stack fills its lines from the far edge; the lines and their sizes are the same.
    [Theory]
    [InlineData(Scenario.TopToBottomDescending)]
    [InlineData(Scenario.LeftToRightRandom)]
    [InlineData(Scenario.WrappedAlignedWithOffsets)]
    [InlineData(Scenario.HiddenAndIgnoredInterspersed)]
    [InlineData(Scenario.ChildMovedToTheNextLineAfterItWasPlaced)]
    [InlineData(Scenario.WidestChildRemovedDuringThePass)]
    public void UpdateLayout_CarriedRowSizesInAReversedStack_MatchWalkingTheSiblings(Scenario scenario)
    {
        string unreversed = LayOut(scenario, usePrefixPass: true);
        string walked = LayOut(scenario, usePrefixPass: false, reversed: true);

        string carried = LayOut(scenario, usePrefixPass: true, reversed: true);

        carried.ShouldBe(walked);
        carried.ShouldNotBe(unreversed);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void UpdateLayout_ChildrenNarrowerThanTheColumnSoFar_WalksNoSiblings(bool randomOrder, bool reversed)
    {
        ContainerRuntime stack = Box(400, 4000);
        stack.ChildrenLayout = ChildrenLayout.TopToBottomStack;
        stack.ReversesChildren = reversed;
        float[] widths = randomOrder ? RandomSizes(count: 50, seed: 5) : new float[50];
        for (int i = 0; i < widths.Length; i++)
        {
            stack.AddChild(Box(randomOrder ? widths[i] : 200 - i * 3, 10));
        }
        int scansBefore = GraphicalUiElement.RowColumnSiblingScanCount;

        stack.UpdateLayout();

        (GraphicalUiElement.RowColumnSiblingScanCount - scansBefore).ShouldBe(0);
        stack.StackedRowOrColumnDimensions!.Count.ShouldBe(1);
        float widest = 0;
        foreach (GraphicalUiElement child in stack.Children)
        {
            widest = Math.Max(widest, child.AbsoluteWidth);
        }
        stack.StackedRowOrColumnDimensions[0].ShouldBe(widest);
    }
}
