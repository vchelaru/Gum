using System;
using System.Collections.Generic;
using System.Linq;
using Gum.GueDeriving;
using KernSmith;
using KernSmith.Font;
using KernSmith.Gum;
using KernSmith.Output;
using RaylibGum.Renderables;
using RenderingLibrary.Graphics.Fonts;
using Shouldly;
using Xunit;

namespace RaylibGum.Tests.Renderables;

// #10034: the message for a family that is not found names the installed families that start with it.
public class GumFontGeneratorSimilarFamiliesTests : BaseTestClass
{
    private readonly Func<string, string?, FontLoadResult?> _previousLoadSystemFont = GumFontGenerator.LoadSystemFont;
    private readonly Func<string, FontGeneratorOptions, BmFontResult> _previousGenerateFromSystem = GumFontGenerator.GenerateFromSystem;
    private readonly Func<IEnumerable<string>> _previousListInstalledFamilies = GumFontGenerator.ListInstalledFamilies;
    private readonly Func<bool> _previousIsBrowserPlatform = GumFontGenerator.IsBrowserPlatform;

    public GumFontGeneratorSimilarFamiliesTests()
    {
        GumFontGenerator.LoadSystemFont = (_, _) => null;
        GumFontGenerator.GenerateFromSystem = (name, _) => throw new FontParsingException($"System font '{name}' not found");
    }

    public override void Dispose()
    {
        GumFontGenerator.LoadSystemFont = _previousLoadSystemFont;
        GumFontGenerator.GenerateFromSystem = _previousGenerateFromSystem;
        GumFontGenerator.ListInstalledFamilies = _previousListInstalledFamilies;
        GumFontGenerator.IsBrowserPlatform = _previousIsBrowserPlatform;
        base.Dispose();
    }

    private static string GetResolveMessage(string family) =>
        Should.Throw<FontParsingException>(() => GumFontGenerator.ResolveFamilyFont(family, isBold: false, isItalic: false)).Message;

    private static string GetGenerateMessage(string family) =>
        Should.Throw<FontParsingException>(() => GumFontGenerator.Generate(new BmfcSave { FontName = family, FontSize = 20, Ranges = "65" })).Message;

    [Fact]
    public void MissingFamily_NamesTheInstalledFamiliesThatStartWithIt_Sorted()
    {
        GumFontGenerator.ListInstalledFamilies = () => new[] { "Test Sans W6", "Other", "Test Sans W3", "Test Sans W6", "My Test Sans" };

        GetResolveMessage("test sans").ShouldBe(
            "Font family 'test sans' is not registered or installed. Installed families that start with it: 'Test Sans W3', 'Test Sans W6'.");
        GetGenerateMessage("Test Sans").ShouldBe(
            "System font 'Test Sans' not found. Installed families that start with it: 'Test Sans W3', 'Test Sans W6'.");
    }

    [Theory]
    [InlineData(20, false)]
    [InlineData(21, true)]
    public void MissingFamily_WithMoreThanTwentyMatches_SaysHowManyMore(int count, bool saysMore)
    {
        GumFontGenerator.ListInstalledFamilies = () => Enumerable.Range(1, count).Select(i => $"Test Sans {i:00}");

        string message = GetResolveMessage("Test Sans");

        message.ShouldContain("'Test Sans 20'");
        message.ShouldNotContain("'Test Sans 21'");
        message.EndsWith(" and 1 more.").ShouldBe(saysMore);
    }

    [Fact]
    public void MissingFamily_WithNothingToSuggest_KeepsThePlainMessage()
    {
        const string plain = "Font family 'Test Sans' is not registered or installed.";

        GumFontGenerator.ListInstalledFamilies = () => new[] { "Other" };
        GetResolveMessage("Test Sans").ShouldBe(plain);
        GetGenerateMessage("Test Sans").ShouldBe("System font 'Test Sans' not found");

        GumFontGenerator.ListInstalledFamilies = () => new[] { "Test Sans", "Test Sans W6" };
        GetResolveMessage("Test Sans").ShouldBe(plain, "because the name is right, so another one is no help");

        GumFontGenerator.ListInstalledFamilies = () => throw new PlatformNotSupportedException();
        GetResolveMessage("Test Sans").ShouldBe(plain, "because a listing that fails must not hide the missing family");

        int listCount = 0;
        GumFontGenerator.ListInstalledFamilies = () => { listCount++; return new[] { "Test Sans W6" }; };
        GumFontGenerator.IsBrowserPlatform = () => true;
        GetResolveMessage("Test Sans").ShouldBe(plain);
        listCount.ShouldBe(0);
    }

    [Fact]
    public void Texts_UsingAMissingFamily_ListTheInstalledFamiliesOnce()
    {
        int listCount = 0;
        GumFontGenerator.ListInstalledFamilies = () => { listCount++; return new[] { "GumMissingFamily W6" }; };
        List<string> messages = new();
        IRaylibFontCreator? previousCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        CustomSetPropertyOnRenderable.PropertyAssignmentError += messages.Add;
        try
        {
            CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithRaylibFontCreator();
            for (int i = 0; i < 3; i++)
            {
                TextRuntime textRuntime = new();
                textRuntime.Font = "GumMissingFamily";
                textRuntime.FontSize = 30 + i;
            }
        }
        finally
        {
            CustomSetPropertyOnRenderable.PropertyAssignmentError -= messages.Add;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = previousCreator;
        }

        messages.Count(message => message.Contains("'GumMissingFamily W6'")).ShouldBeGreaterThan(1,
            "because each size fails on its own");
        listCount.ShouldBe(1);
    }
}
