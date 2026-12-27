using Gum.Forms.Controls;
using Gum.Forms.Data;
using Gum.Input;
using Gum.Localization;
using Gum.Mvvm;
using Gum.Wireframe;
using Gum.Forms.DefaultVisuals.V3;
using Gum.GueDeriving;
using Moq;
using RenderingLibrary.Graphics;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using TextCopy;
using Xunit;

namespace MonoGameGum.Tests.Forms;

public class TextBoxTests : BaseTestClass
{

    [Fact]
    public void AcceptsReturn_ShouldAddMultipleLines_OnEnterPress()
    {
        TextBox textBox = new();
        textBox.TextWrapping = Gum.Forms.TextWrapping.Wrap;
        textBox.AcceptsReturn = true;

        textBox.HandleCharEntered('1');
        textBox.HandleCharEntered('\n');
        textBox.HandleCharEntered('2');
        textBox.HandleCharEntered('\n');
        textBox.HandleCharEntered('3');


        var textInstance =
            textBox.Visual.Find<TextRuntime>("TextInstance")!;

        var innerTextObject = (RenderingLibrary.Graphics.Text)textInstance.RenderableComponent;

        innerTextObject.WrappedText.Count.ShouldBe(3);
        innerTextObject.WrappedText[0].Trim().ShouldBe("1");
        innerTextObject.WrappedText[1].Trim().ShouldBe("2");
        innerTextObject.WrappedText[2].Trim().ShouldBe("3");
    }

    [Fact]
    public void Backspace_ShouldNotLeaveBlankSpaceBelowText_Multiline()
    {
        TextBox textBox = new();
        textBox.AcceptsReturn = true;
        textBox.TextWrapping = Gum.Forms.TextWrapping.Wrap;
        textBox.Height = 60;
        textBox.IsFocused = true;

        TextBoxBaseVisual visual = (TextBoxBaseVisual)textBox.Visual;

        for (int i = 0; i < 10; i++)
        {
            textBox.HandleCharEntered('\n');
        }
        visual.TextInstance.Y.ShouldBeLessThan(0f, "sanity: typing should have scrolled the text up");

        for (int i = 0; i < 10; i++)
        {
            textBox.HandleBackspace();
        }

        visual.TextInstance.Y.ShouldBe(0f,
            "because once content shrinks back to a single line, no vertical scroll is needed and there should be no blank band above the text");
    }

    [Fact]
    public void CaretAboveVisibleArea_ShouldShiftTextDown_Multiline()
    {
        TextBox textBox = new();
        textBox.AcceptsReturn = true;
        textBox.TextWrapping = Gum.Forms.TextWrapping.Wrap;
        textBox.Height = 60;
        textBox.IsFocused = true;

        TextBoxBaseVisual visual = (TextBoxBaseVisual)textBox.Visual;

        for (int i = 0; i < 10; i++)
        {
            textBox.HandleCharEntered('\n');
        }

        float scrolledY = visual.TextInstance.Y;
        scrolledY.ShouldBeLessThan(0f, "because adding many lines should have scrolled the text up");

        textBox.CaretIndex = 0;

        visual.TextInstance.Y.ShouldBeGreaterThan(scrolledY,
            "because the caret moved back to line 0 and the text needs to shift down to keep it in view");
    }

    [Fact]
    public void CaretBelowVisibleArea_ShouldShiftTextUp_Multiline()
    {
        TextBox textBox = new();
        textBox.AcceptsReturn = true;
        textBox.TextWrapping = Gum.Forms.TextWrapping.Wrap;
        textBox.Height = 60;
        textBox.IsFocused = true;

        TextBoxBaseVisual visual = (TextBoxBaseVisual)textBox.Visual;
        float originalTextY = visual.TextInstance.Y;

        for (int i = 0; i < 10; i++)
        {
            textBox.HandleCharEntered('\n');
        }

        visual.TextInstance.Y.ShouldBeLessThan(originalTextY,
            "because the caret moved past the bottom of the visible area and the text should scroll up");

        // Caret should be roughly at the bottom of the visual after typing past
        // the bottom. Tolerance matches the convention used by the existing X-axis
        // scroll tests (font/layout geometry has small implementation-dependent
        // variance).
        float caretAbsoluteCenter = visual.CaretInstance.AbsoluteTop + visual.CaretInstance.AbsoluteHeight / 2f;
        float visualBottom = visual.AbsoluteTop + visual.AbsoluteHeight;
        caretAbsoluteCenter.ShouldBeLessThanOrEqualTo(visualBottom,
            "because the caret center should remain inside the visible area after vertical scrolling");
    }

    [Fact]
    public void CaretIndex_ShouldAdjustCaretPosition()
    {
        TextBox textBox = new();
        textBox.Text = "Hello";

        GraphicalUiElement caret = 
            textBox.Visual.FindByName("CaretInstance")!;

        textBox.CaretIndex = 0;
        float absolutePosition = caret.AbsoluteLeft;

        textBox.CaretIndex = 2;
        caret.AbsoluteLeft.ShouldBeGreaterThan(absolutePosition);
        float positionAt2 = caret.AbsoluteLeft;

        textBox.CaretIndex = 4;
        caret.AbsoluteLeft.ShouldBeGreaterThan(positionAt2);

        textBox.CaretIndex = 5;
        float positionAt5 = caret.AbsoluteLeft;
        textBox.CaretIndex = 6;
        caret.AbsoluteLeft.ShouldBe(positionAt5);
    }

    [Fact]
    public void CaretIndex_ShouldAdjustCaretPosition_Multiline()
    {
        TextBox textBox = new();
        textBox.TextWrapping = Gum.Forms.TextWrapping.Wrap;
        textBox.AcceptsReturn = true;
        // Tall enough to fit all 4 lines without triggering the vertical scroll
        // logic; this test only cares that caret Y moves with the line index.
        textBox.Height = 200;

        textBox.HandleCharEntered('\n');
        textBox.HandleCharEntered('\n');
        textBox.HandleCharEntered('\n');

        // give it focus so that the caret is visible:
        textBox.IsFocused = true;

        GraphicalUiElement caret =
            textBox.Visual.FindByName("CaretInstance")!;

        textBox.CaretIndex = 0;
        float absolutePosition = caret.AbsoluteTop;

        textBox.CaretIndex = 1;
        caret.AbsoluteTop.ShouldBeGreaterThan(absolutePosition);
        float positionAt1 = caret.AbsoluteTop;

        textBox.CaretIndex = 2;
        caret.AbsoluteTop.ShouldBeGreaterThan(positionAt1);
        float positionAt2 = caret.AbsoluteTop;

        textBox.CaretIndex = 3;
        caret.AbsoluteTop.ShouldBeGreaterThan(positionAt2);
        float positionAt3 = caret.AbsoluteTop;

        textBox.CaretIndex = 4;
        caret.AbsoluteTop.ShouldBe(positionAt3); // Should not move past the last line
    }

    [Fact]
    public void CaretMovingWithinVisibleArea_ShouldNotShiftText_Multiline()
    {
        TextBox textBox = new();
        textBox.AcceptsReturn = true;
        textBox.TextWrapping = Gum.Forms.TextWrapping.Wrap;
        textBox.Height = 200;
        textBox.IsFocused = true;

        TextBoxBaseVisual visual = (TextBoxBaseVisual)textBox.Visual;
        float originalTextY = visual.TextInstance.Y;

        textBox.HandleCharEntered('a');
        textBox.HandleCharEntered('\n');
        textBox.HandleCharEntered('b');

        textBox.CaretIndex = 0;

        visual.TextInstance.Y.ShouldBe(originalTextY,
            "because both lines fit within the visible area; no scrolling should occur");
    }

