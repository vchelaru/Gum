using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Fonts;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Gum.DataTypes;
using Gum.Diagnostics;

namespace Gum.Plugins.InternalPlugins.EditorTab.Services;

/// <summary>
/// Keeps, in memory only, the fonts the canvas draws zoomed text with (#9456). Once a zoom has held still, the
/// fonts of the text on screen are made at their exact size on background tasks. Until one is ready, and while the
/// zoom is changing, its text uses the smallest kept font that is big enough, or the largest one when none is,
/// passing over fonts that lack too many of its letters.
/// A font holds only the characters its texts have shown. One it lacks is drawn from the text's own font until the
/// larger font has been made again with it.
/// Text is never laid out with these fonts, see <see cref="IGlyphFontSource"/>.
/// Everything but the rasterizing runs on the UI thread.
/// </summary>
internal sealed class CanvasZoomFontCache : IGlyphFontSource
{
    /// <summary>How long the zoom must hold still before fonts are made for it; the same wait as in a game.</summary>
    internal static readonly TimeSpan SettleDelay = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// The largest size made, in pixels. Past it, memory grows with the square of the size for little visible gain.
    /// Text that would need more is enlarged from this size.
    /// </summary>
    internal const float MaxFontSize = 192;

    /// <summary>
    /// Texture bytes copied to the graphics device per frame, at about 1 ms per MB. A larger font takes several frames.
    /// </summary>
    internal const long UploadBytesPerFrame = 8L * 1024 * 1024;

    /// <summary>
    /// Texture bytes never exceeded. The least recently drawn fonts make room first, then text gets a smaller font or
    /// stays enlarged.
    /// </summary>
    internal const long DefaultMaxBytes = 512L * 1024 * 1024;

    // Small pages keep the memory close to what the letters need. Only a letter too big for one gets a larger page.
    private const int PageSize = 2048;
    private const int LargePageSize = 8192;
    private const float MaxFontSizeForPageSize = 512;

    private sealed class KeptFont
    {
        public BitmapFont Font = null!;
        public float Size;
        public long Bytes;
        public long LastDrawnFrame;
        // The last frame that drew it as the font a text wants, not as a stand-in for one.
        public long LastWantedFrame;
        // The characters it was made with, each with its share of the atlas.
        public Dictionary<char, float> Characters = null!;
        // Adding to it would go over the limit, so it is made again with only the characters in use.
        public bool IsOutgrown;
    }

    private sealed class Job
    {
        public Style Style = null!;
        public float Size;
        public TextFont TextFont = null!;
        // Each character with the pixels it takes in the atlas, divided by the square of the font size.
        public Dictionary<char, float> Characters = null!;
        // Null while waiting for a worker.
        public Task<RasterizedCanvasFont>? Work;
        // When the work started, a timestamp of the time provider.
        public long StartedAt;
        public ICanvasFontUpload? Upload;
        // Reserved from the start: an estimate, then what the finished pages take.
        public long Bytes;
        // The last frame with a text that wants this size.
        public long LastRequestedFrame;
    }

    // Everything but the size and the characters: texts of one style share fonts.
    private sealed class Style
    {
        public string? FontFile;
        public List<KeptFont> Fonts = new List<KeptFont>();
        // The characters that were asked for at each size that could not be made.
        public Dictionary<float, HashSet<char>> FailedSizes = new Dictionary<float, HashSet<char>>();
        // Sizes that do not fit in memory at the current zoom, with the size made instead, or 0 to make none.
        public Dictionary<float, float> LimitedSizes = new Dictionary<float, float>();

        public KeptFont? Find(float size) => Fonts.Find(font => IsSameSize(font.Size, size));

        public float GetSizeToMake(float size)
        {
            while (LimitedSizes.TryGetValue(size, out float limited))
            {
                size = limited;
            }
            return size;
        }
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

    // Null when the tool log is off.
    private readonly CanvasZoomFontLog? _log;

    private bool _isEnabled;
    private string? _whyOff;
    private bool _hasLoggedState;
    // Raised when kept fonts are dropped as a whole, so texts' fonts find their style again.
    private int _generation;
    private long _frame;
    private float _zoom;
    private bool _isSettled;
    private long _zoomChangedAt;
    // The next frame's texts have to ask again for a font that did not fit.
    private bool _isRetrying;

    /// <param name="describeTextsOf">For the log: the texts drawn with a font that has no known source, and what font each wants.</param>
    public CanvasZoomFontCache(ICanvasFontMaker maker, TimeProvider timeProvider, Action<string> reportError,
        long maxBytes = DefaultMaxBytes, int? maxWorkers = null, Func<BitmapFont, IReadOnlyList<string>>? describeTextsOf = null)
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
        _log = ToolLog.IsEnabled ? new CanvasZoomFontLog(timeProvider, describeTextsOf) : null;
    }

