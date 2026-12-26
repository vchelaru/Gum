using System.Diagnostics;
using System.Security.Cryptography;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Gum.Avalonia.Tests.Harness;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Diagnostics;
using Gum.Managers;
using Gum.Presentation.Tests;
using Gum.ProjectServices.FontGeneration;
using Gum.SettingsWindow;
using Gum.Wireframe;
using Microsoft.Extensions.DependencyInjection;
using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Fonts;
using Shouldly;
using ToolsUtilities;
using Text = RenderingLibrary.Graphics.Text;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// Font oversampling on the real canvas with real fonts (#9456). Zooming only changes which font the letters are
/// drawn from: nothing moves, wraps differently or changes size, and the project's FontCache stays as it was.
/// </summary>
[Trait("Category", "EndToEnd")]
[NeedsDisplay]
public class ZoomedTextScenarioTests
{
    private static readonly string[] TextNames = { "Wrapped", "Centered", "Right", "AutoSized", "Tagged", "Shadowed" };

    // One drawn letter: the middle and bottom of its image, in canvas pixels.
    private readonly record struct Letter(char Character, float Middle, float Bottom, float FontPixelsPerScreenPixel);

    private sealed record Layout(string[] Lines, float X, float Y, float Width, float Height, float TextWidth, float TextHeight);

    [Fact]
    public void EveryZoom_KeepsTheLayoutAndTheLettersWhereTheyAreAt100Percent() => OnCanvas(canvas =>
    {
        ScreenSave screen = AddTexts(canvas);
        TurnOversampling(canvas, on: true);
        Dictionary<string, Layout> layouts = TextNames.ToDictionary(name => name, name => LayoutOf(canvas, screen, name));
        Dictionary<string, List<Letter>> letters = TextNames.ToDictionary(name => name, name => LettersOf(canvas, screen, name));
        layouts["Wrapped"].Lines.Length.ShouldBeGreaterThan(2);
        string fontCache = HashFontCache(canvas);
        int sharpTexts = 0;

        foreach (int percent in canvas.Editor.ZoomLevels.Select(level => level.Value).Where(value => value is >= 25 and <= 800))
        {
            canvas.Editor.PercentZoom = percent;
            canvas.Frame();
            CompareAll($"{percent}% before its fonts exist");
            WaitForZoomFonts(canvas);
            canvas.Wireframe.RefreshAll(forceLayout: true);
            canvas.Frame();
            CompareAll($"{percent}%");

            float zoom = canvas.Camera.Zoom;
            foreach (string name in TextNames.Where(name => zoom != 1 && name != "Tagged"))
            {
                // The largest of these is 20, which reaches the size cap past 800%.
                LettersOf(canvas, screen, name).ShouldAllBe(letter => Math.Abs(letter.FontPixelsPerScreenPixel - 1) < 0.01f, $"{name} at {percent}%");
                sharpTexts++;
            }
        }

        sharpTexts.ShouldBeGreaterThan(50);
        HashFontCache(canvas).ShouldBe(fontCache);

        void CompareAll(string when)
        {
            foreach (string name in TextNames)
            {
                Layout layout = LayoutOf(canvas, screen, name);
                Layout expected = layouts[name];
                layout.Lines.ShouldBe(expected.Lines, $"lines of {name} at {when}");
                (layout with { Lines = expected.Lines }).ShouldBe(expected, $"bounds of {name} at {when}");

                List<Letter> drawn = LettersOf(canvas, screen, name);
                drawn.Count.ShouldBe(letters[name].Count, $"{name} at {when}");
                float zoom = canvas.Camera.Zoom;
                // The whole text: a shift of all its letters is a move, not rounding. Under 200% one screen pixel is
                // too coarse for the tighter limit.
                float shift = drawn.Zip(letters[name], (now, before) => now.Middle - before.Middle).Average();
                shift.ShouldBe(0, zoom >= 2 ? 0.3 : 1 / zoom, $"shift of {name} at {when}");
                // One letter: the font at 100% has whole-pixel letter spacing and the screen whole pixels.
                float letterTolerance = Math.Max(1.05f + 0.85f / zoom, 1.7f / zoom);
                // The line: the letters that stand flat on it, to the screen pixel. Under 100% they are a few pixels tall.
                float baselineTolerance = zoom >= 1 ? Math.Max(0.3f, 1.05f / zoom) : 1.6f / zoom;
                for (int i = 0; i < drawn.Count; i++)
                {
                    drawn[i].Middle.ShouldBe(letters[name][i].Middle, letterTolerance, $"letter {i} of {name} at {when}");
                    if ("TFfilhkxnmr".Contains(drawn[i].Character))
                    {
                        drawn[i].Bottom.ShouldBe(letters[name][i].Bottom, baselineTolerance, $"baseline of letter {i} of {name} at {when}");
                    }
                }
            }
        }
    });

