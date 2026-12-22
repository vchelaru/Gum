using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Fonts;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;

namespace Gum.Plugins.InternalPlugins.EditorTab.Services;

/// <summary>
/// Keeps, in memory only, the fonts the canvas draws zoomed text with (#9456). Once a zoom has held still, the
/// fonts of the text on screen are made at their exact size on background tasks. Until one is ready, and while the
/// zoom is changing, its text uses the smallest kept font that is big enough, or the largest one when none is.
/// Text is never laid out with these fonts, see <see cref="IGlyphFontSource"/>.
/// Everything but the rasterizing runs on the UI thread.
/// </summary>
internal sealed class CanvasZoomFontCache : IGlyphFontSource
{
    /// <summary>How long the zoom must hold still before fonts are made for it; the same wait as in a game.</summary>
    internal static readonly TimeSpan SettleDelay = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// The largest size made, in pixels: Latin-1 at 192 fits one 2048x2048 page (16 MB), at 256 it takes 64 MB.
    /// Text that would need more is enlarged from this size.
    /// </summary>
    internal const float MaxFontSize = 192;

    /// <summary>Texture bytes copied to the graphics device per frame, at about 1 ms per MB. One font always goes through.</summary>
    internal const long UploadBytesPerFrame = 8L * 1024 * 1024;

    /// <summary>Texture bytes kept before the least recently drawn fonts are let go.</summary>
    internal const long DefaultMaxBytes = 512L * 1024 * 1024;

    private sealed class KeptFont
    {
        public BitmapFont Font = null!;
        public float Size;
        public long Bytes;
        public long LastDrawnFrame;
    }

    private sealed class Job
    {
        public Style Style = null!;
        public float Size;
        public BmfcSave Bmfc = null!;
        public Task<RasterizedCanvasFont>? Work;
        public long LastRequestedFrame;
    }

    // Everything that shares its letters at a given size.
    private sealed class Style
    {
        public string? FontFile;
        public readonly List<KeptFont> Fonts = new List<KeptFont>();
        public readonly HashSet<float> FailedSizes = new HashSet<float>();
    }

    // What the canvas knows about one of the texts' own fonts.
    private sealed class TextFont
    {
        public Style Style = null!;
        public BmfcSave Source = null!;
        public float Size;
        public int Generation;
    }

    private readonly ICanvasFontMaker _maker;
    private readonly TimeProvider _timeProvider;
    private readonly Action<string> _reportError;
    private readonly long _maxBytes;
    private readonly int _maxWorkers;
    private readonly Dictionary<string, Style> _styles;
    private readonly List<Job> _jobs;
    private readonly ConditionalWeakTable<BitmapFont, TextFont> _textFonts;
    private readonly ConditionalWeakTable<BitmapFont, BitmapFont> _shadowOwners;

    private bool _isEnabled;
    private bool _usesWholeFontSizes;
    // Raised when kept fonts are dropped as a whole, so texts' fonts find their style again.
    private int _generation;
    private long _frame;
    private float _zoom;
    private bool _isSettled;
    private long _zoomChangedAt;

    public CanvasZoomFontCache(ICanvasFontMaker maker, TimeProvider timeProvider, Action<string> reportError,
        long maxBytes = DefaultMaxBytes, int? maxWorkers = null)
    {
        _maker = maker;
        _timeProvider = timeProvider;
        _reportError = reportError;
        _maxBytes = maxBytes;
        _maxWorkers = maxWorkers ?? Math.Clamp(Environment.ProcessorCount / 2, 2, 4);
        _styles = new Dictionary<string, Style>();
        _jobs = new List<Job>();
        _textFonts = new ConditionalWeakTable<BitmapFont, TextFont>();
        _shadowOwners = new ConditionalWeakTable<BitmapFont, BitmapFont>();
        Sources = new ConditionalWeakTable<BitmapFont, BmfcSave>();
        _isSettled = true;
    }

    /// <summary>What each font a text uses was made from. A font without an entry is drawn as it is.</summary>
    public ConditionalWeakTable<BitmapFont, BmfcSave> Sources { get; }

    /// <summary>Whether the canvas has to keep drawing: a zoom has not settled yet, or fonts are being made.</summary>
    public bool IsBusy => _isEnabled && (!_isSettled || _jobs.Count > 0);

    /// <summary>Texture bytes of the fonts kept now.</summary>
    public long KeptBytes => _styles.Values.Sum(style => style.Fonts.Sum(font => font.Bytes));

    /// <summary>Follows the project. A change frees every kept font.</summary>
    /// <param name="isEnabled">Whether zoomed text is drawn from larger or smaller fonts.</param>
    /// <param name="usesWholeFontSizes">Whether the project's own fonts are made by bmfont.exe, which rounds sizes.</param>
    public void Configure(bool isEnabled, bool usesWholeFontSizes)
    {
        if (_isEnabled == isEnabled && _usesWholeFontSizes == usesWholeFontSizes)
        {
            return;
        }
        _isEnabled = isEnabled;
        _usesWholeFontSizes = usesWholeFontSizes;
        Clear();
    }

