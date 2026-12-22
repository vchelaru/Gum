using Gum.GueDeriving;
using Gum.Wireframe;
using Microsoft.Xna.Framework.Graphics;
using MonoGameGum.TestsCommon;
using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Fonts;
using Shouldly;
using System;
using System.Collections.Generic;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

// Issue #8035: a font the creator cannot build at the oversampled size must not be retried (and its
// error re-reported) every frame, for every zoomed Text.
public class TextRuntimeOversampleFailureRetryTests : BaseTestClass
{
    private readonly bool _savedUseFontOversampling = TextRuntime.UseFontOversampling;
    private readonly IInMemoryFontCreator? _savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
    private readonly Func<DateTime> _savedClock = TextRuntime.OversamplingClock;
    private readonly List<TextRuntime> _texts = new();
    private DateTime _now = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    public TextRuntimeOversampleFailureRetryTests()
    {
        TextRuntime.UseFontOversampling = true;
        TextRuntime.OversamplingClock = () => _now;
    }

    public override void Dispose()
    {
        // Shared oversampled fonts are static; turning oversampling off puts each text back on its native font.
        TextRuntime.UseFontOversampling = false;
        foreach (TextRuntime textRuntime in _texts)
        {
            textRuntime.UpdateAutomaticFontOversampling(1f);
        }
        TextRuntime.UseFontOversampling = _savedUseFontOversampling;
        TextRuntime.OversamplingClock = _savedClock;
        CustomSetPropertyOnRenderable.InMemoryFontCreator = _savedCreator;
        base.Dispose();
    }

    private TextRuntime CreateText(string font = "FailFont", bool isBold = false)
    {
        // The creator also builds a Text's native font, so keep it out of the call counts.
        IInMemoryFontCreator? creator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        CustomSetPropertyOnRenderable.InMemoryFontCreator = null;
        TextRuntime textRuntime = new();
        textRuntime.Font = font;
        textRuntime.FontSize = 18;
        textRuntime.IsBold = isBold;
        CustomSetPropertyOnRenderable.InMemoryFontCreator = creator;
        _texts.Add(textRuntime);
        return textRuntime;
    }

    private static Text GetText(TextRuntime textRuntime) => (Text)textRuntime.RenderableComponent!;

    private static void Frames(TextRuntime textRuntime, float zoom, int count)
    {
        for (int i = 0; i < count; i++)
        {
            textRuntime.UpdateAutomaticFontOversampling(zoom);
        }
    }

    // Changes the zoom, then holds it past the settle delay for a few frames.
    private void SettleAt(TextRuntime textRuntime, float zoom)
    {
        textRuntime.UpdateAutomaticFontOversampling(zoom);
        _now += TimeSpan.FromSeconds(1);
        Frames(textRuntime, zoom, 3);
    }

    private static int CountErrors(Action action, List<string>? messages = null)
    {
        int errors = 0;
        Action<string> onError = message =>
        {
            errors++;
            messages?.Add(message);
        };
        CustomSetPropertyOnRenderable.PropertyAssignmentError += onError;
        try
        {
            action();
        }
        finally
        {
            CustomSetPropertyOnRenderable.PropertyAssignmentError -= onError;
        }
        return errors;
    }

