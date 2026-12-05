using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Forms.Controls;
using Gum.Forms.DefaultVisuals.V3;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;

namespace Gum.Layout.Benchmarks;

/// <summary>
/// A built element tree plus the node a benchmark edits.
/// </summary>
/// <param name="Root">The element whose <c>UpdateLayout</c> a full-layout run calls.</param>
/// <param name="Leaf">The element a leaf-edit run changes the width of.</param>
/// <param name="NodeCount">Total elements in the tree, root included.</param>
public sealed record TreeUnderTest(GraphicalUiElement Root, GraphicalUiElement Leaf, int NodeCount)
{
    /// <summary>The value texts a debug panel changes every frame; empty for shapes without them.</summary>
    public IReadOnlyList<TextRuntime> ValueTexts { get; init; } = Array.Empty<TextRuntime>();

    /// <summary>The controls a hover scenario rolls on and off; empty for shapes without them.</summary>
    public IReadOnlyList<HoverTarget> HoverTargets { get; init; } = Array.Empty<HoverTarget>();

    /// <summary>A built row not attached to the tree, so an append scenario keeps construction out of its timing.</summary>
    public GraphicalUiElement? DetachedRow { get; init; }
}

/// <summary>A control's visual and the states the cursor rolling on and off it applies.</summary>
public sealed record HoverTarget(GraphicalUiElement Visual, StateSave RollOn, StateSave RollOff);

/// <summary>How the children of <see cref="LayoutTreeShapes.VaryingWidthStack"/> vary across the stack's cross axis.</summary>
public enum CrossAxisDistribution
{
    /// <summary>Every child is as wide as the first.</summary>
    Equal,
    /// <summary>Each child is wider than the one before.</summary>
    Ascending,
    /// <summary>Each child is narrower than the one before.</summary>
    Descending,
    /// <summary>Widths from a seeded random sequence.</summary>
    Random,
}

/// <summary>
/// Builders for the tree shapes the layout benchmarks measure. Each builds the tree with layout
/// globally suspended, then runs one full layout so the first measured run starts from a settled tree.
/// </summary>
public static class LayoutTreeShapes
{
    private const float CanvasWidth = 800;
    private const float CanvasHeight = 600;
    private const int SiblingsPerLevel = 3;

    /// <summary>One Regular container with <paramref name="count"/> absolute children.</summary>
    public static TreeUnderTest FlatRegular(int count)
    {
        return Build(() =>
        {
            ContainerRuntime root = Box(CanvasWidth, CanvasHeight);
            ContainerRuntime leaf = Box(10, 10);
            for (int i = 0; i < count; i++)
            {
                root.AddChild(i == count / 2 ? leaf : Box(10, 10));
            }
            return new TreeUnderTest(root, leaf, count + 1);
        });
    }

    /// <summary>A content-height vertical stack of <paramref name="count"/> absolute children, like a list's inner panel.</summary>
    public static TreeUnderTest VerticalStack(int count)
    {
        return Build(() =>
        {
            ContainerRuntime root = ContentHeightStack(ChildrenLayout.TopToBottomStack, 400);
            ContainerRuntime leaf = Box(100, 20);
            for (int i = 0; i < count; i++)
            {
                root.AddChild(i == count / 2 ? leaf : Box(100, 20));
            }
            return new TreeUnderTest(root, leaf, count + 1);
        });
    }

    /// <summary>A fixed-size vertical stack of <paramref name="count"/> absolute children, like a menu of fixed height.</summary>
    public static TreeUnderTest FixedSizeStack(int count)
    {
        return Build(() =>
        {
            ContainerRuntime root = Box(400, CanvasHeight);
            root.ChildrenLayout = ChildrenLayout.TopToBottomStack;
            ContainerRuntime leaf = Box(100, 20);
            for (int i = 0; i < count; i++)
            {
                root.AddChild(i == count / 2 ? leaf : Box(100, 20));
            }
            return new TreeUnderTest(root, leaf, count + 1);
        });
    }

    /// <summary>A fixed-size auto grid, ten columns wide, of <paramref name="count"/> absolute children.</summary>
    public static TreeUnderTest AutoGrid(int count)
    {
        return Build(() =>
        {
            ContainerRuntime root = Box(CanvasWidth, CanvasHeight);
            root.ChildrenLayout = ChildrenLayout.AutoGridHorizontal;
            root.AutoGridHorizontalCells = 10;
            ContainerRuntime leaf = Box(10, 10);
            for (int i = 0; i < count; i++)
            {
                root.AddChild(i == count / 2 ? leaf : Box(10, 10));
            }
            return new TreeUnderTest(root, leaf, count + 1);
        });
    }

