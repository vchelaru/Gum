using System;
using System.Collections.Generic;
using Gum.GueDeriving;
using Gum.Renderables;
using KernSmith.Gum;
using RaylibGum.Renderables;
using RenderingLibrary.Graphics.Fonts;
using Shouldly;
using Xunit;

namespace RaylibGum.Tests.Runtimes;

// Issue #8035, Raylib branch: a font the creator cannot build at the oversampled size is not retried
// (or its error re-reported) every frame.
public class TextRuntimeOversampleFailureRetryTests : BaseTestClass
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void UpdateAutomaticFontOversampling_CreatorFailsAtUnchangedZoom_IsNotRetriedEveryFrame(bool creatorThrows)
    {
        bool savedUseFontOversampling = TextRuntime.UseFontOversampling;
        IRaylibFontCreator? savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        try
        {
            CustomSetPropertyOnRenderable.InMemoryFontCreator = null;
            TextRuntime.UseFontOversampling = true;
            TextRuntime textRuntime = new();
            textRuntime.Font = "FailFont";
            textRuntime.FontSize = 18;
            FailingCreator creator = new() { Throw = creatorThrows };
            CustomSetPropertyOnRenderable.InMemoryFontCreator = creator;
            int errors = 0;
            Action<string> onError = _ => errors++;
            CustomSetPropertyOnRenderable.PropertyAssignmentError += onError;
            try
            {
                for (int frame = 0; frame < 5; frame++)
                {
                    textRuntime.UpdateAutomaticFontOversampling(2f);
                }
            }
            finally
            {
                CustomSetPropertyOnRenderable.PropertyAssignmentError -= onError;
            }

            creator.Calls.ShouldBe(1);
            errors.ShouldBe(1);

            CustomSetPropertyOnRenderable.InMemoryFontCreator = creator;
            textRuntime.UpdateAutomaticFontOversampling(2f);

            creator.Calls.ShouldBe(2);
        }
        finally
        {
            TextRuntime.UseFontOversampling = savedUseFontOversampling;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = savedCreator;
        }
    }

    [Fact]
    public void RegenerateOversampledFont_NoCreator_IsSilent()
    {
        Run(null, (textRuntime, errors) =>
        {
            textRuntime.RegenerateOversampledFont(2f).ShouldBeFalse();
            errors.ShouldBeEmpty();
        });
    }

    // #9436 and #8035: a creator that throws cannot find the font at all, so no other size is asked for.
    [Theory]
    [InlineData("Missing Family")]
    [InlineData("Fonts/Missing.ttf")]
    public void RegenerateOversampledFont_MissingFont_IsAskedForAndReportedOnceAcrossSizes(string font)
    {
        FailingCreator creator = new() { Throw = true };
        Run(creator, (textRuntime, errors) =>
        {
            foreach (float ratio in new[] { 2f, 3f, 1.5f, 0.5f, 2f })
            {
                textRuntime.RegenerateOversampledFont(ratio).ShouldBeFalse();
            }

            creator.Calls.ShouldBe(1);
            errors.Count.ShouldBe(1);
        }, font);
    }

    // #9436: a creator that returns null may only lack that size, so the others are still asked for.
    [Fact]
    public void RegenerateOversampledFont_CreatorReturnsNullForOneSize_OtherSizesAreStillUsed()
    {
        FailingCreator creator = new() { Serves = save => save.FontSize == 36 };
        Run(creator, (textRuntime, errors) =>
        {
            textRuntime.RegenerateOversampledFont(3f).ShouldBeFalse();
            textRuntime.RegenerateOversampledFont(2f).ShouldBeTrue();
            textRuntime.RegenerateOversampledFont(3f).ShouldBeFalse();

            creator.Calls.ShouldBe(2);
            ((Text)textRuntime.RenderableComponent!).OversampleCompensationScale.ShouldBe(0.5f);
            errors.Count.ShouldBe(1);
            errors[0].ShouldContain("FailFont");
            errors[0].ShouldContain("54");
        });
    }

    [Fact]
    public void RegenerateOversampledFont_CreatorReturnsNullForBold_RegularIsStillBuilt()
    {
        Run(null, (textRuntime, errors) =>
        {
            TextRuntime bold = new() { Font = "FailFont", FontSize = 18, IsBold = true };
            errors.Clear();
            CustomSetPropertyOnRenderable.InMemoryFontCreator = new FailingCreator { Serves = save => !save.IsBold };

            bold.RegenerateOversampledFont(2f).ShouldBeFalse();
            textRuntime.RegenerateOversampledFont(2f).ShouldBeTrue();

            errors.Count.ShouldBe(1);
        });
    }

    // The creator is assigned after the text exists, so it is never asked for the text's native font.
    private static void Run(IRaylibFontCreator? creator, Action<TextRuntime, List<string>> test, string font = "FailFont")
    {
        bool savedUseFontOversampling = TextRuntime.UseFontOversampling;
        IRaylibFontCreator? savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        List<string> errors = new();
        Action<string> onError = errors.Add;
        try
        {
            CustomSetPropertyOnRenderable.InMemoryFontCreator = null;
            TextRuntime.UseFontOversampling = true;
            TextRuntime textRuntime = new() { Font = font, FontSize = 18 };
            CustomSetPropertyOnRenderable.InMemoryFontCreator = creator;
            CustomSetPropertyOnRenderable.PropertyAssignmentError += onError;
            test(textRuntime, errors);
        }
        finally
        {
            CustomSetPropertyOnRenderable.PropertyAssignmentError -= onError;
            TextRuntime.UseFontOversampling = savedUseFontOversampling;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = savedCreator;
        }
    }

    private sealed class FailingCreator : IRaylibFontCreator
    {
        private readonly KernSmithRaylibFontCreator _inner = new();
        public bool Throw;
        public int Calls;
        public Func<BmfcSave, bool>? Serves;

        public Raylib_cs.Font? TryCreateFont(BmfcSave bmfcSave)
        {
            Calls++;
            if (Serves?.Invoke(bmfcSave) == true)
            {
                BmfcSave arial = bmfcSave.Clone();
                arial.FontName = "Arial";
                return _inner.TryCreateFont(arial);
            }
            if (Throw)
            {
                throw new InvalidOperationException($"System font '{bmfcSave.FontName}' not found");
            }
            return null;
        }
    }
}