    [Fact]
    public void LineHeightMultiplier_ShouldScaleCaretLineSpacing_Multiline()
    {
        // Issue #2712: LineHeightMultiplier was being ignored by the caret/selection
        // line-position math in TextBoxBase, so the caret sat at the wrong Y for any
        // line beyond line 0 whenever the multiplier was not 1. Multiplier is set
        // BEFORE the caret is positioned to isolate the math from any reactivity.

        static float CaretTopForLine(float multiplier, int caretIndex)
        {
            TextBox tb = new();
            tb.TextWrapping = Gum.Forms.TextWrapping.Wrap;
            tb.AcceptsReturn = true;
            tb.Height = 400;
            tb.IsFocused = true;

            TextBoxBaseVisual visual = (TextBoxBaseVisual)tb.Visual;
            visual.TextInstance.LineHeightMultiplier = multiplier;

            tb.HandleCharEntered('\n');
            tb.HandleCharEntered('\n');
            tb.HandleCharEntered('\n');
            tb.CaretIndex = caretIndex;

            return visual.CaretInstance.AbsoluteTop;
        }

        // Gap between line 0 and line 2 at 1x and at 2x. With a 2x multiplier the
        // gap should be roughly 2x as large; we assert at least 1.5x to allow for
        // half-line center/edge adjustments without being brittle to font metrics.
        float gap1x = CaretTopForLine(1.0f, 2) - CaretTopForLine(1.0f, 0);
        float gap2x = CaretTopForLine(2.0f, 2) - CaretTopForLine(2.0f, 0);

        gap1x.ShouldBeGreaterThan(0f, "sanity: line 2's caret should be below line 0's");
        gap2x.ShouldBeGreaterThan(gap1x * 1.5f,
            "because doubling the line height multiplier should roughly double the " +
            "line-to-line gap; if the gap is unchanged the multiplier is being ignored " +
            "by the caret-position math (regression of #2712)");
    }

    [Fact]
    public void LineHeightMultiplier_ShouldNotShiftCaretOnLine0()
    {
        // Issue #2687 (follow-up): even after the gap between lines was fixed to
        // honor LineHeightMultiplier, every line — including line 0 — was offset
        // by a constant (multiplier - 1) * lineHeight / 2 because the per-line
        // half-step used the *effective* line height instead of the raw line
        // height. Line 0's glyph row is drawn at the same Y regardless of the
        // multiplier (the multiplier only adds spacing *between* lines), so the
        // caret on line 0 must not move when the multiplier changes.

        static float CaretTopOnLine0(float multiplier)
        {
            TextBox tb = new();
            tb.TextWrapping = Gum.Forms.TextWrapping.Wrap;
            tb.AcceptsReturn = true;
            tb.Height = 400;
            tb.IsFocused = true;

            TextBoxBaseVisual visual = (TextBoxBaseVisual)tb.Visual;
            visual.TextInstance.LineHeightMultiplier = multiplier;

            tb.HandleCharEntered('a');
            tb.CaretIndex = 1;

            return visual.CaretInstance.AbsoluteTop;
        }

        float caret1x = CaretTopOnLine0(1.0f);
        float caret2x = CaretTopOnLine0(2.0f);

        caret2x.ShouldBe(caret1x, tolerance: 0.5f,
            "because line 0 is drawn at the same Y regardless of LineHeightMultiplier; " +
            "the multiplier only inflates the gap *between* lines, not the position of line 0 itself");
    }

    [Fact]
    public void FontScale_ShouldScaleClickHitTestX()
    {
        // Issue #2687: clicking on scaled text put the caret at the wrong
        // character because GetCaretIndexAtPosition uses GetIndex, whose
        // hot path (under XNALIKE — i.e. MonoGame/KNI/FNA) measured each
        // character with the raw BitmapFont XAdvance and ignored FontScale.
        // A click at the X corresponding to character N at FontScale=2
        // therefore mapped to character ~2N.
        //
        // Drive GetCaretIndexAtPosition directly: typing alone exercises
        // the X-placement path, not the hit-test path, so a typing-only
        // test would not catch this branch.

        static int IndexAtClickX(float fontScale, float screenXOffsetFromTextLeft)
        {
            TextBox tb = new();
            tb.IsFocused = true;

            TextBoxBaseVisual visual = (TextBoxBaseVisual)tb.Visual;
            visual.TextInstance.FontScale = fontScale;

            tb.HandleCharEntered('a');
            tb.HandleCharEntered('a');
            tb.HandleCharEntered('a');
            tb.HandleCharEntered('a');

            float textLeft = visual.TextInstance.AbsoluteLeft;
            float textTop = visual.TextInstance.AbsoluteTop + 2f;
            return tb.GetCaretIndexAtPosition(textLeft + screenXOffsetFromTextLeft, textTop);
        }

        // X at character boundary 2 with FontScale=1 — sanity baseline.
        // Walk a fraction-of-the-string width that's clearly past the
        // midpoint of the 2nd character and clearly short of the 4th.
        // At FontScale=2 the same click X (in screen pixels) should land
        // on roughly half as many characters.
        int idx1xClickPastChar2 = IndexAtClickX(1.0f, 28f);
        int idx2xClickPastChar2 = IndexAtClickX(2.0f, 28f);

        idx1xClickPastChar2.ShouldBeGreaterThanOrEqualTo(2,
            "sanity: at FontScale=1, clicking ~28px into a row of 4 'a's should land on or past the 2nd character boundary");
        idx2xClickPastChar2.ShouldBeLessThan(idx1xClickPastChar2,
            "because at FontScale=2 each glyph is twice as wide, so the same screen-pixel X should " +
            "correspond to fewer characters; if the click lands on the same index the hit-test is " +
            "ignoring FontScale (issue #2687)");
    }

    [Fact]
    public void FontScale_ShouldScaleCaretXOnFirstLine()
    {
        // Issue #2687: FontScale was ignored in the caret X math. The caret X
        // comes from Text.MeasureString, which explicitly returns the raw
        // (unscaled) glyph width — so the caret sat at the unscaled offset
        // while the rendered glyphs were FontScale-wider. The caret's X
        // advance (caret-at-end minus caret-at-start) for the same characters
        // should roughly double when FontScale doubles.

        static float CaretXAdvance(float fontScale)
        {
            TextBox tb = new();
            tb.IsFocused = true;

            TextBoxBaseVisual visual = (TextBoxBaseVisual)tb.Visual;
            visual.TextInstance.FontScale = fontScale;

            float start = visual.CaretInstance.AbsoluteLeft;
            tb.HandleCharEntered('a');
            tb.HandleCharEntered('a');
            tb.HandleCharEntered('a');
            float end = visual.CaretInstance.AbsoluteLeft;

            return end - start;
        }

        float advance1x = CaretXAdvance(1.0f);
        float advance2x = CaretXAdvance(2.0f);

        advance1x.ShouldBeGreaterThan(0f, "sanity: caret should advance after typing characters");
        advance2x.ShouldBeGreaterThan(advance1x * 1.5f,
            "because doubling FontScale should roughly double the caret X advance " +
            "(rendered glyphs are 2× wider); if the advance is unchanged the caret X " +
            "math is using unscaled MeasureString (issue #2687)");
    }

