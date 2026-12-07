using Gum.GueDeriving;
using Shouldly;
using SkiaSharp;
using System;
using System.IO;
using Topten.RichTextKit;
using Xunit;

namespace SkiaGum.Tests.GueDeriving;

public class TextRuntimeCanShowCharacterTests : BaseTestClass
{
    private static readonly string FontsDirectory = Path.Combine(AppContext.BaseDirectory, "Assets", "Fonts");

    public TextRuntimeCanShowCharacterTests()
    {
        new RenderingLibrary.SystemManagers().Initialize();
    }

    [Fact]
    public void CanShowCharacter_PrimaryTypefaceHasIt_ReturnsTrue()
    {
        RunWithMatcher(null, () =>
        {
            TextRuntime textRuntime = new() { Typeface = SKTypeface.FromFile(Path.Combine(FontsDirectory, "TestFont.ttf")) };

            textRuntime.CanShowCharacter('A').ShouldBeTrue();
        });
    }

    [Fact]
    public void CanShowCharacter_OnlyTheFallbackHasIt_ReturnsTrue()
    {
        SKTypeface primary = SKTypeface.FromFile(Path.Combine(FontsDirectory, "TestFont.ttf"));
        SKTypeface fallback = SKTypeface.FromFile(Path.Combine(FontsDirectory, "LiberationSans-Regular.ttf"));
        new SKFont(primary).ContainsGlyph('→').ShouldBeFalse("because the test needs a character only the fallback has");
        new SKFont(fallback).ContainsGlyph('→').ShouldBeTrue("because the test needs a character only the fallback has");

        RunWithMatcher(fallback, () =>
        {
            TextRuntime textRuntime = new() { Typeface = primary };

            textRuntime.CanShowCharacter('→').ShouldBeTrue();
        });
    }

    [Fact]
    public void CanShowCharacter_NoTypefaceHasIt_ReturnsFalse()
    {
        SKTypeface primary = SKTypeface.FromFile(Path.Combine(FontsDirectory, "TestFont.ttf"));
        new SKFont(primary).ContainsGlyph('→').ShouldBeFalse();

        RunWithMatcher(null, () =>
        {
            TextRuntime textRuntime = new() { Typeface = primary };

            textRuntime.CanShowCharacter('→').ShouldBeFalse();
            textRuntime.CanShowCharacters("A→").ShouldBeFalse();
        });
    }

    private static void RunWithMatcher(SKTypeface? fallback, Action body)
    {
        ICharacterMatcher saved = FontFallback.CharacterMatcher;
        try
        {
            FontFallback.CharacterMatcher = new FixedMatcher(fallback);
            body();
        }
        finally
        {
            FontFallback.CharacterMatcher = saved;
        }
    }

    private sealed class FixedMatcher : ICharacterMatcher
    {
        private readonly SKTypeface? _fallback;

        public FixedMatcher(SKTypeface? fallback) { _fallback = fallback; }

        public SKTypeface? MatchCharacter(string familyName, int weight, int width, SKFontStyleSlant slant, string[] bcp47, int character) =>
            _fallback;
    }
}