    // The font for the zoom has only the letters shown so far. New ones come from the text's own font first.
    [Fact]
    public void NewLetters_InAnEditedText_AreInPlaceBeforeAndAfterTheyAreSharp() => OnCanvas(canvas =>
    {
        ScreenSave screen = AddTexts(canvas);
        TurnOversampling(canvas, on: true);
        const string edited = "The quick ÄÖ# brown 942 fox";
        SetText(edited);
        List<Letter> at100 = LettersOf(canvas, screen, "Wrapped");
        SetText("The quick brown fox");
        canvas.Editor.PercentZoom = 300;
        WaitForZoomFonts(canvas);

        SetText(edited);
        // No frame since the edit: a frame is what starts and takes in fonts, so the sharp letters cannot be there yet.
        List<Letter> before = LettersOf(canvas, screen, "Wrapped");
        before.Where(letter => "ÄÖ#942".Contains(letter.Character)).ShouldAllBe(letter => letter.FontPixelsPerScreenPixel < 0.5f);
        before.Where(letter => "Thequick".Contains(letter.Character)).ShouldAllBe(letter => Math.Abs(letter.FontPixelsPerScreenPixel - 1) < 0.01f);
        WaitForZoomFonts(canvas);
        List<Letter> after = LettersOf(canvas, screen, "Wrapped");
        after.ShouldAllBe(letter => Math.Abs(letter.FontPixelsPerScreenPixel - 1) < 0.01f);

        foreach (List<Letter> drawn in new[] { before, after })
        {
            drawn.Count.ShouldBe(at100.Count);
            for (int i = 0; i < drawn.Count; i++)
            {
                drawn[i].Middle.ShouldBe(at100[i].Middle, 1.4f, $"letter {i}");
                drawn[i].Bottom.ShouldBe(at100[i].Bottom, 1.05f, $"bottom of letter {i}");
            }
        }

        void SetText(string text)
        {
            screen.DefaultState!.SetValue("Wrapped.Text", text, "string");
            canvas.Wireframe.RefreshAll(forceLayout: true);
        }
    });

    [Fact]
    public void TheCanvasAt100Percent_IsPixelIdenticalWithTheSettingOnAndOff() => OnCanvas(canvas =>
    {
        AddTexts(canvas);
        TurnOversampling(canvas, on: false);
        global::Avalonia.Media.Color[,] off = canvas.PixelsIn(canvas.WindowPointOf(0, 0), 500, 400);

        TurnOversampling(canvas, on: true);
        canvas.Editor.PercentZoom = 300;
        WaitForZoomFonts(canvas);
        canvas.Editor.PercentZoom = 100;
        canvas.Frame();

        DifferingPixels(off, canvas.PixelsIn(canvas.WindowPointOf(0, 0), 500, 400)).ShouldBe(0);
    });

    [Fact]
    public void AChangingZoom_DrawsFromTheBestFontKept() => OnCanvas(canvas =>
    {
        ScreenSave screen = AddTexts(canvas);
        TurnOversampling(canvas, on: true);
        canvas.Editor.PercentZoom = 200;
        WaitForZoomFonts(canvas);

        // Twice the text's own size is there, so at 400% each of its pixels covers two on screen, not four.
        canvas.Editor.PercentZoom = 400;
        // Not Frame(), whose layout pass can tick the canvas's own frame timer: one frame notices the zoom, and
        // more could already bring the font for 400%.
        canvas.Canvas.RenderFrameNow();

        foreach (string name in TextNames.Where(name => name != "Tagged"))
        {
            LettersOf(canvas, screen, name).ShouldAllBe(letter => Math.Abs(letter.FontPixelsPerScreenPixel - 0.5f) < 0.01f, name);
        }
    });

    [Fact]
    public void LoadingAProject_FreesTheZoomFonts_AndMakesThemAgain() => OnCanvas(canvas =>
    {
        ScreenSave screen = AddTexts(canvas);
        TurnOversampling(canvas, on: true);
        canvas.Editor.PercentZoom = 300;
        WaitForZoomFonts(canvas);
        canvas.Frame();
        canvas.Plugin.IsMakingZoomFonts.ShouldBeFalse();

        canvas.Plugin.CallProjectLoad(canvas.Project.Project);
        canvas.Editor.PercentZoom = 300;
        // Looked at before the next frame, which could already bring the new fonts.
        LettersOf(canvas, screen, "Wrapped").ShouldAllBe(letter => letter.FontPixelsPerScreenPixel < 0.5f);

        WaitForZoomFonts(canvas);
        LettersOf(canvas, screen, "Wrapped").ShouldAllBe(letter => Math.Abs(letter.FontPixelsPerScreenPixel - 1) < 0.01f);
    });

