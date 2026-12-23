using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Globalization;
using System.Text;
using Gum.Converters;
using Gum.DataTypes;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using MonoGameGum.TestsCommon;
using RenderingLibrary;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// Refilling a list one item at a time does the same work for each added row however many rows there are (#9639),
/// and gives the same rows, positions and events as laying every row out again.
/// </summary>
public class ListBoxRefillTests : BaseTestClass
{
    public override void Dispose()
    {
        GraphicalUiElement.SkipUnchangedChildrenOnAppend = true;
        base.Dispose();
    }

    public enum Kind
    {
        ListBox,
        HiddenListBox,
        ItemsControl,
    }

    private static ItemsControl CreateInRoot(Kind kind)
    {
        ItemsControl control = kind == Kind.ItemsControl ? new ItemsControl() : new ListBox();
        control.IsVisible = kind != Kind.HiddenListBox;
        Gum.GumService.Default.Root.Children!.Add(control.Visual);
        return control;
    }

    private static void Add(ItemsControl control, int count)
    {
        for (int i = 0; i < count; i++)
        {
            // Rows of different widths make the stack find its column's size again.
            control.Items.Add("Item " + new string('x', i % 7));
        }
    }

    [Theory]
    [InlineData(Kind.ListBox)]
    [InlineData(Kind.HiddenListBox)]
    [InlineData(Kind.ItemsControl)]
    public void ItemsAdd_WorkPerRowStaysLevel_AfterClear(Kind kind)
    {
        ItemsControl control = CreateInRoot(kind);
        Add(control, 30);
        control.Items.Clear();

        Add(control, 63);
        (WorkCounters Work, int FontChecks) few = Measure(() => Add(control, 14));
        Add(control, 140);
        (WorkCounters Work, int FontChecks) many = Measure(() => Add(control, 14));

        many.Work.UpdateLayoutCalls.ShouldBeLessThanOrEqualTo(few.Work.UpdateLayoutCalls);
        many.Work.PlaceOnlyVisits.ShouldBeLessThanOrEqualTo(few.Work.PlaceOnlyVisits);
        many.Work.LayoutResumedRaises.ShouldBeLessThanOrEqualTo(few.Work.LayoutResumedRaises);
        many.Work.RowColumnSiblingScans.ShouldBeLessThanOrEqualTo(few.Work.RowColumnSiblingScans);
        many.FontChecks.ShouldBeLessThanOrEqualTo(few.FontChecks);
    }

    private static (WorkCounters Work, int FontChecks) Measure(Action action)
    {
        int fontChecksBefore = GraphicalUiElement.FontCheckCount;
        WorkCounters work = WorkCounters.Measure(action);
        return (work, GraphicalUiElement.FontCheckCount - fontChecksBefore);
    }

    [Fact]
    public void Refill_ShouldRaiseTheSameEventsInTheSameOrder_AndKeepNoSelection()
    {
        ListBox listBox = (ListBox)CreateInRoot(Kind.ListBox);
        Add(listBox, 5);
        listBox.SelectedIndex = 3;
        List<ListBoxItem> oldRows = new List<ListBoxItem>(listBox.ListBoxItems);
        List<string> log = new List<string>();
        listBox.ItemsCollectionChanged += (_, e) => log.Add(e.Action + " " + e.NewStartingIndex);
        listBox.SelectionChanged += (_, e) => log.Add("selection -" + e.RemovedItems.Count + " +" + e.AddedItems.Count);

        listBox.Items.Clear();
        listBox.Items.Add("a");
        listBox.Items.Add("b");

        log.ShouldBe(new[]
        {
            "selection -1 +0",
            NotifyCollectionChangedAction.Reset + " -1",
            NotifyCollectionChangedAction.Add + " 0",
            NotifyCollectionChangedAction.Add + " 1",
        });
        listBox.SelectedIndex.ShouldBe(-1);
        listBox.ListBoxItems.Count.ShouldBe(2);
        listBox.ListBoxItems[0].DataObject.ShouldBe("a");
        listBox.ListBoxItems[1].DataObject.ShouldBe("b");
        foreach (ListBoxItem oldRow in oldRows)
        {
            listBox.ListBoxItems.ShouldNotContain(oldRow);
        }
    }

