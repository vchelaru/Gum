using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Wireframe;
using Shouldly;
using System;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// Pins what each way of suspending layout costs when it ends, as the layout docs describe (#8674):
/// ResumeLayout lays out only what changed, while UpdateLayout after IsAllLayoutSuspended lays out
/// the whole subtree. Also pins that text wraps on a text change even while layout is suspended.
/// </summary>
public class LayoutSuspensionCostTests : BaseTestClass
{
    private static ContainerRuntime MakeGrid(int columns, int rowsPerColumn)
    {
        ContainerRuntime root = new();
        root.WidthUnits = DimensionUnitType.Absolute;
        root.Width = 800;
        root.HeightUnits = DimensionUnitType.Absolute;
        root.Height = 600;

        for (int c = 0; c < columns; c++)
        {
            ContainerRuntime column = new();
            column.WidthUnits = DimensionUnitType.Absolute;
            column.Width = 50;
            column.HeightUnits = DimensionUnitType.Absolute;
            column.Height = 500;
            root.Children.Add(column);

            for (int r = 0; r < rowsPerColumn; r++)
            {
                ContainerRuntime row = new();
                row.WidthUnits = DimensionUnitType.Absolute;
                row.Width = 40;
                row.HeightUnits = DimensionUnitType.Absolute;
                row.Height = 20;
                column.Children.Add(row);
            }
        }

        root.UpdateLayout();
        return root;
    }

    private static int Count(Action action)
    {
        int before = GraphicalUiElement.UpdateLayoutCallCount;
        action();
        return GraphicalUiElement.UpdateLayoutCallCount - before;
    }

    [Fact]
    public void ResumeLayout_ShouldLayOutNothing_WhenNothingChanged()
    {
        ContainerRuntime root = MakeGrid(columns: 10, rowsPerColumn: 10);

        int calls = Count(() =>
        {
            root.SuspendLayout(recursive: true);
            root.ResumeLayout(recursive: true);
        });

        calls.ShouldBe(0);
    }

    [Fact]
    public void ResumeLayout_ShouldLayOutOnlyChangedElements()
    {
        ContainerRuntime root = MakeGrid(columns: 10, rowsPerColumn: 10);
        GraphicalUiElement changedRow = root.Children[3].Children[4];

        int calls = Count(() =>
        {
            root.SuspendLayout(recursive: true);
            changedRow.Width = 30;
            root.ResumeLayout(recursive: true);
        });

        // 111 elements in the tree; only the changed row lays out.
        calls.ShouldBe(1);
        changedRow.AbsoluteWidth.ShouldBe(30);
    }

    [Fact]
    public void UpdateLayout_AfterIsAllLayoutSuspended_ShouldLayOutWholeTree()
    {
        ContainerRuntime root = MakeGrid(columns: 10, rowsPerColumn: 10);
        GraphicalUiElement changedRow = root.Children[3].Children[4];

        int calls;
        try
        {
            GraphicalUiElement.IsAllLayoutSuspended = true;
            changedRow.Width = 30;
        }
        finally
        {
            GraphicalUiElement.IsAllLayoutSuspended = false;
        }
        calls = Count(() => root.UpdateLayout());

        // 1 root + 10 columns + 100 rows, laid out although only one row changed.
        calls.ShouldBeGreaterThanOrEqualTo(111);
        changedRow.AbsoluteWidth.ShouldBe(30);
    }

    [Fact]
    public void TextChange_ShouldWrapImmediately_WhileLayoutIsSuspended()
    {
        ContainerRuntime parent = new();
        parent.Width = 300;
        parent.WidthUnits = DimensionUnitType.Absolute;
        TextRuntime text = new();
        text.WidthUnits = DimensionUnitType.Absolute;
        text.Width = 60;
        parent.Children.Add(text);
        parent.UpdateLayout();
        RenderingLibrary.Graphics.Text core = (RenderingLibrary.Graphics.Text)text.RenderableComponent!;

        parent.SuspendLayout(recursive: true);
        text.Text = "one two three four five six seven";

        // The new text is wrapped to the width from the last layout, before any resume.
        core.WrappedText.Count.ShouldBeGreaterThan(1);
        int linesWhileSuspended = core.WrappedText.Count;

        text.Width = 600;
        // A width change is layout, so the text keeps its old wrap until the resume.
        core.WrappedText.Count.ShouldBe(linesWhileSuspended);

        parent.ResumeLayout(recursive: true);
        core.WrappedText.Count.ShouldBe(1);
    }
}