    /// <summary>A content-height auto grid, ten columns wide, of <paramref name="count"/> absolute children.</summary>
    public static TreeUnderTest AutoGridContentHeight(int count)
    {
        return Build(() =>
        {
            ContainerRuntime root = ContentHeightStack(ChildrenLayout.AutoGridHorizontal, CanvasWidth);
            root.AutoGridHorizontalCells = 10;
            ContainerRuntime leaf = Box(10, 10);
            for (int i = 0; i < count; i++)
            {
                root.AddChild(i == count / 2 ? leaf : Box(10, 10));
            }
            return new TreeUnderTest(root, leaf, count + 1);
        });
    }

    /// <summary>A content-height horizontal stack that wraps, of <paramref name="count"/> absolute children.</summary>
    public static TreeUnderTest WrappingStack(int count)
    {
        return Build(() =>
        {
            ContainerRuntime root = ContentHeightStack(ChildrenLayout.LeftToRightStack, CanvasWidth);
            root.WrapsChildren = true;
            ContainerRuntime leaf = Box(30, 20);
            for (int i = 0; i < count; i++)
            {
                root.AddChild(i == count / 2 ? leaf : Box(30, 20));
            }
            return new TreeUnderTest(root, leaf, count + 1);
        });
    }

    /// <summary>A vertical stack of <paramref name="rows"/> content-sized horizontal rows, three absolute cells each.</summary>
    public static TreeUnderTest StackOfContentSizedRows(int rows)
    {
        return Build(() =>
        {
            ContainerRuntime root = ContentHeightStack(ChildrenLayout.TopToBottomStack, 400);
            ContainerRuntime leaf = Box(50, 20);
            int nodes = 1;
            for (int i = 0; i < rows; i++)
            {
                ContainerRuntime row = ContentSized(ChildrenLayout.LeftToRightStack);
                row.AddChild(Box(50, 20));
                row.AddChild(i == rows / 2 ? leaf : Box(50, 20));
                row.AddChild(Box(50, 20));
                root.AddChild(row);
                nodes += 4;
            }
            return new TreeUnderTest(root, leaf, nodes);
        });
    }

    /// <summary>
    /// A chain <paramref name="depth"/> levels deep where every level is a content-sized vertical stack
    /// holding some absolute siblings and the next level.
    /// </summary>
    public static TreeUnderTest DeepContentSized(int depth)
    {
        return Build(() => Chain(depth, _ => ContentSized(ChildrenLayout.TopToBottomStack)));
    }

    /// <summary>A chain <paramref name="depth"/> levels deep where every level is a Regular, percent-of-parent container.</summary>
    public static TreeUnderTest DeepPercentOfParent(int depth)
    {
        return Build(() => Chain(depth, _ => PercentOfParent()));
    }

    /// <summary>
    /// A chain where levels alternate between content-sized stacks (size flows up from children) and
    /// percent-of-parent width containers with content height (width flows down, height flows up).
    /// </summary>
    public static TreeUnderTest ZigZag(int depth)
    {
        return Build(() => Chain(depth, level => level % 2 == 0
            ? ContentSized(ChildrenLayout.TopToBottomStack)
            : PercentWidthContentHeight(ChildrenLayout.TopToBottomStack)));
    }

    /// <summary>A fixed-width horizontal stack of <paramref name="count"/> <c>Ratio</c>-width children.</summary>
    public static TreeUnderTest RatioRow(int count)
    {
        return Build(() =>
        {
            ContainerRuntime root = Box(CanvasWidth, 40);
            root.ChildrenLayout = ChildrenLayout.LeftToRightStack;
            ContainerRuntime leaf = RatioBox();
            for (int i = 0; i < count; i++)
            {
                root.AddChild(i == count / 2 ? leaf : RatioBox());
            }
            return new TreeUnderTest(root, leaf, count + 1);
        });
    }

    /// <summary>
    /// A chain <paramref name="depth"/> levels deep where every level is a content-high vertical stack holding
    /// the next level, sized <c>Ratio</c> wide, and then a 10x5 box.
    /// </summary>
    public static TreeUnderTest RatioNestedChain(int depth)
    {
        return Build(() =>
        {
            ContainerRuntime root = ContentHeightStack(ChildrenLayout.TopToBottomStack, 400);
            ContainerRuntime current = root;
            int nodes = 1;
            for (int level = 0; level < depth; level++)
            {
                ContainerRuntime next = ContentHeightStack(ChildrenLayout.TopToBottomStack, 1);
                next.WidthUnits = DimensionUnitType.Ratio;
                current.AddChild(next);
                current.AddChild(Box(10, 5));
                current = next;
                nodes += 2;
            }
            ContainerRuntime leaf = Box(30, 10);
            current.AddChild(leaf);
            return new TreeUnderTest(root, leaf, nodes + 1);
        });
    }