    [Fact]
    public void ItemsAdd_ShouldMoveRowsUp_WhenASizeChangedHandlerRemovesTheFirstRow()
    {
        ListBox listBox = new() { Width = 200, Height = 150 };
        Gum.GumService.Default.Root.Children!.Add(listBox.Visual);
        listBox.InnerPanel.SizeChanged += (_, _) =>
        {
            if (listBox.Items.Count > 10)
            {
                listBox.Items.RemoveAt(0);
            }
        };

        Add(listBox, 14);

        float expectedTop = listBox.InnerPanel.AbsoluteTop;
        foreach (ListBoxItem row in listBox.ListBoxItems)
        {
            row.Visual.AbsoluteTop.ShouldBe(expectedTop, tolerance: 0.01f);
            expectedTop += row.Visual.AbsoluteHeight + listBox.InnerPanel.StackSpacing;
        }
    }

    public enum StackEdit
    {
        StackSpacing,
        UseFixedStackChildrenSize,
        Rotation,
        GlobalFontScale,
        RemoveFirst,
        Move,
        InsertEmptyFirst,
    }

    // The two ways an edit of the stack itself is first seen by the layout of an append.
    [Theory]
    [InlineData(StackEdit.StackSpacing, false)]
    [InlineData(StackEdit.StackSpacing, true)]
    [InlineData(StackEdit.UseFixedStackChildrenSize, false)]
    [InlineData(StackEdit.UseFixedStackChildrenSize, true)]
    [InlineData(StackEdit.Rotation, false)]
    [InlineData(StackEdit.Rotation, true)]
    [InlineData(StackEdit.GlobalFontScale, false)]
    [InlineData(StackEdit.RemoveFirst, false)]
    [InlineData(StackEdit.RemoveFirst, true)]
    [InlineData(StackEdit.Move, false)]
    [InlineData(StackEdit.Move, true)]
    [InlineData(StackEdit.InsertEmptyFirst, false)]
    [InlineData(StackEdit.InsertEmptyFirst, true)]
    public void Append_ShouldMatchPlacingEveryRow_WhenTheStackWasEdited(StackEdit edit, bool fromHandler)
    {
        string expected = AppendAfterEdit(edit, fromHandler, skip: false, out bool wasEdited);
        wasEdited.ShouldBeTrue();

        AppendAfterEdit(edit, fromHandler, skip: true, out _).ShouldBe(expected);
    }

    [Fact]
    public void Append_ShouldLeaveALayoutPendingOnASuspendedRow()
    {
        ContainerRuntime stack = CreateStack(new ContainerRuntime());
        for (int i = 0; i < 5; i++)
        {
            ContainerRuntime row = new() { Width = 20, Height = 10 };
            row.HeightUnits = DimensionUnitType.AbsoluteMultipliedByFontScale;
            stack.AddChild(row);
        }
        GraphicalUiElement suspendedRow = stack.Children![1];

        suspendedRow.SuspendLayout();
        stack.AddChild(new ContainerRuntime { Width = 20, Height = 10 });
        GraphicalUiElement.GlobalFontScale = 2;
        suspendedRow.ResumeLayout();

        suspendedRow.AbsoluteHeight.ShouldBe(20);
    }

    [Fact]
    public void Append_ShouldVisitTheFirstRowOnce_WhenItsSizeStandsForEveryRow()
    {
        MeasureAppendToFixedSizeRows(skip: true).ShouldBe(MeasureAppendToFixedSizeRows(skip: false));
    }

    // The first append after a layout of every row, which finds nothing to skip yet.
    private static WorkCounters MeasureAppendToFixedSizeRows(bool skip)
    {
        GraphicalUiElement.SkipUnchangedChildrenOnAppend = skip;
        ContainerRuntime stack = CreateStack(new ContainerRuntime());
        stack.WidthUnits = DimensionUnitType.Absolute;
        stack.UseFixedStackChildrenSize = true;
        for (int i = 0; i < 5; i++)
        {
            stack.AddChild(new ContainerRuntime { Width = 20, Height = 10 });
        }
        stack.UpdateLayout();
        ContainerRuntime added = new() { Width = 20, Height = 10 };

        return WorkCounters.Measure(() => stack.AddChild(added));
    }

    public enum RowHandler
    {
        SizeChanged,
        PositionChanged,
        ChildSizeChanged,
        ParentChanged,
        SizeChangedHides,
    }

    // The scroll bar that appears part way narrows every row, so each handler runs inside its row's own layout.
    [Theory]
    [InlineData(RowHandler.SizeChanged)]
    [InlineData(RowHandler.PositionChanged)]
    [InlineData(RowHandler.ChildSizeChanged)]
    [InlineData(RowHandler.ParentChanged)]
    [InlineData(RowHandler.SizeChangedHides)]
    public void ItemsAdd_ShouldMatchPlacingEveryRow_WhenARowsHandlerEditsTheRow(RowHandler handler)
    {
        string expected = AddRowsThatEditThemselves(handler, skip: false);

        AddRowsThatEditThemselves(handler, skip: true).ShouldBe(expected);
    }