    // With the setting off, the canvas draws what it draws without any of this.
    [Theory]
    [InlineData(300)]
    [InlineData(150)]
    [InlineData(50)]
    public void TurnedOff_AZoomDrawsTheTextsOwnFont(int percent) => OnCanvas(canvas =>
    {
        AddTexts(canvas);
        TurnOversampling(canvas, on: false);
        canvas.Editor.PercentZoom = percent;
        global::Avalonia.Media.Color[,] off = canvas.PixelsIn(canvas.WindowPointOf(0, 0), 600, 500);
        SpriteRenderer spriteRenderer = Renderer.Self.SpriteRenderer;
        IGlyphFontSource? source = spriteRenderer.GlyphFontSource;
        source.ShouldNotBeNull();
        global::Avalonia.Media.Color[,] without;
        try
        {
            spriteRenderer.GlyphFontSource = null;
            without = canvas.PixelsIn(canvas.WindowPointOf(0, 0), 600, 500);
        }
        finally
        {
            spriteRenderer.GlyphFontSource = source;
        }

        DifferingPixels(off, without).ShouldBe(0);

        TurnOversampling(canvas, on: true);
        WaitForZoomFonts(canvas);
        DifferingPixels(off, canvas.PixelsIn(canvas.WindowPointOf(0, 0), 600, 500)).ShouldBeGreaterThan(500);
    });

    // The canvas text scale works like a font size (#9431), as in a game, but the project gets no font of that size.
    [Fact]
    public void TextScale_ShowsTheTextOfThatFontSize_AndWritesNoFont() => OnCanvas(canvas =>
    {
        ScreenSave screen = AddTexts(canvas);
        TurnOversampling(canvas, on: true);
        Layout atOne = LayoutOf(canvas, screen, "Wrapped");
        string fontCache = HashFontCache(canvas);
        Layout[] scaled;
        string writtenLog;
        List<string> errors = new List<string>();
        CustomSetPropertyOnRenderable.PropertyAssignmentError += errors.Add;
        using (CapturedToolLog log = new CapturedToolLog())
        {
            try
            {
                canvas.Input.Click(canvas.FontScaleIncreaseButton);
                canvas.Frame();
                canvas.Editor.GlobalFontScale.ShouldBe(1.25f);
                WaitForZoomFonts(canvas);
                HashFontCache(canvas).ShouldBe(fontCache, "a scale is a view setting, so the project gets no fonts for it");
                scaled = TextNames.Select(name => LayoutOf(canvas, screen, name)).ToArray();
                foreach (string name in TextNames)
                {
                    LettersOf(canvas, screen, name).ShouldAllBe(letter => Math.Abs(letter.FontPixelsPerScreenPixel - 1) < 0.001f);
                }

                canvas.Editor.PercentZoom = 200;
                WaitForZoomFonts(canvas);
                TextNames.SelectMany(name => LayoutOf(canvas, screen, name).Lines).ShouldBe(scaled.SelectMany(layout => layout.Lines));
                LettersOf(canvas, screen, "Wrapped").ShouldAllBe(letter => Math.Abs(letter.FontPixelsPerScreenPixel - 1) < 0.01f);
                HashFontCache(canvas).ShouldBe(fontCache);
            }
            finally
            {
                canvas.Editor.PercentZoom = 100;
                canvas.Editor.GlobalFontScale = 1;
                canvas.Frame();
                CustomSetPropertyOnRenderable.PropertyAssignmentError -= errors.Add;
            }
            writtenLog = string.Join("\n", log.Lines("scalefont."));
        }
        errors.ShouldBeEmpty("because a scaled size that is not in the FontCache (KNI finds out by opening the file) is not an error");
        writtenLog.ShouldContain("scalefont.made");
        writtenLog.ShouldNotContain("scalefont.failed");
        ShouldBeSame(LayoutOf(canvas, screen, "Wrapped"), atOne);

        // The same texts with a 1.25 times larger FontSize.
        foreach (string name in TextNames)
        {
            float fontSize = name == "AutoSized" ? 20 : 18;
            screen.DefaultState!.SetValue($"{name}.FontSize", fontSize * 1.25f, "float");
        }
        screen.DefaultState!.SetValue("Tagged.Text", "Plain [IsBold=true]bold words[/IsBold] and [FontSize=32.5]larger[/FontSize] ones that wrap", "string");
        canvas.Wireframe.RefreshAll(forceLayout: true);
        canvas.Frame();
        for (int i = 0; i < TextNames.Length; i++)
        {
            ShouldBeSame(scaled[i], LayoutOf(canvas, screen, TextNames[i]));
        }

        static void ShouldBeSame(Layout actual, Layout expected)
        {
            actual.Lines.ShouldBe(expected.Lines);
            (actual with { Lines = expected.Lines }).ShouldBe(expected);
        }
    });