    /// <summary>
    /// A content-height vertical stack of <paramref name="count"/> children whose widths, the stack's cross axis,
    /// follow <paramref name="distribution"/>. The stack keeps the widest child as its column width, so a child
    /// narrower than the widest so far makes it look at its earlier siblings again; ascending and equal widths
    /// never do. Its leaf is edited on the main axis (height) so the distribution survives the edit.
    /// </summary>
    public static TreeUnderTest VaryingWidthStack(CrossAxisDistribution distribution, int count)
    {
        return Build(() =>
        {
            ContainerRuntime root = ContentHeightStack(ChildrenLayout.TopToBottomStack, 400);
            Random random = new(count);
            ContainerRuntime? leaf = null;
            for (int i = 0; i < count; i++)
            {
                float width = distribution switch
                {
                    CrossAxisDistribution.Equal => 100,
                    CrossAxisDistribution.Ascending => 10 + 90f * i / count,
                    CrossAxisDistribution.Descending => 100 - 90f * i / count,
                    _ => 10 + random.Next(0, 91),
                };
                ContainerRuntime child = Box(width, 20);
                if (i == count / 2)
                {
                    leaf = child;
                }
                root.AddChild(child);
            }
            return new TreeUnderTest(root, leaf!, count + 1);
        });
    }

    /// <summary>Names the order of the root's children's widths, and the widest, for a benchmark report.</summary>
    public static string DescribeChildWidths(TreeUnderTest tree)
    {
        IReadOnlyList<GraphicalUiElement> children = tree.Root.Children!.OfType<GraphicalUiElement>().ToList();
        bool ascending = true;
        bool descending = true;
        bool equal = true;
        for (int i = 1; i < children.Count; i++)
        {
            float previous = children[i - 1].AbsoluteWidth;
            float current = children[i].AbsoluteWidth;
            ascending &= current >= previous;
            descending &= current <= previous;
            equal &= current == previous;
        }
        string order = equal ? "equal" : ascending ? "ascending" : descending ? "descending" : "mixed";
        float widest = children.Count == 0 ? 0 : children.Max(c => c.AbsoluteWidth);
        return $"{order}, widest {widest}";
    }

    /// <summary>
    /// A debug panel: a vertical StackPanel of <paramref name="rows"/> horizontal rows, each holding a name Label
    /// and a value Label, with a Button on every third row and a CheckBox on every fifth. Hundreds of visuals
    /// with texts and nine-slices, unlike a stack of plain boxes.
    /// </summary>
    public static TreeUnderTest MixedDebugPanel(int rows)
    {
        return Build(() => DebugPanel(rows, fixedWidthValues: false, clipSize: null));
    }

    /// <summary>
    /// <see cref="MixedDebugPanel"/> with every value Label given a fixed width, so a value whose text changes width
    /// does not change its row's width.
    /// </summary>
    public static TreeUnderTest MixedDebugPanelFixedWidthValues(int rows)
    {
        return Build(() => DebugPanel(rows, fixedWidthValues: true, clipSize: null));
    }

    /// <summary>
    /// <see cref="MixedDebugPanel"/> inside a small container that clips it, like a compact overlay that shows only
    /// part of a long panel, so per-node numbers are not read only from an unclipped panel.
    /// </summary>
    public static TreeUnderTest MixedDebugPanelClipped(int rows)
    {
        return Build(() => DebugPanel(rows, fixedWidthValues: false, clipSize: (300, 200)));
    }

    /// <summary>
    /// A content-height vertical stack of <paramref name="count"/> boxes plus a built, unattached row of three boxes,
    /// for appending and removing a subtree without building it inside the timing.
    /// </summary>
    public static TreeUnderTest StackWithDetachedRow(int count)
    {
        TreeUnderTest stack = VerticalStack(count);
        ContainerRuntime row = ContentSized(ChildrenLayout.LeftToRightStack);
        row.AddChild(Box(50, 20));
        row.AddChild(Box(50, 20));
        row.AddChild(Box(50, 20));
        row.UpdateLayout();
        return stack with { DetachedRow = row };
    }

    /// <summary>Counts <paramref name="element"/> and every element under it.</summary>
    public static int CountNodes(GraphicalUiElement element)
    {
        int count = 1;
        if (element.Children != null)
        {
            foreach (GraphicalUiElement child in element.Children.OfType<GraphicalUiElement>())
            {
                count += CountNodes(child);
            }
        }
        return count;
    }