    private static string AddRowsThatEditThemselves(RowHandler handler, bool skip)
    {
        GraphicalUiElement.SkipUnchangedChildrenOnAppend = skip;
        ItemsControl control = new() { Width = 200, Height = 100 };
        Gum.GumService.Default.Root.Children!.Add(control.Visual);
        for (int i = 0; i < 9; i++)
        {
            ContainerRuntime row = new() { Width = 0, WidthUnits = DimensionUnitType.RelativeToParent, Height = 20 };
            ContainerRuntime child = new() { Width = 0, WidthUnits = DimensionUnitType.RelativeToParent, Height = 5 };
            row.AddChild(child);
            void FitHeight() => row.Height = (float)Math.Round(row.AbsoluteWidth / 10);
            switch (handler)
            {
                case RowHandler.SizeChanged: row.SizeChanged += (_, _) => FitHeight(); break;
                case RowHandler.PositionChanged: row.PositionChanged += (_, _) => FitHeight(); break;
                case RowHandler.ChildSizeChanged: child.SizeChanged += (_, _) => FitHeight(); break;
                case RowHandler.ParentChanged: row.ParentChanged += (_, _) => FitHeight(); break;
                case RowHandler.SizeChangedHides: row.SizeChanged += (_, _) => row.Visible = row.AbsoluteWidth > 190; break;
            }
            control.Items.Add(row);
        }

        StringBuilder log = new StringBuilder();
        Describe(control.Visual, log);
        control.Visual.Parent = null;
        return log.ToString();
    }

    [Fact]
    public void Append_ShouldMatchAForcedLayout_WhenTheStackAndARowAreClones()
    {
        ContainerRuntime source = CreateStack(new ContainerRuntime());
        for (int i = 0; i < 5; i++)
        {
            source.AddChild(new ContainerRuntime { Width = 20, Height = 10 + i });
        }
        GraphicalUiElement stack = source.Clone();
        source.Parent!.AddChild(stack);
        stack.AddChild(new ContainerRuntime { Width = 20, Height = 7 });
        for (int i = 0; i < 3; i++)
        {
            stack.AddChild(source.Children![i + 1].Clone());
            stack.AddChild(new ContainerRuntime { Width = 20, Height = 3 });
        }

        StringBuilder appended = new StringBuilder();
        Describe(stack, appended);
        GraphicalUiElement.SkipRepeatedChildLayouts = false;
        stack.UpdateLayout();
        GraphicalUiElement.SkipRepeatedChildLayouts = true;
        StringBuilder forced = new StringBuilder();
        Describe(stack, forced);

        stack.Children!.Count.ShouldBe(7);
        appended.ToString().ShouldBe(forced.ToString());
        source.Children![4].AbsoluteTop.ShouldBe(source.AbsoluteTop + 10 + 11 + 12 + 13);
    }

    private static string AppendAfterEdit(StackEdit edit, bool fromHandler, bool skip, out bool wasEdited)
    {
        GraphicalUiElement.SkipUnchangedChildrenOnAppend = skip;
        GraphicalUiElement.GlobalFontScale = 1;
        ContainerRuntime stack = CreateStack(new ContainerRuntime());
        GraphicalUiElement outer = stack.Parent!;
        if (edit == StackEdit.GlobalFontScale)
        {
            // Sizing from its children would lay each row out twice and hide a row that was left as it was.
            stack.HeightUnits = DimensionUnitType.Absolute;
            stack.Height = 150;
        }
        if (!fromHandler)
        {
            // The outer element has to hear of the stack's size, so an edit of the stack is left to it.
            outer.HeightUnits = DimensionUnitType.RelativeToChildren;
        }
        stack.StackSpacing = edit == StackEdit.InsertEmptyFirst ? 5 : 0;
        void AddRow(float height)
        {
            ContainerRuntime row = new() { Width = 20, Height = height };
            row.HeightUnits = DimensionUnitType.AbsoluteMultipliedByFontScale;
            stack.AddChild(row);
        }
        for (int i = 0; i < 6; i++)
        {
            AddRow(10 + i);
        }

        bool edited = false;
        void Edit()
        {
            if (edited)
            {
                return;
            }
            edited = true;
            switch (edit)
            {
                case StackEdit.StackSpacing: stack.StackSpacing = 5; break;
                case StackEdit.UseFixedStackChildrenSize: stack.UseFixedStackChildrenSize = true; break;
                case StackEdit.Rotation: stack.Rotation = 90; break;
                case StackEdit.GlobalFontScale: GraphicalUiElement.GlobalFontScale = 2; break;
                case StackEdit.RemoveFirst: stack.Children!.RemoveAt(0); break;
                case StackEdit.Move: stack.Children!.Move(0, 3); break;
                case StackEdit.InsertEmptyFirst:
                    stack.Children!.Insert(0, new ContainerRuntime { Width = 0, Height = 0 });
                    break;
            }
        }

        if (fromHandler)
        {
            stack.SizeChanged += (_, _) => Edit();
        }
        else
        {
            outer.SuspendLayout();
            Edit();
        }
        AddRow(16);
        AddRow(17);

        wasEdited = edited;
        StringBuilder log = new StringBuilder();
        Describe(stack, log);
        GraphicalUiElement.GlobalFontScale = 1;
        outer.Parent = null;
        return log.ToString();
    }