    /// <summary>Frees every kept font and forgets the work under way.</summary>
    public void Clear()
    {
        foreach (Style style in _styles.Values)
        {
            DisposeFonts(style);
        }
        _styles.Clear();
        _jobs.Clear();
        _generation++;
    }

    /// <summary>Drops the fonts made from <paramref name="fontFile"/>, which changed on disk, so they are made again.</summary>
    public void ForgetFontFile(ToolsUtilities.FilePath fontFile)
    {
        foreach (string key in _styles.Where(pair => pair.Value.FontFile is { } file && fontFile == new ToolsUtilities.FilePath(file))
            .Select(pair => pair.Key).ToArray())
        {
            Style style = _styles[key];
            DisposeFonts(style);
            _styles.Remove(key);
            _jobs.RemoveAll(job => job.Style == style);
            _generation++;
        }
    }

    /// <summary>
    /// Runs once per canvas frame, before it draws: notices zoom changes, drops work no text needs anymore, takes in
    /// finished fonts and starts waiting ones.
    /// </summary>
    public void Update(float zoom)
    {
        if (!_isEnabled)
        {
            return;
        }

        if (zoom != _zoom)
        {
            // The first zoom seen is not a change.
            _isSettled = _zoom == 0;
            _zoom = zoom;
            _zoomChangedAt = _timeProvider.GetTimestamp();
            _jobs.RemoveAll(job => job.Work == null);
        }
        else if (!_isSettled && _timeProvider.GetElapsedTime(_zoomChangedAt) >= SettleDelay)
        {
            _isSettled = true;
        }

        // Also dropped: work for text that is no longer on screen.
        _jobs.RemoveAll(job => job.Work == null && job.LastRequestedFrame < _frame);

        UploadFinished();
        StartWaiting();
        Evict();
        _frame++;
    }

    /// <inheritdoc/>
    public BitmapFont? GetGlyphFont(BitmapFont font, float zoom, out float sizeRatio)
    {
        sizeRatio = 1;
        if (!_isEnabled || Math.Abs(zoom - 1) < 1e-4f)
        {
            return null;
        }

        bool isShadow = _shadowOwners.TryGetValue(font, out BitmapFont? owner);
        TextFont? textFont = GetTextFont(owner ?? font);
        if (textFont == null)
        {
            return font;
        }

        float needed = Math.Max(1, Math.Min(textFont.Size * zoom, Math.Max(MaxFontSize, textFont.Size)));
        KeptFont? best = FindBest(textFont, needed);
        float bestSize = best?.Size ?? textFont.Size;
        if (!IsSameSize(bestSize, needed) && _isSettled && zoom == _zoom)
        {
            Request(textFont, needed);
        }
        if (best == null)
        {
            return font;
        }
        best.LastDrawnFrame = _frame;
        BitmapFont? result = isShadow ? best.Font.ShadowFont : best.Font;
        if (result == null)
        {
            return font;
        }
        sizeRatio = best.Size / textFont.Size;
        return result;
    }

    private TextFont? GetTextFont(BitmapFont font)
    {
        if (_textFonts.TryGetValue(font, out TextFont? known) && known.Generation == _generation)
        {
            return known;
        }
        if (!Sources.TryGetValue(font, out BmfcSave? source))
        {
            return null;
        }

        float size = _usesWholeFontSizes ? BmfcSave.GetGdiRoundedFontSize(source.FontSize) : source.FontSize;
        if (size <= 0)
        {
            return null;
        }
        // Outline and blur grow with the zoom, so texts of different sizes share letters only without them.
        bool isSizeSpecific = source.OutlineThickness != 0 || (source.HasDropshadow && source.DropshadowBlur != 0);
        string key = string.Join("|", source.FontFile, source.FontName, source.IsBold, source.IsItalic, source.UseSmoothing,
            source.OutlineThickness, source.HasDropshadow, source.HasDropshadow ? source.DropshadowBlur : 0,
            source.Ranges, source.SpacingHorizontal, source.SpacingVertical, isSizeSpecific ? size : 0);
        if (!_styles.TryGetValue(key, out Style? style))
        {
            style = new Style { FontFile = string.IsNullOrEmpty(source.FontFile) ? null : source.FontFile };
            _styles[key] = style;
        }
        TextFont textFont = new TextFont { Style = style, Source = source, Size = size, Generation = _generation };
        _textFonts.AddOrUpdate(font, textFont);
        if (font.ShadowFont != null)
        {
            _shadowOwners.AddOrUpdate(font.ShadowFont, font);
        }
        return textFont;
    }