    [Fact]
    public void TextScale_WithABmFontProject_StretchesTheText() => OnCanvas(canvas =>
    {
        Assert.SkipUnless(FontGeneratorResolver.Resolve(FontGeneratorType.BmFont) == FontGeneratorType.BmFont, "bmfont.exe runs only on Windows.");
        ScreenSave screen = AddTexts(canvas);
        canvas.Project.Project.FontGenerator = FontGeneratorType.BmFont;
        canvas.Wireframe.RefreshAll(forceLayout: true);
        canvas.Frame();
        string fontCache = HashFontCache(canvas);
        float lineHeight = LineHeight();
        try
        {
            canvas.Editor.GlobalFontScale = 1.5f;
            canvas.Frame();

            LineHeight().ShouldBe(lineHeight * 1.5f, tolerance: 0.01f);
            HashFontCache(canvas).ShouldBe(fontCache);
        }
        finally
        {
            canvas.Editor.GlobalFontScale = 1;
        }

        float LineHeight()
        {
            Layout layout = LayoutOf(canvas, screen, "AutoSized");
            return layout.TextHeight / layout.Lines.Length;
        }
    });

    [Fact]
    public void WithABmFontProject_TheSettingChangesNothing() => OnCanvas(canvas =>
    {
        AddTexts(canvas);
        canvas.Project.Project.FontGenerator = FontGeneratorType.BmFont;
        TurnOversampling(canvas, on: false);
        canvas.Editor.PercentZoom = 300;
        global::Avalonia.Media.Color[,] off = canvas.PixelsIn(canvas.WindowPointOf(0, 0), 600, 500);

        TurnOversampling(canvas, on: true);
        WaitForZoomFonts(canvas);
        DifferingPixels(off, canvas.PixelsIn(canvas.WindowPointOf(0, 0), 600, 500)).ShouldBe(0);

        // The saved value takes effect again with KernSmith.
        canvas.Project.Project.FontGenerator = FontGeneratorType.KernSmith;
        WaitForZoomFonts(canvas);
        DifferingPixels(off, canvas.PixelsIn(canvas.WindowPointOf(0, 0), 600, 500)).ShouldBeGreaterThan(500);
    });

    [Fact]
    public void TickingTheSetting_SavesIt_AndMakesTextFromAFontFileSharp() => OnCanvas(canvas =>
    {
        ScreenSave screen = OpenProjectWithAFontFile(canvas, FontGeneratorType.KernSmith);
        canvas.Editor.PercentZoom = 800;
        WaitForZoomFonts(canvas);
        LettersOf(canvas, screen, "FromFile").ShouldAllBe(letter => letter.FontPixelsPerScreenPixel < 0.2f);

        string fonts = HashFontCache(canvas);

        TickOversampling(canvas);

        HashFontCache(canvas).ShouldBe(fonts, "ticking makes no font files again");
        canvas.Project.Project.UseFontOversampling.ShouldBeTrue();
        GumProjectSave.Load(canvas.Project.ProjectFilePath).UseFontOversampling.ShouldBeTrue("the saved file has it");
        WaitForZoomFonts(canvas);
        LettersOf(canvas, screen, "FromFile").ShouldAllBe(letter => Math.Abs(letter.FontPixelsPerScreenPixel - 1) < 0.01f);
    });