    // Random edits between adds, compared with laying out every row on every add.
    [Fact]
    public void ItemsAdd_ShouldMatchLayingEveryRowOutAgain_WhenRowsAreEditedBetweenAdds()
    {
        for (int seed = 0; seed < SweepScale.Cases(200); seed++)
        {
            string expected = RunScript(seed, skip: false);
            string actual = RunScript(seed, skip: true);

            (actual == expected).ShouldBeTrue("seed " + seed + FirstDifference(expected, actual));
        }
    }

    private static string FirstDifference(string expected, string actual)
    {
        string[] expectedLines = expected.Split('\n');
        string[] actualLines = actual.Split('\n');
        string step = "";
        for (int i = 0; i < Math.Min(expectedLines.Length, actualLines.Length); i++)
        {
            if (expectedLines[i].StartsWith("step"))
            {
                step = expectedLines[i];
            }
            if (expectedLines[i] != actualLines[i])
            {
                return $" after {step}: expected <{expectedLines[i]}> but was <{actualLines[i]}>";
            }
        }
        return "";
    }

    private static string RunScript(int seed, bool skip)
    {
        GraphicalUiElement.SkipUnchangedChildrenOnAppend = skip;
        Gum.GumService.Default.Root.Children!.Clear();
        GraphicalUiElement.GlobalFontScale = 1;
        Random random = new Random(seed);
        StringBuilder log = new StringBuilder();
        // Rotating or wrapping a scroll viewer's panel can make its scroll bars show and hide without end, so only a plain stack gets those edits.
        bool isPlainStack = random.Next(4) == 0;
        ItemsControl control = CreateInRoot((Kind)random.Next(3));
        GraphicalUiElement panel = isPlainStack ? CreateStack(control.Visual) : control.InnerPanel;
        GraphicalUiElement outer = isPlainStack ? panel.Parent! : control.Visual;
        if (random.Next(4) == 0)
        {
            panel.ChildrenLayout = ChildrenLayout.LeftToRightStack;
        }
        int rowNumber = 0;

        void AddRow()
        {
            GraphicalUiElement row;
            if (random.Next(3) == 0)
            {
                ContainerRuntime container = new();
                container.Width = random.Next(10, 60);
                container.Height = random.Next(5, 30);
                container.WidthUnits = Pick(DimensionUnitType.Absolute, DimensionUnitType.RelativeToParent,
                    DimensionUnitType.RelativeToChildren, DimensionUnitType.PercentageOfParent);
                container.HeightUnits = Pick(DimensionUnitType.Absolute, DimensionUnitType.RelativeToChildren,
                    DimensionUnitType.PercentageOfOtherDimension, DimensionUnitType.Absolute);
                container.XUnits = random.Next(4) == 0 ? GeneralUnitType.PixelsFromMiddle : GeneralUnitType.PixelsFromSmall;
                container.Children!.Add(new ContainerRuntime { Width = random.Next(5, 40), Height = random.Next(5, 40) });
                row = container;
                AddItem(container);
            }
            else if (isPlainStack)
            {
                row = new TextRuntime { Text = "Item " + new string('x', random.Next(8)) };
                AddItem(row);
            }
            else
            {
                control.Items.Add("Item " + new string('x', random.Next(8)));
                row = panel.Children![panel.Children.Count - 1];
            }
            string name = "row" + rowNumber++;
            row.Name = name;
            row.PositionChanged += (_, _) => log.Append(name).Append(" moved;");
            row.SizeChanged += (_, _) => log.Append(name).Append(" sized;");
        }

        void AddItem(GraphicalUiElement row)
        {
            if (isPlainStack)
            {
                panel.AddChild(row);
            }
            else
            {
                control.Items.Add(row);
            }
        }

        T Pick<T>(params T[] values) => values[random.Next(values.Length)];

        for (int step = 0; step < 30; step++)
        {
            int count = panel.Children!.Count;
            GraphicalUiElement? row = count == 0 ? null : panel.Children[random.Next(count)];
            GraphicalUiElement? child = row?.Children!.Count > 0 ? row.Children[random.Next(row.Children.Count)] : null;
            bool suspends = random.Next(4) == 0;
            int edit = random.Next(20);
            log.Append("step ").Append(step).Append(" edit ").Append(edit).Append(suspends ? " suspended" : "")
                .Append(" on ").Append(row?.Name).AppendLine();
            if (suspends)
            {
                GraphicalUiElement.IsAllLayoutSuspended = true;
            }
            switch (edit)
            {
                case 0: if (row != null) { row.Height = random.Next(5, 40); } break;
                case 1: if (row != null) { row.Visible = !row.Visible; } break;
                case 2: if (row != null) { row.X = random.Next(20); } break;
                case 3: if (row != null) { row.Y = random.Next(8); } break;
                case 4: if (child != null) { child.Height = random.Next(5, 60); } break;
                case 5: if (child != null) { child.Visible = !child.Visible; } break;
                case 6: panel.StackSpacing = random.Next(6); break;
                case 7: outer.Width = random.Next(100, 300); break;
                case 8: if (child is TextRuntime text) { text.Text = new string('y', random.Next(30)); } break;
                case 9: if (row != null) { row.IgnoredByParentLayout = !row.IgnoredByParentLayout; } break;
                case 10: outer.Visible = !outer.Visible; break;
                case 11: if (row != null) { row.YUnits = Pick(GeneralUnitType.PixelsFromSmall, GeneralUnitType.PixelsFromMiddle); } break;
                case 12: if (count > 2) { if (isPlainStack) { panel.Children.RemoveAt(random.Next(count)); } else { control.Items.RemoveAt(random.Next(count)); } } break;
                case 13: if (row != null) { row.SuspendLayout(); row.Height = random.Next(5, 40); AddRow(); row.ResumeLayout(); } break;
                case 14: if (isPlainStack) { outer.Rotation = random.Next(2) * 30; } break;
                case 15: if (row != null) { row.HeightUnits = Pick(DimensionUnitType.Absolute, DimensionUnitType.PercentageOfParent, DimensionUnitType.Ratio); } break;
                case 16: if (isPlainStack) { panel.WrapsChildren = !panel.WrapsChildren; } break;
                case 17: GraphicalUiElement.GlobalFontScale = Pick(1f, 1.5f); break;
                case 18: outer.FlipHorizontal = !outer.FlipHorizontal; break;
                case 19: if (isPlainStack) { panel.Children.Clear(); } else { control.Items.Clear(); } break;
            }
            GraphicalUiElement.IsAllLayoutSuspended = false;

            AddRow();
            AddRow();
            log.AppendLine();
            Describe(outer, log);
        }
        return log.ToString();
    }

    private static ContainerRuntime CreateStack(GraphicalUiElement replaced)
    {
        ContainerRuntime outer = new() { Width = 200, Height = 200 };
        Gum.GumService.Default.Root.Children!.Remove(replaced);
        Gum.GumService.Default.Root.Children.Add(outer);
        ContainerRuntime stack = new() { ChildrenLayout = ChildrenLayout.TopToBottomStack, Width = 0, Height = 0 };
        stack.WidthUnits = DimensionUnitType.RelativeToParent;
        stack.HeightUnits = DimensionUnitType.RelativeToChildren;
        outer.Children!.Add(stack);
        return stack;
    }

    private static void Describe(GraphicalUiElement element, StringBuilder log)
    {
        if (!element.Visible)
        {
            return;
        }
        log.Append(element.Name).Append(string.Create(CultureInfo.InvariantCulture,
            $" {element.AbsoluteLeft} {element.AbsoluteTop} {element.AbsoluteWidth} {element.AbsoluteHeight}")).AppendLine();
        for (int i = 0; i < element.Children!.Count; i++)
        {
            Describe(element.Children[i], log);
        }
    }
}