    // The kept font to draw needed with, or null when the text's own font is the best one.
    private static KeptFont? FindBest(TextFont textFont, float needed)
    {
        KeptFont? best = null;
        float bestSize = textFont.Size;
        foreach (KeptFont candidate in textFont.Style.Fonts)
        {
            bool isCandidateBigEnough = candidate.Size >= needed || IsSameSize(candidate.Size, needed);
            bool isBestBigEnough = bestSize >= needed || IsSameSize(bestSize, needed);
            bool isBetter = isCandidateBigEnough
                ? !isBestBigEnough || candidate.Size < bestSize
                : !isBestBigEnough && candidate.Size > bestSize;
            if (isBetter)
            {
                best = candidate;
                bestSize = candidate.Size;
            }
        }
        return best;
    }

    // The drawing takes letters within this of the exact size as one font pixel per screen pixel.
    private static bool IsSameSize(float first, float second) => Math.Abs(first - second) < 1e-4f * second;

    private void Request(TextFont textFont, float size)
    {
        if (textFont.Style.FailedSizes.Contains(size))
        {
            return;
        }
        Job? job = _jobs.Find(candidate => candidate.Style == textFont.Style && IsSameSize(candidate.Size, size));
        if (job == null)
        {
            job = new Job { Style = textFont.Style, Size = size, Bmfc = AtSize(textFont, size) };
            _jobs.Add(job);
        }
        job.LastRequestedFrame = _frame;
    }

    private static BmfcSave AtSize(TextFont textFont, float size)
    {
        BmfcSave source = textFont.Source;
        float ratio = size / textFont.Size;
        return new BmfcSave
        {
            FontName = source.FontName,
            FontFile = source.FontFile,
            FontSize = size,
            IsBold = source.IsBold,
            IsItalic = source.IsItalic,
            UseSmoothing = source.UseSmoothing,
            OutlineThickness = source.OutlineThickness == 0 ? 0 : Math.Max(1, (int)MathF.Round(source.OutlineThickness * ratio)),
            HasDropshadow = source.HasDropshadow,
            DropshadowBlur = source.DropshadowBlur * ratio,
            Ranges = source.Ranges,
            SpacingHorizontal = source.SpacingHorizontal,
            SpacingVertical = source.SpacingVertical,
        };
    }

    private void UploadFinished()
    {
        long uploaded = 0;
        foreach (Job job in _jobs.Where(job => job.Work is { IsCompleted: true }).OrderBy(job => job.Size).ToArray())
        {
            if (!job.Work!.IsCompletedSuccessfully)
            {
                Fail(job, job.Work.Exception?.InnerException);
                continue;
            }

            RasterizedCanvasFont rasterized = job.Work.Result;
            long bytes = rasterized.Pages.Sum(page => page.Pixels.LongLength);
            if (uploaded > 0 && uploaded + bytes > UploadBytesPerFrame)
            {
                return;
            }
            uploaded += bytes;
            _jobs.Remove(job);
            job.Style.Fonts.Add(new KeptFont
            {
                Font = _maker.Upload(rasterized),
                Size = job.Size,
                Bytes = bytes,
                LastDrawnFrame = _frame,
            });
        }
    }

    // The text keeps the font it has. Asking again would fail the same way until the font changes.
    private void Fail(Job job, Exception? exception)
    {
        _jobs.Remove(job);
        job.Style.FailedSizes.Add(job.Size);
        _reportError($"Could not make the font \"{job.Bmfc.FontName}\" at size {job.Size} for the zoomed canvas: {exception?.Message}");
    }

    private void StartWaiting()
    {
        int running = _jobs.Count(job => job.Work is { IsCompleted: false });
        foreach (Job job in _jobs.Where(job => job.Work == null))
        {
            if (running >= _maxWorkers)
            {
                return;
            }
            job.Work = _maker.Rasterize(job.Bmfc);
            running++;
        }
    }

    // Fonts the last frame drew stay whatever they take, or the canvas would make them again every frame.
    private void Evict()
    {
        long bytes = KeptBytes;
        while (bytes > _maxBytes)
        {
            (Style Style, KeptFont Font) oldest = _styles.Values
                .SelectMany(style => style.Fonts.Select(font => (Style: style, Font: font)))
                .Where(pair => pair.Font.LastDrawnFrame < _frame)
                .OrderBy(pair => pair.Font.LastDrawnFrame)
                .FirstOrDefault();
            if (oldest.Font == null)
            {
                return;
            }
            oldest.Style.Fonts.Remove(oldest.Font);
            // Nothing holds these between frames: a text asks for its glyph font each time it draws.
            oldest.Font.Font.Dispose();
            bytes -= oldest.Font.Bytes;
        }
    }

    private static void DisposeFonts(Style style)
    {
        foreach (KeptFont kept in style.Fonts)
        {
            kept.Font.Dispose();
        }
        style.Fonts.Clear();
    }
}