    /// <summary>What each font a text uses was made from. A font without an entry is drawn as it is.</summary>
    public ConditionalWeakTable<BitmapFont, BmfcSave> Sources { get; }

    /// <summary>Whether the canvas has to keep drawing: a zoom has not settled yet, or fonts are being made.</summary>
    public bool IsBusy => _isEnabled && !IsDone;

    /// <summary>Whether the log waits for one more frame to describe the zoom.</summary>
    public bool HasPendingLog => _log != null && _isEnabled && IsDone && _log.HasReport(_zoom);

    private bool IsDone => _isSettled && !_isRetrying && _jobs.Count == 0;

    /// <summary>Texture bytes of the fonts kept now and of those being made.</summary>
    public long KeptBytes => _styles.Values.Sum(style => style.Fonts.Sum(font => font.Bytes)) + _jobs.Sum(job => job.Bytes);

    /// <summary>Whether zoomed text is drawn from these fonts. A change frees every kept font.</summary>
    public bool IsEnabled
    {
        get => _isEnabled;
        set
        {
            if (_isEnabled != value)
            {
                _isEnabled = value;
                Clear();
            }
        }
    }

    /// <summary>Turns on or off as <paramref name="project"/> asks. Runs every frame.</summary>
    public void Follow(GumProjectSave? project)
    {
        IsEnabled = project?.AppliesFontOversampling == true;
        if (_log == null)
        {
            return;
        }

        string? whyOff = ProjectSettingLog.WhyZoomedTextIsNotSharp(project);
        if (whyOff != _whyOff || !_hasLoggedState)
        {
            _hasLoggedState = true;
            _whyOff = whyOff;
            if (whyOff == null)
            {
                _log.TurnedOn();
            }
            else
            {
                _log.TurnedOff(whyOff);
            }
        }
    }

    /// <summary>Frees every kept font and forgets the work under way.</summary>
    public void Clear()
    {
        foreach (Style style in _styles.Values)
        {
            DisposeFonts(style);
        }
        _styles.Clear();
        RemoveJobs(_ => true);
        _generation++;
        _log?.ForgetFonts();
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
            RemoveJobs(job => job.Style == style);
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

        if (_log != null)
        {
            if (HasPendingLog)
            {
                _log.WriteSettled(_zoom);
            }
            _log.ForgetFrame();
        }

        if (zoom != _zoom)
        {
            _log?.ZoomChanged();
            // The first zoom seen is not a change.
            _isSettled = _zoom == 0;
            _zoom = zoom;
            _zoomChangedAt = _timeProvider.GetTimestamp();
            RemoveJobs(job => job.Work == null);
            foreach (Style style in _styles.Values)
            {
                style.LimitedSizes.Clear();
            }
        }
        else if (!_isSettled && _timeProvider.GetElapsedTime(_zoomChangedAt) >= SettleDelay)
        {
            _isSettled = true;
        }

        // Also dropped: work for text that is no longer on screen.
        RemoveJobs(job => job.Work == null && job.LastRequestedFrame < _frame);

        _isRetrying = false;
        UploadFinished();
        StartWaiting();
        _frame++;
    }