    private static BitmapFont CreateStubFont()
    {
        BitmapFont font = new BitmapFont((Texture2D)null!, StubFontData);
        font.SetFontPattern(256, 256);
        return font;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void UpdateAutomaticFontOversampling_CreatorFailsAtUnchangedZoom_IsNotRetriedEveryFrame(bool creatorThrows)
    {
        ScriptedCreator creator = new() { Throw = creatorThrows };
        CustomSetPropertyOnRenderable.InMemoryFontCreator = creator;
        TextRuntime textRuntime = CreateText();

        Frames(textRuntime, 2f, 5);

        creator.Calls.ShouldBe(1);
    }

    [Fact]
    public void UpdateAutomaticFontOversampling_CreatorThrowsEveryFrame_ReportsTheErrorOnce()
    {
        ScriptedCreator creator = new() { Throw = true };
        CustomSetPropertyOnRenderable.InMemoryFontCreator = creator;
        TextRuntime textRuntime = CreateText();
        int errors = CountErrors(() => Frames(textRuntime, 2f, 5));

        errors.ShouldBe(1);
    }

    [Fact]
    public void UpdateAutomaticFontOversampling_CreatorFails_KeepsTheNativeFont()
    {
        CustomSetPropertyOnRenderable.InMemoryFontCreator = new ScriptedCreator { Throw = true };
        TextRuntime textRuntime = CreateText();
        Text text = GetText(textRuntime);
        BitmapFont? nativeFont = text.BitmapFont;

        Frames(textRuntime, 2f, 3);

        text.BitmapFont.ShouldBeSameAs(nativeFont);
        text.OversampleCompensationScale.ShouldBe(1f);
    }

    [Fact]
    public void UpdateAutomaticFontOversampling_ManyTextsShareTheFailingFont_MakeOneAttempt()
    {
        ScriptedCreator creator = new() { Throw = true };
        CustomSetPropertyOnRenderable.InMemoryFontCreator = creator;
        List<TextRuntime> texts = new();
        for (int i = 0; i < 10; i++)
        {
            texts.Add(CreateText());
        }

        for (int frame = 0; frame < 5; frame++)
        {
            foreach (TextRuntime textRuntime in texts)
            {
                textRuntime.UpdateAutomaticFontOversampling(2f);
            }
        }

        creator.Calls.ShouldBe(1);
    }

    [Fact]
    public void UpdateAutomaticFontOversampling_TwoDifferentFailingFonts_EachGetsOneAttempt()
    {
        ScriptedCreator creator = new() { Throw = true };
        CustomSetPropertyOnRenderable.InMemoryFontCreator = creator;
        TextRuntime first = CreateText("FailFontA");
        TextRuntime second = CreateText("FailFontB");

        Frames(first, 2f, 4);
        Frames(second, 2f, 4);

        creator.Calls.ShouldBe(2);
    }

    [Fact]
    public void UpdateAutomaticFontOversampling_FailedFamily_IsNotRetriedAtAnySize()
    {
        ScriptedCreator creator = new() { Throw = true };
        CustomSetPropertyOnRenderable.InMemoryFontCreator = creator;
        TextRuntime textRuntime = CreateText();

        Frames(textRuntime, 2f, 3);
        Frames(textRuntime, 3f, 3);
        Frames(textRuntime, 1.5f, 3);
        Frames(textRuntime, 2f, 3);

        creator.Calls.ShouldBe(1);
    }

    // #9436 and #8035: a creator that throws cannot find the font at all, so no other size is asked for.
    [Theory]
    [InlineData("Missing Family")]
    [InlineData("Fonts/Missing.ttf")]
    public void UpdateAutomaticFontOversampling_MissingFont_IsAskedForAndReportedOnceAcrossTextsAndZooms(string font)
    {
        ScriptedCreator creator = new() { Throw = true };
        CustomSetPropertyOnRenderable.InMemoryFontCreator = creator;
        TextRuntime first = CreateText(font);
        TextRuntime second = CreateText(font, isBold: true);

        int errors = CountErrors(() =>
        {
            foreach (float zoom in new[] { 2f, 3f, 1.5f, 0.5f, 2f })
            {
                SettleAt(first, zoom);
                SettleAt(second, zoom);
            }
        });

        creator.Calls.ShouldBe(1);
        errors.ShouldBe(1);
    }

    [Fact]
    public void UpdateAutomaticFontOversampling_MissingTtf_DoesNotBlockASameNamedTtfInAnotherFolder()
    {
        BitmapFont workingFont = CreateStubFont();
        ScriptedCreator creator = new()
        {
            Throw = true,
            FontFor = save => save.FontFile!.Contains("Good") ? workingFont : null
        };
        CustomSetPropertyOnRenderable.InMemoryFontCreator = creator;
        TextRuntime missing = CreateText("Bad/Same.ttf");
        TextRuntime present = CreateText("Good/Same.ttf");

        SettleAt(missing, 2f);
        SettleAt(present, 2f);

        GetText(present).BitmapFont.ShouldBeSameAs(workingFont);
    }

    // #9436: a creator that returns null may only lack that size, so the others are still asked for.
    [Fact]
    public void UpdateAutomaticFontOversampling_CreatorReturnsNullForOneSize_OtherSizesAreStillUsed()
    {
        BitmapFont size36Font = CreateStubFont();
        ScriptedCreator creator = new() { FontForRasterSize = size => size == 36 ? size36Font : null };
        CustomSetPropertyOnRenderable.InMemoryFontCreator = creator;
        TextRuntime textRuntime = CreateText();
        List<string> messages = new();

        CountErrors(() =>
        {
            SettleAt(textRuntime, 3f);
            SettleAt(textRuntime, 2f);
            GetText(textRuntime).BitmapFont.ShouldBeSameAs(size36Font);
            SettleAt(textRuntime, 3f);
        }, messages);

        creator.AskedSizes.ShouldBe(new[] { 54f, 36f });
        messages.Count.ShouldBe(1);
        messages[0].ShouldContain("FailFont");
        messages[0].ShouldContain("54");
    }

    [Fact]
    public void UpdateAutomaticFontOversampling_CreatorReturnsNullForBold_RegularIsStillBuilt()
    {
        BitmapFont regularFont = CreateStubFont();
        ScriptedCreator creator = new() { FontFor = save => save.IsBold ? null : regularFont };
        CustomSetPropertyOnRenderable.InMemoryFontCreator = creator;
        TextRuntime bold = CreateText(isBold: true);
        TextRuntime regular = CreateText();

        int errors = CountErrors(() =>
        {
            SettleAt(bold, 2f);
            SettleAt(regular, 2f);
        });

        GetText(regular).BitmapFont.ShouldBeSameAs(regularFont);
        errors.ShouldBe(1);
    }

    [Fact]
    public void UpdateAutomaticFontOversampling_ErrorHandlerAssignsAWorkingCreator_ItIsUsed()
    {
        BitmapFont workingFont = CreateStubFont();
        CustomSetPropertyOnRenderable.InMemoryFontCreator = new ScriptedCreator { Throw = true };
        TextRuntime textRuntime = CreateText();
        Action<string> onError = _ =>
            CustomSetPropertyOnRenderable.InMemoryFontCreator = new ScriptedCreator { FontForRasterSize = _ => workingFont };
        CustomSetPropertyOnRenderable.PropertyAssignmentError += onError;
        try
        {
            Frames(textRuntime, 2f, 2);
        }
        finally
        {
            CustomSetPropertyOnRenderable.PropertyAssignmentError -= onError;
        }

        GetText(textRuntime).BitmapFont.ShouldBeSameAs(workingFont);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void UpdateAutomaticFontOversampling_FailedFontAtUnchangedZoom_AllocatesNothing(bool creatorThrows)
    {
        CustomSetPropertyOnRenderable.InMemoryFontCreator = new ScriptedCreator { Throw = creatorThrows };
        TextRuntime textRuntime = CreateText();
        SettleAt(textRuntime, 2f);

        AllocationResult result = AllocationMeasurer.Measure(
            () => textRuntime.UpdateAutomaticFontOversampling(2f), warmupIterations: 10, measuredIterations: 100);

        result.TotalBytes.ShouldBe(0);
    }

    [Fact]
    public void UpdateAutomaticFontOversampling_FontChangedAfterAFailure_AsksForTheNewFont()
    {
        BitmapFont workingFont = CreateStubFont();
        CustomSetPropertyOnRenderable.InMemoryFontCreator = new ScriptedCreator { FontFor = save => save.IsBold ? workingFont : null };
        TextRuntime textRuntime = CreateText();
        SettleAt(textRuntime, 2f);

        textRuntime.IsBold = true;
        Frames(textRuntime, 2f, 1);

        // The native font comes from the same creator, so check that the oversampled one is live.
        GetText(textRuntime).OversampleCompensationScale.ShouldBe(0.5f);
    }

    [Fact]
    public void UpdateAutomaticFontOversampling_FailedFamily_StillRendersAtItsRegularSize()
    {
        CustomSetPropertyOnRenderable.InMemoryFontCreator = new ScriptedCreator { Throw = true };
        TextRuntime textRuntime = CreateText();
        textRuntime.Text = "Hello";
        Text text = GetText(textRuntime);
        BitmapFont? nativeFont = text.BitmapFont;
        float widthBefore = text.WrappedTextWidth;

        Should.NotThrow(() => Frames(textRuntime, 2f, 5));

        nativeFont.ShouldNotBeNull();
        text.BitmapFont.ShouldBeSameAs(nativeFont);
        text.OversampleCompensationScale.ShouldBe(1f);
        text.WrappedTextWidth.ShouldBe(widthBefore);
        textRuntime.Visible.ShouldBeTrue();
    }

    [Fact]
    public void UpdateAutomaticFontOversampling_SameCreatorAssignedAgainAfterAFailure_TriesAgain()
    {
        ScriptedCreator creator = new() { Throw = true };
        CustomSetPropertyOnRenderable.InMemoryFontCreator = creator;
        TextRuntime textRuntime = CreateText();
        Frames(textRuntime, 2f, 3);

        CustomSetPropertyOnRenderable.InMemoryFontCreator = creator;
        Frames(textRuntime, 2f, 3);

        creator.Calls.ShouldBe(2);
    }

    [Fact]
    public void UpdateAutomaticFontOversampling_CreatorReplacedAfterAFailure_TriesTheNewCreatorImmediately()
    {
        BitmapFont workingFont = CreateStubFont();
        CustomSetPropertyOnRenderable.InMemoryFontCreator = new ScriptedCreator { Throw = true };
        TextRuntime textRuntime = CreateText();
        Frames(textRuntime, 2f, 3);
        ScriptedCreator replacement = new() { FontForRasterSize = _ => workingFont };
        CustomSetPropertyOnRenderable.InMemoryFontCreator = replacement;

        Frames(textRuntime, 2f, 1);

        GetText(textRuntime).BitmapFont.ShouldBeSameAs(workingFont);
    }

    [Fact]
    public void UpdateAutomaticFontOversampling_AnotherTextAlreadySharesTheFont_UsesItWithoutTheCreator()
    {
        BitmapFont workingFont = CreateStubFont();
        ScriptedCreator creator = new() { FontForRasterSize = _ => workingFont };
        CustomSetPropertyOnRenderable.InMemoryFontCreator = creator;
        TextRuntime first = CreateText("SharedOkFont");
        TextRuntime second = CreateText("SharedOkFont");

        Frames(first, 2f, 3);
        Frames(second, 2f, 3);

        creator.Calls.ShouldBe(1);
        GetText(second).BitmapFont.ShouldBeSameAs(workingFont);
    }

    [Fact]
    public void UpdateAutomaticFontOversampling_NoCreatorAndNoFontCache_KeepsTheNativeFont()
    {
        CustomSetPropertyOnRenderable.InMemoryFontCreator = null;
        TextRuntime textRuntime = CreateText();
        Text text = GetText(textRuntime);
        BitmapFont? nativeFont = text.BitmapFont;

        int errors = CountErrors(() => Frames(textRuntime, 2f, 5));

        text.BitmapFont.ShouldBeSameAs(nativeFont);
        errors.ShouldBe(0, "with no creator, a size missing from FontCache is documented as silent");
    }

    private sealed class ScriptedCreator : IInMemoryFontCreator
    {
        public bool Throw;
        public int Calls;
        public Func<float, BitmapFont?>? FontForRasterSize;
        public Func<BmfcSave, BitmapFont?>? FontFor;
        public List<float> AskedSizes = new();

        public BitmapFont? TryCreateFont(BmfcSave bmfcSave)
        {
            Calls++;
            AskedSizes.Add(bmfcSave.FontSize);
            BitmapFont? font = FontForRasterSize?.Invoke(bmfcSave.FontSize) ?? FontFor?.Invoke(bmfcSave);
            if (font != null)
            {
                return font;
            }
            if (Throw)
            {
                throw new InvalidOperationException($"System font '{bmfcSave.FontName}' not found");
            }
            return null;
        }
    }

    private const string StubFontData =
@"info face=""Arial"" size=-18 bold=0 italic=0 charset="""" unicode=1 stretchH=100 smooth=1 aa=1 padding=0,0,0,0 spacing=1,1 outline=0
common lineHeight=21 base=17 scaleW=256 scaleH=256 pages=1 packed=0 alphaChnl=0 redChnl=4 greenChnl=4 blueChnl=4
page id=0 file=""StubFont_0.png""
chars count=1
char id=65   x=0   y=0   width=10    height=10    xoffset=0     yoffset=0     xadvance=10    page=0  chnl=15
";
}
