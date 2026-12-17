using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using AvaloniaDataUi.Controls;
using Shouldly;

namespace Gum.Avalonia.Tests.DataUi;

/// <summary>A multi-line editor grows with its text up to <see cref="MultiLineTextBoxDisplay.MaxVisibleLines"/> lines, then scrolls.</summary>
public class MultiLineTextBoxSizingTests
{
    private static (double Height, bool Scrolls) Measure(MultiLineTextBoxDisplay display, int lineCount)
    {
        display.EditorTextBox.Text = string.Join("\n", Enumerable.Range(1, lineCount).Select(i => $"using My.Namespace{i};"));
        Window window = new Window { Content = display, Width = 400, Height = 1200 };
        window.Show();
        window.UpdateLayout();
        ScrollViewer scroller = display.EditorTextBox.GetVisualDescendants().OfType<ScrollViewer>().First();
        (double, bool) result = (display.EditorTextBox.Bounds.Height, scroller.Extent.Height > scroller.Viewport.Height + 0.5);
        window.Content = null;
        window.Close();
        return result;
    }

    [AvaloniaFact]
    public void MultiLine_GrowsWithItsLines_AndScrollsOnlyPastTheMaximum()
    {
        EditorFixture fixture = new EditorFixture();
        MultiLineTextBoxDisplay display = new MultiLineTextBoxDisplay { InstanceMember = fixture.Member(nameof(EditorFixture.Text)) };

        (double oneLine, bool oneLineScrolls) = Measure(display, 1);
        (double sixLines, bool sixLinesScrolls) = Measure(display, 6);
        (double atMax, bool atMaxScrolls) = Measure(display, MultiLineTextBoxDisplay.MaxVisibleLines);
        (double pastMax, bool pastMaxScrolls) = Measure(display, 40);

        // The minimum stays at the old fixed height.
        oneLine.ShouldBe(65, 5);
        oneLineScrolls.ShouldBeFalse();
        sixLinesScrolls.ShouldBeFalse();
        sixLines.ShouldBeGreaterThan(oneLine);
        atMaxScrolls.ShouldBeFalse();
        atMax.ShouldBeGreaterThan(sixLines);
        pastMax.ShouldBe(atMax, 0.5);
        pastMaxScrolls.ShouldBeTrue();
    }

    [AvaloniaFact]
    public void StringList_GrowsPastItsMinimum_WithoutScrolling()
    {
        EditorFixture fixture = new EditorFixture();
        StringListTextBoxDisplay display = new StringListTextBoxDisplay { InstanceMember = fixture.Member(nameof(EditorFixture.Lines)) };

        (double oneLine, _) = Measure(display, 1);
        (double twelveLines, bool twelveLinesScrolls) = Measure(display, 12);

        oneLine.ShouldBe(150, 5);
        twelveLinesScrolls.ShouldBeFalse();
        twelveLines.ShouldBeGreaterThan(oneLine);
    }
}