    private static TreeUnderTest DebugPanel(int rows, bool fixedWidthValues, (float Width, float Height)? clipSize)
    {
        StackPanel panel = new();
        List<TextRuntime> valueTexts = new();
        List<HoverTarget> hoverTargets = new();
        GraphicalUiElement? leaf = null;
        for (int i = 0; i < rows; i++)
        {
            StackPanel row = new();
            row.Orientation = Orientation.Horizontal;
            panel.AddChild(row);

            Label name = new();
            name.Text = "Counter " + i;
            row.AddChild(name);

            Label value = new();
            value.Text = "Val 1000";
            if (fixedWidthValues)
            {
                value.Visual.WidthUnits = DimensionUnitType.Absolute;
                value.Visual.Width = 80;
            }
            row.AddChild(value);
            valueTexts.Add((TextRuntime)value.Visual);
            if (i == rows / 2)
            {
                leaf = value.Visual;
            }

            if (i % 3 == 0)
            {
                Button button = new();
                button.Text = "Reset";
                row.AddChild(button);
                ButtonVisual buttonVisual = (ButtonVisual)button.Visual;
                hoverTargets.Add(new HoverTarget(buttonVisual, buttonVisual.States.Highlighted, buttonVisual.States.Enabled));
            }
            if (i % 5 == 0)
            {
                CheckBox checkBox = new();
                checkBox.Text = "On";
                row.AddChild(checkBox);
                CheckBoxVisual checkBoxVisual = (CheckBoxVisual)checkBox.Visual;
                hoverTargets.Add(new HoverTarget(checkBoxVisual, checkBoxVisual.States.HighlightedOff, checkBoxVisual.States.EnabledOff));
            }
        }

        GraphicalUiElement root = panel.Visual;
        if (clipSize is (float clipWidth, float clipHeight))
        {
            ContainerRuntime clip = Box(clipWidth, clipHeight);
            clip.ClipsChildren = true;
            clip.AddChild(panel.Visual);
            root = clip;
        }

        return new TreeUnderTest(root, leaf!, CountNodes(root))
        {
            ValueTexts = valueTexts,
            HoverTargets = hoverTargets,
        };
    }

    private static TreeUnderTest Chain(int depth, Func<int, ContainerRuntime> createLevel)
    {
        ContainerRuntime root = createLevel(0);
        ContainerRuntime current = root;
        int nodes = 1;
        for (int level = 1; level < depth; level++)
        {
            for (int i = 0; i < SiblingsPerLevel; i++)
            {
                current.AddChild(Box(30, 10));
                nodes++;
            }
            ContainerRuntime next = createLevel(level);
            current.AddChild(next);
            current = next;
            nodes++;
        }
        ContainerRuntime leaf = Box(30, 10);
        current.AddChild(leaf);
        return new TreeUnderTest(root, leaf, nodes + 1);
    }

    private static TreeUnderTest Build(Func<TreeUnderTest> create)
    {
        GraphicalUiElement.IsAllLayoutSuspended = true;
        TreeUnderTest tree;
        try
        {
            tree = create();
        }
        finally
        {
            GraphicalUiElement.IsAllLayoutSuspended = false;
        }
        tree.Root.UpdateLayout();
        return tree;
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

    private static ContainerRuntime RatioBox()
    {
        ContainerRuntime box = Box(1, 20);
        box.WidthUnits = DimensionUnitType.Ratio;
        return box;
    }

    private static ContainerRuntime ContentSized(ChildrenLayout layout)
    {
        ContainerRuntime container = new();
        container.WidthUnits = DimensionUnitType.RelativeToChildren;
        container.HeightUnits = DimensionUnitType.RelativeToChildren;
        container.Width = 0;
        container.Height = 0;
        container.ChildrenLayout = layout;
        return container;
    }

    private static ContainerRuntime ContentHeightStack(ChildrenLayout layout, float width)
    {
        ContainerRuntime container = new();
        container.WidthUnits = DimensionUnitType.Absolute;
        container.Width = width;
        container.HeightUnits = DimensionUnitType.RelativeToChildren;
        container.Height = 0;
        container.ChildrenLayout = layout;
        return container;
    }

    private static ContainerRuntime PercentOfParent()
    {
        ContainerRuntime container = new();
        container.WidthUnits = DimensionUnitType.PercentageOfParent;
        container.HeightUnits = DimensionUnitType.PercentageOfParent;
        container.Width = 100;
        container.Height = 100;
        return container;
    }

    private static ContainerRuntime PercentWidthContentHeight(ChildrenLayout layout)
    {
        ContainerRuntime container = new();
        container.WidthUnits = DimensionUnitType.PercentageOfParent;
        container.Width = 100;
        container.HeightUnits = DimensionUnitType.RelativeToChildren;
        container.Height = 0;
        container.ChildrenLayout = layout;
        return container;
    }
}