    [Fact]
    public void FontScale_ShouldScaleCaretLineSpacing_Multiline()
    {
        // Issue #2687: when FontScale on the inner TextInstance is set to a
        // value other than 1.0, the rendered text scales but the caret's
        // line-to-line spacing in TextBoxBase ignored FontScale and used only
        // the raw (unscaled) font line height. As a result, the caret drifted
        // out of sync with the glyphs on any line past line 0.

        static float CaretTopForLine(float fontScale, int caretIndex)
        {
            TextBox tb = new();
            tb.TextWrapping = Gum.Forms.TextWrapping.Wrap;
            tb.AcceptsReturn = true;
            tb.Height = 400;
            tb.IsFocused = true;

            TextBoxBaseVisual visual = (TextBoxBaseVisual)tb.Visual;
            visual.TextInstance.FontScale = fontScale;

            tb.HandleCharEntered('\n');
            tb.HandleCharEntered('\n');
            tb.HandleCharEntered('\n');
            tb.CaretIndex = caretIndex;

            return visual.CaretInstance.AbsoluteTop;
        }

        float gap1x = CaretTopForLine(1.0f, 2) - CaretTopForLine(1.0f, 0);
        float gap2x = CaretTopForLine(2.0f, 2) - CaretTopForLine(2.0f, 0);

        gap1x.ShouldBeGreaterThan(0f, "sanity: line 2's caret should be below line 0's");
        gap2x.ShouldBeGreaterThan(gap1x * 1.5f,
            "because doubling the font scale should roughly double the line-to-line " +
            "gap; if the gap is unchanged the caret-position math is ignoring FontScale (issue #2687)");
    }

    [Fact]
    public void Width_ShouldNotShiftTextX_AfterTransientNegativeWidth()
    {
        // Repro for issue #2680: when a TextBox's absolute width transitions
        // from a transient bad value (e.g. -346, which arises during init when
        // Width and WidthUnits are applied in sequence and the relative-to-parent
        // math hasn't settled) to a valid positive value, the text instance's
        // X-offset should reset to 0. Previously KeepCaretEdgeInsideParent was
        // asymmetric: it shifted the text right when the caret fell to the left
        // of the (then-tiny) parent, and never snapped back once the parent's
        // width became reasonable, leaving a permanent ~5px gap on the left.
        TextBox textBox = new();
        TextBoxBaseVisual visual = (TextBoxBaseVisual)textBox.Visual;
        float restingTextX = visual.TextInstance.X;

        textBox.Visual.Width = -346;
        textBox.Visual.Width = 294;

        visual.TextInstance.X.ShouldBe(restingTextX,
            "because once the parent has a valid width and the caret is comfortably inside it, the text X should match its at-rest value; transient bad widths must not leave a sticky horizontal offset");
    }

    [Fact]
    public void IdenticallyConfiguredTextBoxes_ShouldHaveMatchingTextAndCaretX()
    {
        // Smoke test for the symptom reported in issue #2680 (Raylib runtime
        // screenshot showed caret columns drifting between visually-identical
        // TextBoxes). The root cause was layout-order-dependent shifts in
        // KeepCaretEdgeInsideParent; this test guards against any future cause
        // by asserting that two TextBoxes set up the same way end up at the
        // same horizontal text/caret position.
        TextBox first = new();
        first.Visual.Width = -346;
        first.Visual.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;

        TextBox second = new();
        second.Visual.Width = -346;
        second.Visual.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;

        TextBoxBaseVisual firstVisual = (TextBoxBaseVisual)first.Visual;
        TextBoxBaseVisual secondVisual = (TextBoxBaseVisual)second.Visual;

        secondVisual.TextInstance.X.ShouldBe(firstVisual.TextInstance.X,
            "because identically-configured TextBoxes must not drift apart in their text X — that's the visible symptom reported in #2680");
        secondVisual.CaretInstance.X.ShouldBe(firstVisual.CaretInstance.X,
            "because identically-configured TextBoxes must not drift apart in their caret X");
    }

    [Fact]
    public void DeleteSelection_ShouldNotThrow_WhenTextIsNull()
    {
        TextBox textBox = new();
        textBox.Text = null;

        Should.NotThrow(() => textBox.DeleteSelection());
    }