    /// <inheritdoc/>
    public BitmapFont? GetGlyphFont(BitmapFont font, List<string> lines, int firstLine, int endLineExclusive, float zoom,
        out float sizeRatio)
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
            _log?.DrawnWithoutSource(owner ?? font);
            return font;
        }

        float needed = Math.Max(1, Math.Min(textFont.Size * zoom, Math.Max(MaxFontSize, textFont.Size)));
        float wanted = textFont.Style.GetSizeToMake(needed);
        // A size cut down to fit in memory may have ended up no better than the text's own font.
        bool isWorthMaking = !IsSameSize(wanted, textFont.Size) && (wanted == needed || wanted > textFont.Size);
        if (isWorthMaking && !isShadow && _isSettled && zoom == _zoom)
        {
            Request(textFont, font, wanted, lines, firstLine, endLineExclusive);
        }
        KeptFont? best = FindBest(textFont, isWorthMaking ? wanted : needed, font, lines, firstLine, endLineExclusive);
        if (_log != null && !isShadow)
        {
            NotLargerReason whyNotLarger = textFont.Style.FailedSizes.ContainsKey(wanted) ? NotLargerReason.Failed
                : wanted < needed ? NotLargerReason.Memory
                : needed < textFont.Size * zoom ? NotLargerReason.SizeLimit
                : NotLargerReason.None;
            _log.Drawn(font, textFont.Source, best?.Size ?? textFont.Size, textFont.Size * zoom, whyNotLarger);
        }
        if (best == null)
        {
            return font;
        }
        best.LastDrawnFrame = _frame;
        if (isWorthMaking && IsSameSize(best.Size, wanted))
        {
            best.LastWantedFrame = _frame;
        }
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

        float size = source.FontSize;
        if (size <= 0)
        {
            return null;
        }
        // Outline and blur grow with the zoom, so texts of different sizes share letters only without them.
        bool isSizeSpecific = source.OutlineThickness != 0 || (source.HasDropshadow && source.DropshadowBlur != 0);
        string key = string.Join("|", source.FontFile, source.FontName, source.IsBold, source.IsItalic, source.UseSmoothing,
            source.OutlineThickness, source.HasDropshadow, source.HasDropshadow ? source.DropshadowBlur : 0,
            source.SpacingHorizontal, source.SpacingVertical, isSizeSpecific ? size : 0);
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

    // The kept font that draws the lines sharpest at the needed size, or null when the text's own font does. Among
    // fonts with all the letters that is the smallest one big enough, or else the largest one.
    private static KeptFont? FindBest(TextFont textFont, float needed, BitmapFont font, List<string> lines, int firstLine, int endLineExclusive)
    {
        // One of the exact size with half the letters stays, so typing a letter never blurs the others.
        KeptFont? exact = textFont.Style.Find(needed);
        if (exact != null && GetShareOfLetters(exact) >= 0.5f)
        {
            return exact;
        }

        KeptFont? best = exact;
        float bestSize = exact?.Size ?? textFont.Size;
        float bestSharpness = exact == null ? GetSharpnessOfSize(textFont.Size) : GetSharpness(exact);
        foreach (KeptFont candidate in textFont.Style.Fonts)
        {
            float sharpness = GetSharpness(candidate);
            bool isSame = Math.Abs(sharpness - bestSharpness) < 1e-4f;
            if (isSame ? (exact == null || best != exact) && candidate.Size < bestSize : sharpness > bestSharpness)
            {
                best = candidate;
                bestSize = candidate.Size;
                bestSharpness = sharpness;
            }
        }
        return best;

        float GetSharpnessOfSize(float size) => Math.Min(1, size / needed);

        // The average over the letters. One the font lacks is drawn from the text's own font.
        float GetSharpness(KeptFont kept)
        {
            float share = GetShareOfLetters(kept);
            return share * GetSharpnessOfSize(kept.Size) + (1 - share) * GetSharpnessOfSize(textFont.Size);
        }

        float GetShareOfLetters(KeptFont kept)
        {
            int letters = 0;
            int lettersInFont = 0;
            for (int i = firstLine; i < endLineExclusive; i++)
            {
                foreach (char character in lines[i])
                {
                    char drawn = font.GetDrawnCharacter(character);
                    if (!char.IsWhiteSpace(drawn))
                    {
                        letters++;
                        lettersInFont += kept.Characters.ContainsKey(drawn) ? 1 : 0;
                    }
                }
            }
            return letters == 0 ? 1 : (float)lettersInFont / letters;
        }
    }

    // The drawing takes letters within this of the exact size as one font pixel per screen pixel.
    private static bool IsSameSize(float first, float second) => Math.Abs(first - second) < 1e-4f * second;

    // Asks for the characters of the lines that no font of this size has or is being made with.
    private void Request(TextFont textFont, BitmapFont font, float size, List<string> lines, int firstLine, int endLineExclusive)
    {
        Style style = textFont.Style;
        style.FailedSizes.TryGetValue(size, out HashSet<char>? failed);
        HashSet<char>? missing = null;
        KeptFont? kept = style.Find(size);
        Dictionary<char, float>? keptCharacters = kept is { IsOutgrown: false } ? kept.Characters : null;
        Job? started = _jobs.Find(job => job.Work != null && job.Style == style && IsSameSize(job.Size, size));
        Job? waiting = _jobs.Find(job => job.Work == null && job.Style == style && IsSameSize(job.Size, size));
        if (started != null)
        {
            started.LastRequestedFrame = _frame;
        }

        for (int i = firstLine; i < endLineExclusive; i++)
        {
            foreach (char character in lines[i])
            {
                char drawn = font.GetDrawnCharacter(character);
                if (char.IsWhiteSpace(drawn) || keptCharacters?.ContainsKey(drawn) == true || started?.Characters.ContainsKey(drawn) == true)
                {
                    continue;
                }
                (missing ??= new HashSet<char>()).Add(drawn);
            }
        }
        // Asking for the same characters would fail the same way.
        if (missing == null || failed?.IsSupersetOf(missing) == true)
        {
            return;
        }

        if (waiting == null)
        {
            waiting = new Job { Style = style, Size = size, TextFont = textFont, Characters = new Dictionary<char, float>() };
            _jobs.Add(waiting);
        }
        foreach (char character in missing)
        {
            if (!waiting.Characters.ContainsKey(character))
            {
                waiting.Characters.Add(character, GetAtlasShare(textFont, font, character));
            }
        }
        waiting.LastRequestedFrame = _frame;
    }

    // From the letter's size in the text's own font, with a pixel around it for the packing.
    private static float GetAtlasShare(TextFont textFont, BitmapFont font, char character)
    {
        return (GetPixels(font) + GetPixels(font.ShadowFont)) / (textFont.Size * textFont.Size);

        float GetPixels(BitmapFont? from) => from?.GetCharacterInfo(character) is { } info
            ? (info.PixelRight - info.PixelLeft + 1f) * (info.PixelBottom - info.PixelTop + 1f)
            : 0;
    }

    private static int GetPageSize(float fontSize) => fontSize <= MaxFontSizeForPageSize ? PageSize : LargePageSize;

    // KernSmith picks the smallest power of two that fits, and adds pages past the largest.
    private static long EstimateBytes(double atlasShare, float fontSize)
    {
        const int bytesPerPixel = 4;
        double pixels = atlasShare * fontSize * fontSize;
        long pageSize = GetPageSize(fontSize);
        long side = 32;
        while (side < pageSize && side * side < pixels)
        {
            side *= 2;
        }
        return Math.Max(1, (long)Math.Ceiling(pixels / (side * side))) * side * side * bytesPerPixel;
    }

    private static BmfcSave AtSize(TextFont textFont, float size, IEnumerable<char> characters)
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
            // A font needs a space, whether or not the text has one.
            Ranges = string.Join(",", characters.Append(' ').Select(character => (int)character).Order()),
            SpacingHorizontal = source.SpacingHorizontal,
            SpacingVertical = source.SpacingVertical,
        };
    }

    private void UploadFinished()
    {
        long bytesLeft = UploadBytesPerFrame;
        // One font at a time, so a started one is finished first.
        foreach (Job job in _jobs.Where(job => job.Work is { IsCompleted: true }).OrderBy(job => job.Upload == null).ThenBy(job => job.Size).ToArray())
        {
            if (!job.Work!.IsCompletedSuccessfully)
            {
                Fail(job, job.Work.Exception?.InnerException);
                continue;
            }

            if (job.Upload == null)
            {
                long bytes = job.Work.Result.Pages.Sum(page => page.Pixels.LongLength);
                if (bytes > job.Bytes && !TryMakeRoom(bytes - job.Bytes))
                {
                    LimitSize(job, bytes);
                    continue;
                }
                job.Bytes = bytes;
            }

            BitmapFont font;
            try
            {
                job.Upload ??= _maker.BeginUpload(job.Work.Result);
                bytesLeft -= job.Upload.Copy(bytesLeft);
                if (!job.Upload.IsDone)
                {
                    return;
                }
                font = job.Upload.Finish();
            }
            catch (Exception exception)
            {
                job.Upload?.Dispose();
                Fail(job, exception);
                continue;
            }
            _jobs.Remove(job);
            _log?.Made(job.TextFont.Source, job.Size, job.StartedAt);
            // The one with fewer characters. Nothing holds these between frames: a text asks each time it draws.
            KeptFont? replaced = job.Style.Find(job.Size);
            if (replaced != null)
            {
                job.Style.Fonts.Remove(replaced);
                replaced.Font.Dispose();
            }
            // The size stays listed, so it is reported once.
            if (job.Style.FailedSizes.TryGetValue(job.Size, out HashSet<char>? failed))
            {
                failed.ExceptWith(job.Characters.Keys);
            }
            job.Style.Fonts.Add(new KeptFont
            {
                Font = font,
                Size = job.Size,
                Bytes = job.Bytes,
                LastDrawnFrame = _frame,
                // Not the frame it arrives in: its zoom may have been left, and then it must make room.
                LastWantedFrame = job.LastRequestedFrame,
                Characters = job.Characters,
            });
            if (bytesLeft <= 0)
            {
                return;
            }
        }
    }

    private void RemoveJobs(Predicate<Job> predicate)
    {
        foreach (Job job in _jobs)
        {
            if (predicate(job))
            {
                job.Upload?.Dispose();
            }
        }
        _jobs.RemoveAll(predicate);
    }

    // The text keeps the font it has.
    private void Fail(Job job, Exception? exception)
    {
        _jobs.Remove(job);
        if (job.Style.FailedSizes.TryGetValue(job.Size, out HashSet<char>? failed))
        {
            failed.UnionWith(job.Characters.Keys);
            return;
        }
        job.Style.FailedSizes.Add(job.Size, job.Characters.Keys.ToHashSet());
        _log?.Failed(job.TextFont.Source, job.Size, exception);
        _reportError($"Could not make the font \"{job.TextFont.Source.FontName}\" at size {job.Size} for the zoomed canvas: {exception?.Message}");
    }

    private void StartWaiting()
    {
        int running = _jobs.Count(job => job.Work is { IsCompleted: false });
        foreach (Job job in _jobs.Where(job => job.Work == null).ToArray())
        {
            if (running >= _maxWorkers)
            {
                return;
            }
            // Characters that came up while a font is being made are added once it is there.
            if (_jobs.Exists(other => other.Work != null && other.Style == job.Style && IsSameSize(other.Size, job.Size)))
            {
                continue;
            }

            KeptFont? kept = job.Style.Find(job.Size);
            if (kept is { IsOutgrown: false })
            {
                foreach ((char character, float share) in kept.Characters)
                {
                    job.Characters.TryAdd(character, share);
                }
            }
            long bytes = EstimateBytes(job.Characters.Values.Sum(share => (double)share), job.Size);
            if (!TryMakeRoom(bytes))
            {
                // A font on its way may be for a zoom already left, and then makes room once it is there.
                if (_jobs.Exists(other => other.Work != null))
                {
                    continue;
                }
                if (kept is { IsOutgrown: false })
                {
                    kept.IsOutgrown = true;
                    _jobs.Remove(job);
                    _isRetrying = true;
                }
                else
                {
                    LimitSize(job, bytes);
                }
                continue;
            }

            job.Bytes = bytes;
            job.StartedAt = _timeProvider.GetTimestamp();
            job.Work = _maker.Rasterize(AtSize(job.TextFont, job.Size, job.Characters.Keys), GetPageSize(job.Size));
            running++;
        }
    }

    // Lets go of fonts until the bytes fit: those the last frame did not draw, then those it drew as stand-ins.
    // Drops nothing when that would not be enough.
    private bool TryMakeRoom(long bytes)
    {
        if (GetWantedBytes() + bytes > _maxBytes)
        {
            return false;
        }
        long excess = KeptBytes + bytes - _maxBytes;
        foreach ((Style style, KeptFont font) in _styles.Values
            .SelectMany(style => style.Fonts.Select(font => (Style: style, Font: font)))
            .Where(pair => pair.Font.LastWantedFrame < _frame)
            .OrderBy(pair => pair.Font.LastDrawnFrame).ToArray())
        {
            if (excess <= 0)
            {
                break;
            }
            style.Fonts.Remove(font);
            font.Font.Dispose();
            excess -= font.Bytes;
        }
        return true;
    }

    // What cannot be let go: the fonts the last frame's texts want, and those being made.
    private long GetWantedBytes() => _jobs.Sum(job => job.Bytes)
        + _styles.Values.Sum(style => style.Fonts.Where(font => font.LastWantedFrame == _frame).Sum(font => font.Bytes));

    // The texts that want this font get the largest smaller one that fits, or keep what they have when none is
    // clearly better than their own font. Holds until the zoom changes.
    private void LimitSize(Job job, long bytes)
    {
        _jobs.Remove(job);
        _isRetrying = true;
        // A font of the size given up stops being wanted, so it makes room.
        KeptFont? kept = job.Style.Find(job.Size);
        long room = _maxBytes - GetWantedBytes() + (kept?.LastWantedFrame == _frame ? kept.Bytes : 0);
        double share = job.Characters.Values.Sum(value => (double)value);
        share *= Math.Max(1, (double)bytes / EstimateBytes(share, job.Size));

        float size = job.Size * 0.8f;
        while (size > job.TextFont.Size * 1.1f && EstimateBytes(share, size) > room)
        {
            size *= 0.8f;
        }
        float made = size > job.TextFont.Size * 1.1f ? size : 0;
        job.Style.LimitedSizes[job.Size] = made;
        _log?.SizeLimited(job.TextFont.Source, job.Size, made, bytes, room);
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