    // A font the old generator just failed on has to be made by the new one, or its text shows the default font,
    // which cannot be made larger.
    [Fact]
    public void SwitchingToKernSmith_MakesAFontThatJustFailed_SoItsTextGetsSharp() => OnCanvas(canvas =>
    {
        NoOpFontFileGenerator fonts = (NoOpFontFileGenerator)TestAppBuilder.Services.GetRequiredService<IFontFileGenerator>();
        IFontFileGenerator? kernSmith = fonts.Real;
        fonts.Real = new FailingFontFileGenerator();
        ScreenSave screen = OpenProjectWithAFontFile(canvas, FontGeneratorType.BmFont);
        fonts.Real = kernSmith;

        InSettings(canvas, "Fonts", window =>
        {
            OversamplingCheckBox(window).IsEffectivelyEnabled.ShouldBeFalse();
            PickGenerator(window, "KernSmith");
            OversamplingCheckBox(window).IsEffectivelyEnabled.ShouldBeTrue("editable at once, on the same page");
            string font = Path.Combine(canvas.Project.ProjectFolder, TextOfFontFile(canvas, screen));
            Stopwatch waited = Stopwatch.StartNew();
            while (!File.Exists(font))
            {
                waited.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(10), $"{font} was never made");
                Thread.Sleep(5);
                Dispatcher.UIThread.RunJobs();
            }
        });
        TickOversampling(canvas);
        canvas.Editor.PercentZoom = 800;
        WaitForZoomFonts(canvas);

        LettersOf(canvas, screen, "FromFile").ShouldAllBe(letter => Math.Abs(letter.FontPixelsPerScreenPixel - 1) < 0.01f);
    });

    [Fact]
    public void AMissingFontFile_AddedLater_IsUsedOnTheCanvas_AndGetsSharp() => OnCanvas(canvas =>
    {
        NoOpFontFileGenerator fonts = (NoOpFontFileGenerator)TestAppBuilder.Services.GetRequiredService<IFontFileGenerator>();
        ScreenSave screen = OpenProjectWithAFontFile(canvas, FontGeneratorType.KernSmith, isFontFileThere: false);
        canvas.Wireframe.RefreshAll(forceLayout: true, forceReloadTextures: true);
        TextOf(canvas, screen, "FromFile").BitmapFont.ShouldBe(Text.DefaultBitmapFont);
        int requestsBefore = fonts.RequestedFntPaths().Count;
        for (int i = 0; i < 20; i++)
        {
            canvas.Wireframe.RefreshAll(forceLayout: true, forceReloadTextures: true);
            canvas.Frame();
        }
        fonts.RequestedFntPaths().Count.ShouldBe(requestsBefore, "a font that keeps failing is not tried again");

        TestAppBuilder.Services.GetRequiredService<FileChangeReactionLogic>().ReactToFileChanged(new FilePath(AddFontFile(canvas)));

        TextOf(canvas, screen, "FromFile").BitmapFont.ShouldNotBe(Text.DefaultBitmapFont);
        TurnOversampling(canvas, on: true);
        canvas.Editor.PercentZoom = 800;
        WaitForZoomFonts(canvas);
        LettersOf(canvas, screen, "FromFile").ShouldAllBe(letter => Math.Abs(letter.FontPixelsPerScreenPixel - 1) < 0.01f);
    });

    // The folder of a project can have changed while it was closed.
    [Fact]
    public void AMissingFontFile_AddedWhileTheProjectWasClosed_IsUsedWhenItOpensAgain() => OnCanvas(canvas =>
    {
        OpenProjectWithAFontFile(canvas, FontGeneratorType.KernSmith, isFontFileThere: false);
        AddFontFile(canvas);

        canvas.Project.SaveAndReload();
        ScreenSave screen = canvas.Project.Project.Screens.Single(item => item.Name == "FontFile");
        canvas.Project.SelectedState.SelectedElement = screen;
        canvas.Frame();

        TextOf(canvas, screen, "FromFile").BitmapFont.ShouldNotBe(Text.DefaultBitmapFont);
    });

    [Fact]
    public void TheLog_NamesTheProjectThatOpens_AndTheTextWithAMissingFontFile()
    {
        Assert.SkipUnless(ToolLog.IsEnabled, "The canvas only has a log in Debug builds.");
        OnCanvas(canvas =>
        {
            using CapturedToolLog log = new CapturedToolLog();
            OpenProjectWithAFontFile(canvas, FontGeneratorType.KernSmith, isFontFileThere: false);
            string opened = $"project.open {canvas.Project.Project.FullFileName}: zoomed text is not made sharp, the project setting UseFontOversampling is off";
            log.Lines("project.open").ShouldBe(new[] { opened });
            canvas.Project.SaveAndReload();
            log.Lines("project.open").ShouldBe(new[] { opened, opened }, "also when nothing changed");

            canvas.Project.SelectedState.SelectedElement = canvas.Project.Project.Screens.Single(item => item.Name == "FontFile");
            TurnOversampling(canvas, on: true);
            canvas.Editor.PercentZoom = 800;
            WaitForZoomFonts(canvas);

            string line = log.Lines("zoomfont.nosource").ShouldHaveSingleItem();
            line.ShouldContain("\"FromFile\"");
            line.Replace('\\', '/').ShouldContain(canvas.Project.ProjectFolder.Replace('\\', '/') + "/Fonts/" + FontFileName);
            line.ShouldContain("does not exist");
            line.ShouldNotContain("Resolution", Case.Sensitive, "never what the user typed");
            log.Lines("font.output").ShouldContain(output => output.Contains("Error creating font"));
        });
    }

    // Nothing but the canvas's own frame timer draws here, as when a user only looks at the canvas behind Settings.
    [Theory]
    [InlineData(200)]
    [InlineData(800)]
    public void Toggling_AlwaysSwitchesBetweenSharpAndBlocky_WithoutTouchingTheCanvas(int percent) => OnCanvas(canvas =>
    {
        ScreenSave screen = OpenProjectWithAFontFile(canvas, FontGeneratorType.KernSmith);
        ScreenSave other = canvas.Project.AddScreen("Other");
        canvas.Project.SelectedState.SelectedElement = screen;
        canvas.Editor.PercentZoom = percent;
        TickUntilIdle(canvas);
        global::Avalonia.Media.Color[,] off = Shown(canvas);
        global::Avalonia.Media.Color[,] on = off;

        InSettings(canvas, "Fonts", window =>
        {
            Toggle();
            TickUntilIdle(canvas);
            on = Shown(canvas);
            DifferingPixels(off, on).ShouldBeGreaterThan(200);
            LettersOf(canvas, screen, "FromFile").ShouldAllBe(letter => Math.Abs(letter.FontPixelsPerScreenPixel - 1) < 0.01f);

            for (int i = 0; i < 2; i++)
            {
                Toggle();
                ShouldShow(off, $"off, time {i}");
                Toggle();
                ShouldShow(on, $"on, time {i}");
            }

            // The fonts are never finished in between.
            Toggle(times: 5);
            ShouldShow(off, "off after 5 quick clicks");
            Toggle(times: 5);
            ShouldShow(on, "on after 5 quick clicks");
            Toggle();
            for (int i = 0; i < 4; i++)
            {
                Toggle();
                canvas.Canvas.HandleRenderFrame();
            }
            ShouldShow(off, "off while fonts were being made");
            Toggle();
            ShouldShow(on, "on again");

            PickGenerator(window, "BmFont");
            ShouldShow(off, "on with BMFont");
            PickGenerator(window, "KernSmith");
            ShouldShow(on, "back to KernSmith");

            void Toggle(int times = 1)
            {
                for (int i = 0; i < times; i++)
                {
                    window.Click(OversamplingCheckBox(window));
                }
            }
        });

        LeaveAndReturn();
        ShouldShow(on, "on, after another zoom and another screen");
        TickOversampling(canvas);
        ShouldShow(off, "off, after another zoom and another screen");
        LeaveAndReturn();
        ShouldShow(off, "still off, after another zoom and another screen");
        TickOversampling(canvas);
        ShouldShow(on, "on at the end");

        void LeaveAndReturn()
        {
            canvas.Editor.PercentZoom = 400;
            TickUntilIdle(canvas);
            canvas.Project.SelectedState.SelectedElement = other;
            TickUntilIdle(canvas);
            canvas.Project.SelectedState.SelectedElement = screen;
            canvas.Editor.PercentZoom = percent;
        }

        void ShouldShow(global::Avalonia.Media.Color[,] expected, string when)
        {
            Stopwatch waited = Stopwatch.StartNew();
            do
            {
                TickUntilIdle(canvas);
            }
            while (DifferingPixels(expected, Shown(canvas)) > 0 && waited.Elapsed < TimeSpan.FromSeconds(10));
            DifferingPixels(expected, Shown(canvas)).ShouldBe(0, when);
        }
    });

    #region Helpers

    // What is on screen, without drawing the canvas again.
    private static global::Avalonia.Media.Color[,] Shown(CanvasHarness canvas) =>
        canvas.Input.PixelsIn(canvas.WindowPointOf(0, 0), 600, 400);

    // The canvas's timer ticks, each of which draws only when the canvas knows it has to.
    private static void TickUntilIdle(CanvasHarness canvas)
    {
        Stopwatch waited = Stopwatch.StartNew();
        for (int ticks = 0; ticks < 5 || canvas.Plugin.IsMakingZoomFonts; ticks++)
        {
            waited.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(20), "the zoom's fonts were never finished");
            Dispatcher.UIThread.RunJobs();
            canvas.Canvas.HandleRenderFrame();
            Thread.Sleep(5);
        }
    }

    private static void PickGenerator(DialogWindowDriver window, string name)
    {
        ComboBox generator = window.FindAll<ComboBox>().Single(box => box.Items.Any(item => item?.ToString() == name));
        generator.SelectedItem = generator.Items.Single(item => item?.ToString() == name);
        window.Layout();
    }

    private sealed class FailingFontFileGenerator : IFontFileGenerator
    {
        public bool RequiresSizeEstimation => false;

        public Task<ToolsUtilities.GeneralResponse> GenerateFont(BmfcSave bmfcSave, string outputFntPath, bool createTask) =>
            Task.FromResult(ToolsUtilities.GeneralResponse.UnsuccessfulWith("this generator cannot make it"));
    }

    // Saved and opened again, so the Settings pages show it as they do a user's project.
    private static ScreenSave OpenProjectWithAFontFile(CanvasHarness canvas, FontGeneratorType generator, bool isFontFileThere = true)
    {
        if (isFontFileThere)
        {
            AddFontFile(canvas);
        }
        ScreenSave screen = canvas.Project.AddScreen("FontFile");
        canvas.AddInstance(screen, "FromFile", "Text", 10, 10);
        screen.DefaultState!.SetValue("FromFile.Text", "Resolution", "string");
        screen.DefaultState!.SetValue("FromFile.Font", "Fonts/" + FontFileName, "string");
        canvas.Project.Project.FontGenerator = generator;
        canvas.Project.Project.UseFontOversampling = false;
        canvas.Project.SaveAndReload();
        canvas.Tree.TreeManager.RefreshUi();
        ScreenSave reloaded = canvas.Project.Project.Screens.Single(item => item.Name == "FontFile");
        canvas.Project.SelectedState.SelectedElement = reloaded;
        canvas.Frame();
        return reloaded;
    }

    private const string FontFileName = "LiberationSans-Regular.ttf";

    private static string AddFontFile(CanvasHarness canvas)
    {
        string fontFolder = Path.Combine(canvas.Project.ProjectFolder, "Fonts");
        Directory.CreateDirectory(fontFolder);
        string fontFile = Path.Combine(fontFolder, FontFileName);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Fonts", FontFileName), fontFile);
        return fontFile;
    }

    private static string TextOfFontFile(CanvasHarness canvas, ScreenSave screen)
    {
        Gum.GueDeriving.TextRuntime text = (Gum.GueDeriving.TextRuntime)RepresentationOf(canvas, screen, "FromFile");
        return text.GetFontCacheFileName(text.Font);
    }

    private static void TickOversampling(CanvasHarness canvas) => InSettings(canvas, "Fonts", window =>
        window.Click(OversamplingCheckBox(window)));

    private static CheckBox OversamplingCheckBox(DialogWindowDriver window) =>
        window.Find<CheckBox>(box => (box.Content as string ?? (box.Content as TextBlock)?.Text) == "Use font oversampling");

    // Opens Edit > Settings..., goes to a page of the project and closes the window after the work.
    private static void InSettings(CanvasHarness canvas, string page, Action<DialogWindowDriver> work)
    {
        canvas.Tree.Dialogs.AnswerNextInWindow<SettingsDialogViewModel>(window =>
        {
            window.Layout();
            window.Click(window.FindAll<ListBoxItem>().First(item => item.DataContext is SettingsNavigationEntry { Page: { } entry }
                && entry.Title == page && entry.Section == SettingsSection.Project));
            work(window);
            window.ClickButton("Close");
        });
        canvas.Tree.PickMainMenu("Edit", "Settings...");
    }

    internal static ScreenSave AddTexts(CanvasHarness canvas)
    {
        ScreenSave screen = canvas.Project.AddScreen("Texts");
        canvas.Project.SelectedState.SelectedElement = screen;
        const string sentence = "The quick brown fox jumps over the lazy dog, then naps.";
        Add("Wrapped", 10, 10, 150, sentence);
        Add("Centered", 180, 10, 150, sentence, "HorizontalAlignment", HorizontalAlignment.Center, "HorizontalAlignment");
        Add("Right", 340, 10, 150, sentence, "HorizontalAlignment", HorizontalAlignment.Right, "HorizontalAlignment");
        Add("AutoSized", 10, 160, null, "Fits its text\nTwo lines", "FontSize", 20, "int");
        Add("Tagged", 180, 160, 150, "Plain [IsBold=true]bold words[/IsBold] and [FontSize=26]larger[/FontSize] ones that wrap");
        Add("Shadowed", 340, 160, 150, "Shadow and wrap", "HasDropshadow", true, "bool");
        canvas.Tree.SaveAll();
        canvas.Wireframe.RefreshAll(forceLayout: true, forceReloadTextures: true);
        canvas.Frame();
        return screen;

        void Add(string name, float x, float y, float? width, string text, string? variable = null, object? value = null, string? type = null)
        {
            canvas.AddInstance(screen, name, "Text", x, y);
            StateSave state = screen.DefaultState!;
            if (width != null)
            {
                state.SetValue($"{name}.WidthUnits", DimensionUnitType.Absolute, nameof(DimensionUnitType));
                state.SetValue($"{name}.Width", width.Value, "float");
            }
            state.SetValue($"{name}.Text", text, "string");
            state.SetValue($"{name}.Font", "Arial", "string");
            if (variable != null)
            {
                state.SetValue($"{name}.{variable}", value, type!);
            }
        }
    }

    internal static void TurnOversampling(CanvasHarness canvas, bool on)
    {
        canvas.Project.Project.UseFontOversampling = on;
        canvas.Frame();
    }

    internal static void WaitForZoomFonts(CanvasHarness canvas)
    {
        // The frame after a zoom notices it, and the frame after a build draws with it.
        canvas.Frame();
        canvas.Frame();
        Stopwatch waited = Stopwatch.StartNew();
        while (canvas.Plugin.IsMakingZoomFonts)
        {
            waited.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(20), "the zoom's fonts were never finished");
            Thread.Sleep(5);
            canvas.Frame();
        }
        canvas.Frame();
    }

    private static Text TextOf(CanvasHarness canvas, ScreenSave screen, string name) =>
        (Text)RepresentationOf(canvas, screen, name).RenderableComponent!;

    private static GraphicalUiElement RepresentationOf(CanvasHarness canvas, ScreenSave screen, string name) =>
        canvas.Wireframe.GetRepresentation(screen.GetInstance(name)!)
            ?? throw new InvalidOperationException($"{name} is not on the canvas.");

    private static Layout LayoutOf(CanvasHarness canvas, ScreenSave screen, string name)
    {
        GraphicalUiElement shown = RepresentationOf(canvas, screen, name);
        Text text = TextOf(canvas, screen, name);
        return new Layout(text.WrappedText.ToArray(), shown.AbsoluteX, shown.AbsoluteY, shown.AbsoluteWidth, shown.AbsoluteHeight,
            text.WrappedTextWidth, text.WrappedTextHeight);
    }

    private static List<Letter> LettersOf(CanvasHarness canvas, ScreenSave screen, string name)
    {
        SpriteRenderer spriteRenderer = Renderer.Self.SpriteRenderer;
        Text text = TextOf(canvas, screen, name);
        List<Letter> letters = new List<Letter>();
        float zoom = canvas.Camera.Zoom;
        spriteRenderer.DrawObserver = (position, scale, source) =>
        {
            // Drawn without a larger font, a space is an empty letter; with one it is not drawn.
            if (source!.Value.Width == 0)
            {
                return;
            }
            letters.Add(new Letter(' ', position.X + source.Value.Width * scale.X / 2, position.Y + source.Value.Height * scale.Y, 1 / (scale.X * zoom)));
        };
        try
        {
            text.DrawCharacterByCharacterForTests(spriteRenderer);
        }
        finally
        {
            spriteRenderer.DrawObserver = null;
        }
        // Every visible character is drawn, a second time for a shadow.
        string characters = string.Concat(string.Concat(text.WrappedText).Where(character => !char.IsWhiteSpace(character)));
        (letters.Count % characters.Length).ShouldBe(0, $"{letters.Count} draws for \"{characters}\"");
        return letters.Select((letter, index) => letter with { Character = characters[index % characters.Length] }).ToList();
    }

    private static string HashFontCache(CanvasHarness canvas)
    {
        string folder = Path.Combine(Path.GetDirectoryName(canvas.Project.ProjectFilePath)!, "FontCache");
        string[] files = Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal).ToArray();
        files.ShouldNotBeEmpty();
        return string.Join("\n", files.Select(file => file + " " + Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)))));
    }

    private static int DifferingPixels(global::Avalonia.Media.Color[,] first, global::Avalonia.Media.Color[,] second) =>
        first.Cast<global::Avalonia.Media.Color>().Zip(second.Cast<global::Avalonia.Media.Color>()).Count(pair => pair.First != pair.Second);

    internal static void OnCanvas(Action<CanvasHarness> scenario)
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            NoOpFontFileGenerator fonts = (NoOpFontFileGenerator)TestAppBuilder.Services.GetRequiredService<IFontFileGenerator>();
            fonts.Real = new KernSmithFileGenerator();
            try
            {
                using CanvasHarness canvas = new CanvasHarness();
                canvas.Project.Project.FontGenerator = FontGeneratorType.KernSmith;
                scenario(canvas);
                canvas.Project.Project.UseFontOversampling = false;
                canvas.Frame();
            }
            finally
            {
                fonts.Real = null;
            }
        });
    }

    #endregion
}