    [Fact]
    public void DeletingScrolledText_ShouldSnapTextXBackToResting()
    {
        // Issue #2683: KeepCaretEdgeInsideParent only shifts to bring the caret
        // into view; it never undoes a prior shift once the caret is comfortably
        // inside the band. So after typing past the right edge (which scrolls
        // textComponent.X negative) and then deleting the text, textComponent.X
        // is left holding a stale offset and the leading characters sit off to
        // the left of the visible area. Assert that the text X snaps back to its
        // resting value when the content shrinks back to fit.
        TextBox textBox = new();
        textBox.IsFocused = true;

        TextBoxBaseVisual visual = (TextBoxBaseVisual)textBox.Visual;
        float restingTextX = visual.TextInstance.X;

        // Type enough characters to overflow the default width and force a scroll.
        for (int i = 0; i < 60; i++)
        {
            textBox.HandleCharEntered('a');
        }
        visual.TextInstance.X.ShouldBeLessThan(restingTextX,
            "sanity: typing past the right edge should have scrolled the text left");

        // Delete everything.
        for (int i = 0; i < 60; i++)
        {
            textBox.HandleBackspace();
        }

        visual.TextInstance.X.ShouldBe(restingTextX,
            "because once the content fits again with the caret at index 0, the text X should return to its at-rest value rather than hold the scroll-left offset from earlier");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DeletingScrolledText_ShouldShowAllText_WhenRemainingTextFits(bool acceptsReturn)
    {
        TextBox textBox = new() { AcceptsReturn = acceptsReturn };
        textBox.IsFocused = true;
        TextBoxBaseVisual visual = (TextBoxBaseVisual)textBox.Visual;
        float restingTextX = visual.TextInstance.X;
        for (int i = 0; i < 60; i++)
        {
            textBox.HandleCharEntered('a');
        }
        visual.TextInstance.X.ShouldBeLessThan(restingTextX, "sanity: the text has to be scrolled first");

        for (int i = 0; i < 57; i++)
        {
            textBox.HandleBackspace();
        }

        textBox.Text.ShouldBe("aaa");
        visual.TextInstance.X.ShouldBe(restingTextX, "because the three letters left fit in the box");
    }

    [Theory]
    [InlineData("")]
    [InlineData("Hi")]
    public void TouchDrag_ShouldNotScrollText_WhenTextFits(string text)
    {
        TextBox textBox = new() { Text = text };
        TextBoxBaseVisual visual = (TextBoxBaseVisual)textBox.Visual;
        float restingTextX = visual.TextInstance.X;

        DragWithTouch(textBox, xChange: -20);

        visual.TextInstance.X.ShouldBe(restingTextX);
    }

    [Fact]
    public void TouchDrag_ShouldStopAtEndOfText_WhenTextOverflows()
    {
        TextBox textBox = new() { Text = new string('a', 60) };
        TextBoxBaseVisual visual = (TextBoxBaseVisual)textBox.Visual;
        float restingTextX = visual.TextInstance.X;
        GraphicalUiElement container = (GraphicalUiElement)visual.TextInstance.Parent!;

        DragWithTouch(textBox, xChange: -10000);

        float gapAfterText = container.AbsoluteRight - visual.TextInstance.AbsoluteRight;
        gapAfterText.ShouldBeInRange(0, 10, "because the drag stops once the end of the text shows");

        DragWithTouch(textBox, xChange: 10000);
        visual.TextInstance.X.ShouldBe(restingTextX);
    }

    private static void DragWithTouch(TextBox textBox, int xChange)
    {
        Mock<ICursor> cursor = new();
        cursor.Setup(c => c.LastInputDevice).Returns(InputDevice.TouchScreen);
        cursor.Setup(c => c.WindowPushed).Returns(textBox.Visual);
        cursor.Setup(c => c.PrimaryDown).Returns(true);
        cursor.Setup(c => c.XChange).Returns(xChange);
        ICursor? original = FrameworkElement.MainCursor;
        FrameworkElement.MainCursor = cursor.Object;
        try
        {
            textBox.Visual.TryCallDragging();
        }
        finally
        {
            FrameworkElement.MainCursor = original;
        }
    }

    [Fact]
    public void Height_ShouldNotShiftTextY_AfterTransientNegativeHeight_Multiline()
    {
        // Y-axis analog of Width_ShouldNotShiftTextX_AfterTransientNegativeWidth (#2680).
        // The vertical branch of KeepCaretEdgeInsideParent received the same
        // invalid-geometry guard but is otherwise untested. Pin the behavior so
        // a future refactor of either branch can't silently regress only one axis.
        TextBox textBox = new();
        textBox.AcceptsReturn = true;
        textBox.TextWrapping = Gum.Forms.TextWrapping.Wrap;

        TextBoxBaseVisual visual = (TextBoxBaseVisual)textBox.Visual;
        float restingTextY = visual.TextInstance.Y;

        textBox.Visual.Height = -200;
        textBox.Visual.Height = 200;

        visual.TextInstance.Y.ShouldBe(restingTextY,
            "because once the parent has a valid height and the caret is comfortably inside it, the text Y should match its at-rest value; transient bad heights must not leave a sticky vertical offset");
    }

    [Fact]
    public void Children_Containers_ShouldNotHaveEvents()
    {
        TextBox textBox = new();
        InteractiveGue visual = textBox.Visual;

        List<ContainerRuntime> children = visual.Descendants().OfType<ContainerRuntime>().ToList();

        foreach (var child in children)
        {
            child.HasEvents.ShouldBeFalse(
                $"Because child {child.Name} with parent {child.Parent?.Name} should not be clickable, but it is so it eats events");
        }
    }

    [Fact]
    public void Click_ShouldSetIsFocused()
    {
        TextBox textBox = new();
        textBox.Visual.CallClick();
        textBox.IsFocused.ShouldBeTrue();
    }

    [Fact]
    public void HandleBackspace_ShouldNotLocalizeText_WhenDeletingCharacter()
    {
        // Guards the SetTextNoTranslate -> SetTextFromUi rerouting (#3084): user edits
        // must still bypass localization. Without it, a registered LocalizationService
        // would translate the post-edit string and replace the user's text.
        var mockLocalization = new Mock<ILocalizationService>();
        mockLocalization.Setup(x => x.Translate(It.IsAny<string>())).Returns("TRANSLATED");
        CustomSetPropertyOnRenderable.LocalizationService = mockLocalization.Object;

        try
        {
            TextBox textBox = new();
            textBox.HandleCharEntered('a');
            textBox.HandleCharEntered('b');

            textBox.HandleBackspace();

            textBox.Text.ShouldBe("a");
        }
        finally
        {
            CustomSetPropertyOnRenderable.LocalizationService = null;
        }
    }

    [Fact]
    public void HandleCharEntered_ShouldAddCharacter_WhenNonEnterKeyTyped()
    {
        TextBox textBox = new();

        textBox.HandleCharEntered('a');

        textBox.Text.ShouldBe("a");
    }

    [Fact]
    public void HandleCharEntered_ShouldHidePlaceholder_WhenTypingIntoEmptyTextBox()
    {
        TextBox textBox = new();
        textBox.Placeholder = "Enter text";

        TextBoxBaseVisual visual = (TextBoxBaseVisual)textBox.Visual;
        visual.PlaceholderTextInstance.Visible.ShouldBeTrue(
            "sanity: placeholder should show while the text box is empty");

        textBox.HandleCharEntered('a');

        visual.PlaceholderTextInstance.Visible.ShouldBeFalse(
            "typing routes through SetTextNoTranslate, which sets the TextNoTranslate " +
            "property -- HandleTextComponentPropertyChanged must also react to that, not just Text");
    }

    [Fact]
    public void HandleCharEntered_ShouldUpdateBindingSource_OnEnterNoAcceptsReturn()
    {
        TextBox textBox = new();
        TestViewModel vm = new ()
        {
            Text = null
        };
        textBox.BindingContext = vm;
        Binding binding = new (() => textBox.Text)
        {
            UpdateSourceTrigger = UpdateSourceTrigger.LostFocus
        };

        textBox.SetBinding(nameof(textBox.Text), binding);

        textBox.AcceptsReturn = false;
        textBox.Text = "Test text";
        textBox.HandleCharEntered('\n'); // Simulate Enter key press

        vm.Text.ShouldBe("Test text");
    }

    [Fact]
    public void HandleCharEntered_ShouldNotLocalizeText_WhenTypingCharacter()
    {
        var mockLocalization = new Mock<ILocalizationService>();
        mockLocalization.Setup(x => x.Translate(It.IsAny<string>())).Returns("TRANSLATED");
        CustomSetPropertyOnRenderable.LocalizationService = mockLocalization.Object;

        TextBox textBox = new();
        textBox.Text.ShouldBeNullOrEmpty();
        textBox.HandleCharEntered('a');

        textBox.Text.ShouldBe("a");
    }

    [Fact]
    public void HandleCharEntered_ShouldNotUpdateBindingSource_OnEnterAcceptsReturn()
    {

        TextBox textBox = new();
        TestViewModel vm = new ()
        {
            Text = null
        };
        textBox.BindingContext = vm;
        Binding binding = new (() => textBox.Text)
        {
            UpdateSourceTrigger = UpdateSourceTrigger.LostFocus
        };

        textBox.SetBinding(nameof(textBox.Text), binding);

        textBox.IsFocused = true;
        textBox.AcceptsReturn = true;
        textBox.Text = "Test text";
        textBox.CaretIndex = 0;
        textBox.HandleCharEntered('\n'); // Simulate Enter key press

        vm.Text.ShouldBe(null);

        textBox.IsFocused = false;

        vm.Text.ShouldBe("\nTest text");
    }

    [Fact]
    public void HandleCharEntered_ShouldAddMultipleLines_IfWrap()
    {
        TextBox textBox = new();
        textBox.TextWrapping = Gum.Forms.TextWrapping.Wrap;
        textBox.IsFocused = true;
        textBox.Width = 50;
        textBox.AcceptsReturn = true;

        for(int i = 0; i < 10; i++)
        {
            textBox.HandleCharEntered('a');
            textBox.HandleCharEntered(' ');
        }

        var textInstance = textBox.Visual.Find<TextRuntime>("TextInstance")!;
        var innerTextObject = (RenderingLibrary.Graphics.Text)textInstance.RenderableComponent;
        innerTextObject.WrappedText.Count.ShouldBeGreaterThan(1);
    }

    [Fact]
    public void HandleKeyDown_Paste_ShouldNotThrow_WhenTextIsNull()
    {
        // #4099: Text is string? and can legitimately be assigned null (e.g. to clear a box).
        // Pasting into it NREd because HandlePaste called this.Text.Insert without a null guard.
        Gum.Clipboard.ClipboardImplementation.PushStringToClipboard("pasted");

        TextBox textBox = new();
        textBox.IsFocused = true;
        textBox.Text = null;
        textBox.Text.ShouldBeNull();

        Should.NotThrow(() => textBox.HandleKeyDown(Gum.Forms.Input.Keys.V, false, false, isCtrlDown: true));

        textBox.Text.ShouldBe("pasted");
    }

    [Fact]
    public void HandleKeyDown_Paste_ShouldReplaceSlashRSlashN_WithSlashN()
    {
        Gum.Clipboard.ClipboardImplementation.PushStringToClipboard("Line1\r\nLine2");

        TextBox textBox = new();
        textBox.TextWrapping = Gum.Forms.TextWrapping.Wrap;
        textBox.IsFocused = true;
        textBox.HandleKeyDown(Gum.Forms.Input.Keys.V, false, false, isCtrlDown: true);
        textBox.Text.ShouldBe("Line1\nLine2", "because TextBox expects a single-character newline for proper caret positioning");
    }

    [Fact]
    public void HandleKeyDown_Paste_ShouldNotLocalizeText()
    {
        // Companion to HandleBackspace_ShouldNotLocalizeText (#3084): the paste path was
        // also rerouted from SetTextNoTranslate to SetTextFromUi and must keep bypassing
        // localization so pasted content is inserted verbatim.
        var mockLocalization = new Mock<ILocalizationService>();
        mockLocalization.Setup(x => x.Translate(It.IsAny<string>())).Returns("TRANSLATED");
        CustomSetPropertyOnRenderable.LocalizationService = mockLocalization.Object;

        try
        {
            Gum.Clipboard.ClipboardImplementation.PushStringToClipboard("pasted");
            TextBox textBox = new();
            textBox.IsFocused = true;

            textBox.HandleKeyDown(Gum.Forms.Input.Keys.V, false, false, isCtrlDown: true);

            textBox.Text.ShouldBe("pasted");
        }
        finally
        {
            CustomSetPropertyOnRenderable.LocalizationService = null;
        }
    }

    [Fact]
    public void IsFocused_ShouldRaiseLostFocus_IfIsFocusedSetToFalse()
    {
        TextBox textBox = new();
        bool lostFocusRaised = false;
        textBox.LostFocus += (s, e) => lostFocusRaised = true;
        textBox.IsFocused = true;
        textBox.IsFocused = false;
        lostFocusRaised.ShouldBeTrue();
    }

    [Fact]
    public void SingleLine_ShouldNotShiftTextVertically_OnTyping()
    {
        TextBox textBox = new();
        textBox.IsFocused = true;

        TextBoxBaseVisual visual = (TextBoxBaseVisual)textBox.Visual;
        float originalTextY = visual.TextInstance.Y;
        float originalCaretY = visual.CaretInstance.Y;

        for (int i = 0; i < 40; i++)
        {
            textBox.HandleCharEntered('a');
        }

        visual.TextInstance.Y.ShouldBe(originalTextY,
            "because single-line mode should never scroll text vertically");
        visual.CaretInstance.Y.ShouldBe(originalCaretY,
            "because single-line mode should never shift the caret vertically");
    }

    [Fact]
    public void SingleLine_ShouldNotShiftTextVertically_WhenCaretWouldBeOutOfBoundsY()
    {
        TextBox textBox = new();
        textBox.IsFocused = true;

        TextBoxBaseVisual visual = (TextBoxBaseVisual)textBox.Visual;

        // Force the text instance well outside the visible vertical range so the
        // caret would be visually clipped. Single-line mode must NOT react to this
        // by shifting Y; only the horizontal axis should be considered.
        visual.TextInstance.Y = 500f;
        float forcedTextY = visual.TextInstance.Y;

        for (int i = 0; i < 10; i++)
        {
            textBox.HandleCharEntered('a');
        }

        visual.TextInstance.Y.ShouldBe(forcedTextY,
            "because single-line mode must opt out of vertical scrolling entirely");

        textBox.CaretIndex = 0;
        visual.TextInstance.Y.ShouldBe(forcedTextY,
            "because moving the caret in single-line mode must never trigger a vertical shift");
    }

    [Fact]
    public void SelectionLength_ShouldShowSelectionOnEachLine_Multiline()
    {
        TextBox textBox = new();
        textBox.TextWrapping = Gum.Forms.TextWrapping.Wrap;
        textBox.AcceptsReturn = true;
        textBox.Text = "line1\nline2";

        textBox.SelectionStart = 0;
        textBox.SelectionLength = 8;

        NineSliceRuntime selection = textBox.Visual.Find<NineSliceRuntime>("SelectionInstance")!;
        int visibleSelectionCount = selection.Parent!.Children
            .Count(item => item.Name == "SelectionInstance" && item.Visible);
        visibleSelectionCount.ShouldBe(2);
    }

    [Fact]
    public void SelectionLength_ShouldParentEachLineSelectionToSelectionParent_Multiline()
    {
        TextBox textBox = new();
        textBox.TextWrapping = Gum.Forms.TextWrapping.Wrap;
        textBox.AcceptsReturn = true;
        textBox.Text = "line1\nline2\nline3";
        NineSliceRuntime selection = textBox.Visual.Find<NineSliceRuntime>("SelectionInstance")!;
        GraphicalUiElement selectionParent = selection.Parent!;

        textBox.SelectionStart = 0;
        textBox.SelectionLength = 14;
        textBox.SelectionLength = 0;
        textBox.SelectionLength = 14;

        List<GraphicalUiElement> selections = selectionParent.Children
            .Where(item => item.Name == "SelectionInstance")
            .ToList();
        selections.Count.ShouldBe(3, "because reselecting reuses the per-line clones instead of adding more");
        foreach (GraphicalUiElement lineSelection in selections)
        {
            lineSelection.Parent.ShouldBe(selectionParent);
            ((IRenderableIpso)lineSelection.RenderableComponent!).Parent
                .ShouldBe(((IRenderableIpso)selection.RenderableComponent!).Parent);
        }
        selections.Select(item => item.Y).Distinct().Count().ShouldBe(3,
            "because each line's selection sits on its own line");
    }

    [Fact]
    public void SelectionLength_ShouldNotThrow_WhenSelectionInstanceCannotBeCloned_Multiline()
    {
        TextBoxVisual visual = new(tryCreateFormsObject: false);
        GraphicalUiElement originalSelection = visual.SelectionInstance;
        GraphicalUiElement selectionParent = originalSelection.Parent!;
        selectionParent.Children.Remove(originalSelection);
        GraphicalUiElement uncloneableSelection = new(new RenderingLibrary.Math.Geometry.LineRectangle());
        uncloneableSelection.Name = "SelectionInstance";
        selectionParent.Children.Add(uncloneableSelection);
        TextBox textBox = new(visual);
        textBox.TextWrapping = Gum.Forms.TextWrapping.Wrap;
        textBox.AcceptsReturn = true;
        textBox.Text = "line1\nline2";

        textBox.SelectionStart = 0;
        textBox.SelectionLength = 8;

        uncloneableSelection.Visible.ShouldBeTrue();
    }

    [Fact]
    public void TextBox_ShouldThrowDescriptiveException_WhenVisualHasNoTextInstance()
    {
        InteractiveGue visual = new(new RenderingLibrary.Graphics.InvisibleRenderable());

        Exception exception = Should.Throw<Exception>(() => new TextBox(visual));

        exception.Message.ShouldContain("TextInstance");
    }

    [Fact]
    public void TextBox_ShouldHaveSelectionInstance()
    {
        var textBox = new TextBox();
        var selection = textBox.Visual.Find<NineSliceRuntime>("SelectionInstance")!;

        selection.Color = Microsoft.Xna.Framework.Color.Blue;

        selection.ShouldNotBeNull();
    }

    [Fact]
    public void TextBox_ShouldRestrictLinesWhenMaxLinesSetBefore()
    {
        var textBox = new TextBox();
        textBox.MaxNumberOfLines = 3;
        textBox.Text = "line1\nline2\nline3\nline4\nline5";
        
        var textInstance = textBox.Visual.Find<TextRuntime>("TextInstance")!;

        var innerTextObject = (RenderingLibrary.Graphics.Text)textInstance.RenderableComponent;

        innerTextObject.WrappedText.Count.ShouldBe(3);
        innerTextObject.WrappedText[0].ShouldBe("line1\n");
        innerTextObject.WrappedText[1].ShouldBe("line2\n");
        innerTextObject.WrappedText[2].ShouldBe("line3\n");
    }

    [Fact]
    public void TextBox_ShouldRestrictLinesWhenMaxLinesSetAfter()
    {
        var textBox = new TextBox();
        textBox.Text = "line1\nline2\nline3\nline4\nline5";
        textBox.MaxNumberOfLines = 3;

        var textInstance = textBox.Visual.Find<TextRuntime>("TextInstance")!;

        var innerTextObject = (RenderingLibrary.Graphics.Text)textInstance.RenderableComponent;

        innerTextObject.WrappedText.Count.ShouldBe(3);
        innerTextObject.WrappedText[0].ShouldBe("line1\n");
        innerTextObject.WrappedText[1].ShouldBe("line2\n");
        innerTextObject.WrappedText[2].ShouldBe("line3\n");
    }

    [Fact]
    public void TextBox_ShouldNotRestrictLinesWhenMaxLinesIsNull()
    {
        var textBox = new TextBox();
        textBox.Text = "line1\nline2\nline3\nline4\nline5";
        textBox.MaxNumberOfLines = null;

        var textInstance = textBox.Visual.Find<TextRuntime>("TextInstance")!;

        var innerTextObject = (RenderingLibrary.Graphics.Text)textInstance.RenderableComponent;

        innerTextObject.WrappedText.Count.ShouldBe(5);
        innerTextObject.WrappedText[0].ShouldBe("line1\n");
        innerTextObject.WrappedText[1].ShouldBe("line2\n");
        innerTextObject.WrappedText[2].ShouldBe("line3\n");
        innerTextObject.WrappedText[3].ShouldBe("line4\n");
        innerTextObject.WrappedText[4].ShouldBe("line5");
    }

    [Fact]
    public void TextBox_ShouldPassDownMaxLettersToShowToInnerTextInstance()
    {
        var textBox = new TextBox();

        // Unfortuentely the MaxLettersToShow is only used during the RENDERING 
        // in the Text.DrawWithInlineVariables method.  This means that we
        // have no way to get the actual "Displayed" or "Drawn" text in a unit test (yet?).
        //textBox.Text = "abcdefghijklmnopqrstuvwxyz";
        textBox.MaxLettersToShow = 3;

        var textInstance = textBox.Visual.Find<TextRuntime>("TextInstance")!;

        textInstance.MaxLettersToShow.ShouldBe(3);

        var innerTextObject = (RenderingLibrary.Graphics.Text)textInstance.RenderableComponent;

        innerTextObject.MaxLettersToShow.ShouldBe(3);
    }

    [Fact]
    public void HandleCharEntered_ShouldKeepTheCaretInFrontOfTheSameText_WhenTextChangedFiltersTheCharacterOut()
    {
        TextBox textBox = new() { Text = "ABCD" };
        textBox.TextChanged += (_, _) => textBox.Text = textBox.Text?.Replace("9", "");
        textBox.CaretIndex = 2;

        textBox.HandleCharEntered('9');
        textBox.HandleCharEntered('x');

        textBox.Text.ShouldBe("ABxCD");
        textBox.CaretIndex.ShouldBe(3);
    }

    [Fact]
    public void TextChangedByUi_ShouldNotRaise_WhenPreviewTextInputHandled()
    {
        TextBox textBox = new();
        textBox.PreviewTextInput += (_, args) => args.Handled = true;
        int byUiCount = 0;
        textBox.TextChangedByUi += (_, _) => byUiCount++;

        textBox.HandleCharEntered('a');

        textBox.Text.ShouldBeNullOrEmpty("because a handled PreviewTextInput cancels the insertion");
        byUiCount.ShouldBe(0, "because no text change occurs when PreviewTextInput is handled");
    }

    [Fact]
    public void TextChangedByUi_ShouldRaiseOnce_WhenTextChangedHandlerSetsTextDuringTyping()
    {
        TextBox textBox = new();
        bool hasSetInCode = false;
        textBox.TextChanged += (_, _) =>
        {
            if (!hasSetInCode)
            {
                hasSetInCode = true;
                textBox.Text = "code";
            }
        };
        int byUiCount = 0;
        textBox.TextChangedByUi += (_, _) => byUiCount++;

        textBox.HandleCharEntered('a');

        textBox.Text.ShouldBe("code");
        byUiCount.ShouldBe(1, "because only the typed change came from the user, not the handler's own change");
    }

    [Fact]
    public void TextChangedByUi_ShouldNotRaise_WhenReadOnly()
    {
        TextBox textBox = new();
        textBox.IsReadOnly = true;
        int byUiCount = 0;
        textBox.TextChangedByUi += (_, _) => byUiCount++;

        textBox.HandleCharEntered('a');

        textBox.Text.ShouldBeNullOrEmpty("because a read-only TextBox ignores typed input");
        byUiCount.ShouldBe(0, "because no text change occurs on a read-only TextBox");
    }

    [Fact]
    public void TextChangedByUi_ShouldNotRaise_WhenSetTextNoTranslateCalled()
    {
        TextBox textBox = new();
        int byUiCount = 0;
        int textChangedCount = 0;
        textBox.TextChangedByUi += (_, _) => byUiCount++;
        textBox.TextChanged += (_, _) => textChangedCount++;

        textBox.SetTextNoTranslate("hello");

        byUiCount.ShouldBe(0, "because SetTextNoTranslate is a programmatic API, not user input");
        textChangedCount.ShouldBe(1, "because TextChanged fires regardless of the change's source");
    }

    [Fact]
    public void TextChangedByUi_ShouldNotRaise_WhenTextSetProgrammatically()
    {
        TextBox textBox = new();
        int byUiCount = 0;
        int textChangedCount = 0;
        textBox.TextChangedByUi += (_, _) => byUiCount++;
        textBox.TextChanged += (_, _) => textChangedCount++;

        textBox.Text = "hello";

        byUiCount.ShouldBe(0, "because assigning the Text property in code is not a user-driven change");
        textChangedCount.ShouldBe(1, "because TextChanged fires regardless of the change's source");
    }

    [Fact]
    public void TextChangedByUi_ShouldRaise_WhenBackspacePressed()
    {
        TextBox textBox = new();
        textBox.Text = "abc";
        textBox.CaretIndex = 3;
        int byUiCount = 0;
        textBox.TextChangedByUi += (_, _) => byUiCount++;

        textBox.HandleBackspace();

        byUiCount.ShouldBe(1, "because deleting a character via backspace is a user-driven change");
        textBox.Text.ShouldBe("ab");
    }

    [Fact]
    public void TextChangedByUi_ShouldRaise_WhenCharTyped()
    {
        TextBox textBox = new();
        int byUiCount = 0;
        textBox.TextChangedByUi += (_, _) => byUiCount++;

        textBox.HandleCharEntered('a');

        byUiCount.ShouldBe(1, "because typing a character is a user-driven change");
    }

    [Fact]
    public void TextChangedByUi_ShouldRaise_WhenDeletePressed()
    {
        TextBox textBox = new();
        textBox.Text = "abc";
        textBox.IsFocused = true;
        textBox.CaretIndex = 0;
        int byUiCount = 0;
        textBox.TextChangedByUi += (_, _) => byUiCount++;

        textBox.HandleKeyDown(Gum.Forms.Input.Keys.Delete, false, false, false);

        byUiCount.ShouldBe(1, "because deleting a character via the delete key is a user-driven change");
        textBox.Text.ShouldBe("bc");
    }

    [Fact]
    public void TextChangedByUi_ShouldRaise_WhenNativeKeyboardInputApplied()
    {
        NativeKeyboardAccessTextBox textBox = new();
        int byUiCount = 0;
        textBox.TextChangedByUi += (_, _) => byUiCount++;

        textBox.InvokeSetTextFromNativeKeyboardInput("user entry");

        byUiCount.ShouldBeGreaterThan(0,
            "because text entered through the native on-screen keyboard is user-driven input");
    }

    [Fact]
    public void TextChangedByUi_ShouldRaise_WhenTextPasted()
    {
        Gum.Clipboard.ClipboardImplementation.PushStringToClipboard("xyz");
        TextBox textBox = new();
        textBox.IsFocused = true;
        int byUiCount = 0;
        int textChangedCount = 0;
        textBox.TextChangedByUi += (_, _) => byUiCount++;
        textBox.TextChanged += (_, _) => textChangedCount++;

        textBox.HandleKeyDown(Gum.Forms.Input.Keys.V, false, false, isCtrlDown: true);

        textBox.Text.ShouldBe("xyz");
        byUiCount.ShouldBeGreaterThan(0, "because pasting is a user-driven change");
        byUiCount.ShouldBe(textChangedCount,
            "because for user-driven changes TextChangedByUi fires with the same cadence as TextChanged");
    }

    [Fact]
    public void TextWrapping_NoWrap_ShouldRenderCorrectlyWithAcceptsReturn()
    {
        TextBox textBox = new();
        textBox.TextWrapping = Gum.Forms.TextWrapping.NoWrap;
        textBox.AcceptsReturn = true;
        textBox.IsFocused = true;

        TextBoxBaseVisual visual =
            (TextBoxBaseVisual)textBox.Visual;

        float originalCaretX = visual.CaretInstance.X;
        float originalCaretY = visual.CaretInstance.Y;

        float textInstanceX = visual.TextInstance.X;


        for(int i = 0; i < 40; i++)
        {
            textBox.HandleCharEntered('a');
        }

        visual.CaretInstance.X.ShouldBeGreaterThan(originalCaretX);
        visual.CaretInstance.Y.ShouldBe(originalCaretY);
        visual.TextInstance.X.ShouldBeLessThan(textInstanceX, "because the text scrolled to the left");

        textBox.HandleCharEntered('\n');
        visual.CaretInstance.X.ShouldBe(originalCaretX, 
            // Add some tolerance because text positioning is based on caret size, and this is different than the
            // starting Text value. Oh well...
            tolerance:2, 
            customMessage:"because the caret should reset to the start of the line after a newline");
        visual.CaretInstance.Y.ShouldBeGreaterThan(originalCaretY, "because the caret should move down after a newline");
        visual.TextInstance.X.ShouldBe(textInstanceX, 
            // See above why we add tolerance:
            tolerance:2,
            customMessage:"because the text should not scroll to the left after a newline in NoWrap mode");
    }

    #region ViewModels

    class TestViewModel : ViewModel
    {
        public string? Text
        {
            get => Get<string>();
            set => Set(value);
        }
    }

    #endregion

    #region Visual
    [Fact]
    public void NativeKeyboardInput_ShouldBypassLocalization_OnTextBox()
    {
        var mockLocalization = new Mock<ILocalizationService>();
        mockLocalization.Setup(x => x.Translate(It.IsAny<string>())).Returns("TRANSLATED");
        CustomSetPropertyOnRenderable.LocalizationService = mockLocalization.Object;

        try
        {
            var textBox = new NativeKeyboardAccessTextBox();
            textBox.InvokeSetTextFromNativeKeyboardInput("user entry");
            textBox.Text.ShouldBe("user entry");
        }
        finally
        {
            CustomSetPropertyOnRenderable.LocalizationService = null;
        }
    }

    [Fact]
    public void NativeKeyboardPasswordMode_ShouldBeFalse_ForTextBox()
    {
        var textBox = new NativeKeyboardAccessTextBox();
        textBox.GetUseNativeKeyboardPasswordMode().ShouldBeFalse();
    }

    [Fact]
    public void ShowNativeKeyboardOnFocus_Default_ShouldMatchPlatform()
    {
        var expected = OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();
        new TextBox().ShowNativeKeyboardOnFocus.ShouldBe(expected);
    }

    [Fact]
    public void Visual_HasEvents_ShouldBeTrue()
    {
        TextBox sut = new();
        sut.Visual.HasEvents.ShouldBeTrue();
    }

    #endregion

    class NativeKeyboardAccessTextBox : TextBox
    {
        public void InvokeSetTextFromNativeKeyboardInput(string value)
            => SetTextFromNativeKeyboardInput(value);

        public bool GetUseNativeKeyboardPasswordMode() => UseNativeKeyboardPasswordMode;
    }

    [Fact]
    public void HandleKeyDown_ShouldRaiseFrameworkElementKeyDown()
    {
        TextBox textBox = new TextBox();
        textBox.IsFocused = true;
        FrameworkElement textBoxAsBase = textBox;
        Gum.Forms.Input.Keys? receivedKey = null;
        textBoxAsBase.KeyDown += (_, args) => receivedKey = args.Key;

        textBox.HandleKeyDown(Gum.Forms.Input.Keys.Left, false, false, false);

        receivedKey.ShouldBe(Gum.Forms.Input.Keys.Left);
    }

    [Fact]
    public void SelectionLength_ShouldShowSelectionOnEachLine_AfterTextWrappingChanged()
    {
        TextBox textBox = new();
        textBox.TextWrapping = Gum.Forms.TextWrapping.Wrap;
        textBox.AcceptsReturn = true;
        textBox.Text = "line1\nline2\nline3";
        NineSliceRuntime selection = textBox.Visual.Find<NineSliceRuntime>("SelectionInstance")!;
        GraphicalUiElement selectionParent = selection.Parent!;
        textBox.SelectionStart = 0;
        textBox.SelectionLength = 14;

        textBox.TextWrapping = Gum.Forms.TextWrapping.NoWrap;
        textBox.SelectionLength = 0;
        textBox.SelectionLength = 14;

        int visibleSelectionCount = selectionParent.Children
            .Count(item => item.Name == "SelectionInstance" && item.Visible);
        visibleSelectionCount.ShouldBe(3,
            "because changing TextWrapping removes the per-line clones from the visual, so the selection must create new ones");
    }

    [Fact]
    public void SelectionLength_ShouldShowSelectionOnEachLine_AfterAcceptsReturnChanged()
    {
        TextBox textBox = new();
        textBox.TextWrapping = Gum.Forms.TextWrapping.Wrap;
        textBox.AcceptsReturn = true;
        textBox.Text = "line1\nline2\nline3";
        NineSliceRuntime selection = textBox.Visual.Find<NineSliceRuntime>("SelectionInstance")!;
        GraphicalUiElement selectionParent = selection.Parent!;
        textBox.SelectionStart = 0;
        textBox.SelectionLength = 14;

        textBox.AcceptsReturn = false;
        textBox.AcceptsReturn = true;
        textBox.SelectionLength = 0;
        textBox.SelectionLength = 14;

        int visibleSelectionCount = selectionParent.Children
            .Count(item => item.Name == "SelectionInstance" && item.Visible);
        visibleSelectionCount.ShouldBe(3);
    }

    [Fact]
    public void SelectionLength_ShouldShowSelectionOnEachLine_AfterVisualSwapped()
    {
        TextBox textBox = new(new TextBoxVisual(tryCreateFormsObject: false));
        textBox.TextWrapping = Gum.Forms.TextWrapping.Wrap;
        textBox.AcceptsReturn = true;
        TextBoxVisual newVisual = new(tryCreateFormsObject: false);

        textBox.Visual = newVisual;
        textBox.Text = "line1\nline2\nline3";
        textBox.SelectionStart = 0;
        textBox.SelectionLength = 14;

        int visibleSelectionCount = newVisual.SelectionInstance.Parent!.Children
            .Count(item => item.Name == "SelectionInstance" && item.Visible);
        visibleSelectionCount.ShouldBe(3,
            "because the selection lines must be drawn on the new visual, not the replaced one");
        newVisual.SelectionInstance.Visible.ShouldBeTrue();
    }

    [Fact]
    public void Visual_ShouldApplyMultiLineState_WhenSwappedAfterTextWrappingSet()
    {
        TextBox textBox = new();
        textBox.TextWrapping = Gum.Forms.TextWrapping.Wrap;
        TextBoxVisual newVisual = new(tryCreateFormsObject: false);

        textBox.Visual = newVisual;

        newVisual.Categories["LineModeCategory"].States
            .Any(item => item.Name == "Multi").ShouldBeTrue("sanity: the default visual defines a Multi state");
        newVisual.TextInstance.WidthUnits.ShouldBe(
            global::Gum.DataTypes.DimensionUnitType.RelativeToParent,
            "because the Multi line mode makes the text instance wrap to its parent");
    }

    [Fact]
    public void Visual_ShouldStopRespondingToReplacedVisualEvents_WhenSwapped()
    {
        TextBox textBox = new();
        InteractiveGue oldVisual = textBox.Visual;
        textBox.Visual = new TextBoxVisual(tryCreateFormsObject: false);
        InteractiveGue.CurrentInputReceiver = null;

        oldVisual.CallClick();

        InteractiveGue.CurrentInputReceiver.ShouldBeNull(
            "because the replaced visual should no longer be wired to the text box");
    }

    [Fact]
    public void Visual_ShouldShowPlaceholder_WhenAssignedEmptyVisualWithHiddenPlaceholder()
    {
        TextBox textBox = new();
        TextBoxVisual newVisual = new(tryCreateFormsObject: false);
        newVisual.PlaceholderTextInstance.Visible = false;

        textBox.Visual = newVisual;

        newVisual.PlaceholderTextInstance.Visible.ShouldBeTrue(
            "because the box is empty, regardless of the placeholder state the visual was authored with");
    }

    [Fact]
    public void Visual_ShouldHidePlaceholder_WhenAssignedVisualWithTextAndVisiblePlaceholder()
    {
        TextBox textBox = new();
        TextBoxVisual newVisual = new(tryCreateFormsObject: false);
        newVisual.TextInstance.Text = "hello";
        newVisual.PlaceholderTextInstance.Visible = true;

        textBox.Visual = newVisual;

        newVisual.PlaceholderTextInstance.Visible.ShouldBeFalse(
            "because the box has text, so the placeholder must not draw over it");
    }

    [Fact]
    public void Visual_ShouldClampCaretAndSelectionToNewText_WhenSwappedToVisualWithShorterText()
    {
        TextBox textBox = new();
        textBox.Text = "hello";
        textBox.SelectionStart = 1;
        textBox.SelectionLength = 3;
        textBox.CaretIndex = 4;
        int selectionChangedCount = 0;
        textBox.SelectionChanged += (_, _) => selectionChangedCount++;
        TextBoxVisual newVisual = new(tryCreateFormsObject: false);

        textBox.Visual = newVisual;

        textBox.CaretIndex.ShouldBe(0);
        textBox.SelectionStart.ShouldBe(0);
        textBox.SelectionLength.ShouldBe(0);
        newVisual.SelectionInstance.Visible.ShouldBeFalse();
        selectionChangedCount.ShouldBe(1);
    }

    [Fact]
    public void Visual_ShouldKeepCaretAndSelectionOnNewVisual_WhenSwappedToVisualWithSameText()
    {
        TextBox textBox = new();
        textBox.Text = "hello";
        textBox.SelectionStart = 1;
        textBox.SelectionLength = 3;
        textBox.CaretIndex = 4;
        TextBoxVisual newVisual = new(tryCreateFormsObject: false);
        newVisual.TextInstance.Text = "hello";

        textBox.Visual = newVisual;

        textBox.CaretIndex.ShouldBe(4);
        textBox.SelectionStart.ShouldBe(1);
        textBox.SelectionLength.ShouldBe(3);
        newVisual.SelectionInstance.Visible.ShouldBeTrue(
            "because the preserved selection must be drawn on the new visual");
        newVisual.SelectionInstance.Width.ShouldBeGreaterThan(0);
        newVisual.CaretInstance.X.ShouldBeGreaterThan(0,
            "because the caret must be positioned on the new visual to match CaretIndex");
    }

    [Fact]
    public void Visual_ShouldTakeAuthoredTextAndPlaceholder_WhenAssignedToFreshTextBox()
    {
        TextBoxVisual authoredVisual = new(tryCreateFormsObject: false);
        authoredVisual.TextInstance.Text = "authored text";
        authoredVisual.PlaceholderTextInstance.Text = "authored placeholder";

        TextBox textBox = new(authoredVisual);

        textBox.Text.ShouldBe("authored text");
        textBox.Placeholder.ShouldBe("authored placeholder");
        textBox.CaretIndex.ShouldBe(0);
        textBox.SelectionStart.ShouldBe(0);
        textBox.SelectionLength.ShouldBe(0);
    }

    [Fact]
    public void Visual_ShouldTakeAuthoredText_WhenReassignedOnFreshTextBox()
    {
        TextBox textBox = new();
        TextBoxVisual authoredVisual = new(tryCreateFormsObject: false);
        authoredVisual.TextInstance.Text = "authored text";

        textBox.Visual = authoredVisual;

        textBox.Text.ShouldBe("authored text");
        textBox.CaretIndex.ShouldBe(0);
        textBox.SelectionLength.ShouldBe(0);
    }

    [Fact]
    public void Visual_ShouldHideAuthoredSelectionAndCaret_WhenAssignedToFreshTextBox()
    {
        TextBoxVisual authoredVisual = new(tryCreateFormsObject: false);
        authoredVisual.TextInstance.Text = "authored text";
        authoredVisual.SelectionInstance.Visible = true;
        authoredVisual.CaretInstance.Visible = true;

        TextBox textBox = new(authoredVisual);

        authoredVisual.SelectionInstance.Visible.ShouldBeFalse();
        authoredVisual.CaretInstance.Visible.ShouldBeFalse(
            "because the unfocused text box does not show a caret");
    }

    [Fact]
    public void Paste_ShouldInsertNothing_WhenPreviewTextInputHandled()
    {
        Gum.Clipboard.ClipboardImplementation.PushStringToClipboard("x\u4E2Dy");
        TextBox textBox = new TextBox();
        textBox.IsFocused = true;
        textBox.Text = "ab";
        textBox.CaretIndex = 1;
        List<string> previewed = new List<string>();
        textBox.PreviewTextInput += (_, args) =>
        {
            previewed.Add(args.Text);
            args.Handled = args.Text.Contains('\u4E2D');
        };
        int textChangedCount = 0;
        textBox.TextChanged += (_, _) => textChangedCount++;

        textBox.HandleKeyDown(Gum.Forms.Input.Keys.V, false, false, isCtrlDown: true);

        // The whole paste is one preview.
        previewed.ShouldBe(new[] { "x\u4E2Dy" });
        textBox.Text.ShouldBe("ab");
        textBox.CaretIndex.ShouldBe(1);
        textChangedCount.ShouldBe(0);
    }
}
