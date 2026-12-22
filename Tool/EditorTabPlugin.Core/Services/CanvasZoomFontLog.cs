using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Gum.DataTypes;
using Gum.Diagnostics;
using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Fonts;

namespace Gum.Plugins.InternalPlugins.EditorTab.Services;

/// <summary>
/// The <c>zoomfont.*</c> lines of <see cref="ToolLog"/>: why zoomed canvas text is or is not sharp. Only created when
/// the log is on. Writes when something changes, never per frame.
/// </summary>
internal sealed class CanvasZoomFontLog
{
    private const string NoSource = "no known source";

    private readonly TimeProvider _timeProvider;
    // What the last frame drew: each text's font with why it is enlarged (null when it is not), and the fonts used.
    private readonly Dictionary<BitmapFont, string?> _drawnTextFonts;
    private readonly HashSet<(string Name, float Size)> _drawnZoomFonts;
    private readonly HashSet<(string Name, float Size)> _made;
    private readonly Func<BitmapFont, IReadOnlyList<string>>? _describeTextsOf;
    // Fonts with no known source the last frame drew, and the lines already written about such fonts.
    private readonly HashSet<BitmapFont> _drawnWithoutSource;
    private readonly HashSet<string> _writtenWithoutSource;
    private bool _isPending;
    // From the start of the first font in _made to the end of the last one.
    private long _madeStartedAt;
    private long _madeEndedAt;

    public CanvasZoomFontLog(TimeProvider timeProvider, Func<BitmapFont, IReadOnlyList<string>>? describeTextsOf)
    {
        _timeProvider = timeProvider;
        _describeTextsOf = describeTextsOf;
        _drawnTextFonts = new Dictionary<BitmapFont, string?>();
        _drawnZoomFonts = new HashSet<(string Name, float Size)>();
        _made = new HashSet<(string Name, float Size)>();
        _drawnWithoutSource = new HashSet<BitmapFont>();
        _writtenWithoutSource = new HashSet<string>();
    }

    public void TurnedOn()
    {
        ToolLog.Write("zoomfont.on");
        _isPending = true;
        ForgetFrame();
    }

    public void TurnedOff(string reason)
    {
        ToolLog.Write("zoomfont.off", detail: reason);
        _isPending = false;
        _made.Clear();
    }

    public void ZoomChanged()
    {
        _isPending = true;
        _made.Clear();
    }

    /// <summary>Whether <see cref="WriteSettled"/> has something to write for a zoom that needs no more work.</summary>
    public bool HasReport(float zoom) => _isPending && (_drawnTextFonts.Count > 0 || Is100Percent(zoom));

    /// <summary>Writes the line of a zoom whose fonts are all there, from what the last frame drew.</summary>
    public void WriteSettled(float zoom)
    {
        _isPending = false;
        if (Is100Percent(zoom))
        {
            ToolLog.Write("zoomfont.zoom", detail: "100%: text uses its own fonts");
            return;
        }

        foreach (BitmapFont font in _drawnWithoutSource)
        {
            IReadOnlyList<string> texts = _describeTextsOf?.Invoke(font) ?? Array.Empty<string>();
            // None when the font only draws a part of a text, set by a tag.
            foreach (string text in texts.Count > 0 ? texts : new[] { $"a part of a text uses {NameOf(font)}" })
            {
                if (_writtenWithoutSource.Add(text))
                {
                    ToolLog.Write("zoomfont.nosource", detail: text + "; a font with no known source cannot be made larger");
                }
            }
        }

        string made = _made.Count == 0 ? "made none"
            : $"made {Describe(_made)} in {_timeProvider.GetElapsedTime(_madeStartedAt, _madeEndedAt).TotalMilliseconds:F0} ms";
        (string Name, float Size)[] reused = _drawnZoomFonts.Except(_made).ToArray();
        KeyValuePair<BitmapFont, string?>[] enlarged = _drawnTextFonts.Where(pair => pair.Value != null).ToArray();
        string reasons = string.Join("; ", enlarged.Select(pair => pair.Value == NoSource ? $"{NameOf(pair.Key)} ({NoSource})" : pair.Value));
        ToolLog.Write("zoomfont.zoom", detail: $"{zoom * 100:0.#}%: {made}, reused {(reused.Length == 0 ? "none" : Describe(reused))}, "
            + $"{enlarged.Length} of {_drawnTextFonts.Count} text fonts on screen stay enlarged{(enlarged.Length == 0 ? "" : ": " + reasons)}");
        _made.Clear();
    }

    /// <summary>Drops what the last frame drew.</summary>
    public void ForgetFrame()
    {
        _drawnTextFonts.Clear();
        _drawnWithoutSource.Clear();
        _drawnZoomFonts.Clear();
    }

    /// <summary>Drops what is known about the fonts, for another project or when they are all made again.</summary>
    public void ForgetFonts()
    {
        ForgetFrame();
        _writtenWithoutSource.Clear();
    }

    /// <param name="source">What the text's own font was made from.</param>
    /// <param name="size">The size made.</param>
    /// <param name="startedAt">The timestamp its work started at, which may be before the current zoom.</param>
    public void Made(BmfcSave source, float size, long startedAt)
    {
        _madeStartedAt = _made.Count == 0 ? startedAt : Math.Min(_madeStartedAt, startedAt);
        _madeEndedAt = _timeProvider.GetTimestamp();
        _made.Add((NameOf(source), size));
        _isPending = true;
    }

    public void Failed(BmfcSave source, float size, Exception? exception)
    {
        ToolLog.Write("zoomfont.failed", detail: $"{NameOf(source)} {size:0.#} px: {exception?.ToString() ?? "canceled"}");
        _isPending = true;
    }

    public void SizeLimited(BmfcSave source, float size, float made, long bytes, long room)
    {
        const float megabyte = 1024 * 1024;
        ToolLog.Write("zoomfont.memory", detail: $"{NameOf(source)} {size:0.#} px needs {bytes / megabyte:0.#} MB with {room / megabyte:0.#} MB free, "
            + (made > 0 ? $"using {made:0.#} px instead" : "text keeps its own font"));
        _isPending = true;
    }

    public void DrawnWithoutSource(BitmapFont font)
    {
        _drawnTextFonts.TryAdd(font, NoSource);
        _drawnWithoutSource.Add(font);
    }

    /// <param name="font">The text's own font.</param>
    /// <param name="source">What it was made from.</param>
    /// <param name="drawnSize">The size of the font it is drawn from.</param>
    /// <param name="exactSize">The size that would be sharp.</param>
    /// <param name="whyNotLarger">Why a larger one is not used, when <paramref name="drawnSize"/> is too small.</param>
    public void Drawn(BitmapFont font, BmfcSave source, float drawnSize, float exactSize, NotLargerReason whyNotLarger)
    {
        if (drawnSize != source.FontSize)
        {
            _drawnZoomFonts.Add((NameOf(source), drawnSize));
        }

        bool isEnlarged = drawnSize < exactSize * 0.999f;
        if (isEnlarged)
        {
            string reason = whyNotLarger switch
            {
                NotLargerReason.SizeLimit => $"{CanvasZoomFontCache.MaxFontSize} px size limit",
                NotLargerReason.Memory => "memory limit",
                NotLargerReason.Failed => "could not be made",
                _ => "not made",
            };
            _drawnTextFonts[font] = $"{NameOf(source)} {source.FontSize:0.#} drawn from {drawnSize:0.#} px ({reason})";
        }
        else
        {
            _drawnTextFonts.TryAdd(font, null);
        }
    }

    private static bool Is100Percent(float zoom) => Math.Abs(zoom - 1) < 1e-4f;

    private static string Describe(IEnumerable<(string Name, float Size)> fonts) => string.Join(", ", fonts
        .GroupBy(font => font.Name)
        .Select(group => $"{group.Key} {string.Join("/", group.Select(font => font.Size).Order().Select(size => size.ToString("0.#")))} px"));

    private static string NameOf(BitmapFont font) =>
        font == Text.DefaultBitmapFont ? "the default font" : font.FontFile ?? "a font with no file";

    private static string NameOf(BmfcSave source)
    {
        string name = string.IsNullOrEmpty(source.FontFile) ? source.FontName : Path.GetFileName(source.FontFile);
        return name + (source.IsBold ? " bold" : "") + (source.IsItalic ? " italic" : "");
    }
}

/// <summary>What keeps a zoomed text from a font of its exact size.</summary>
internal enum NotLargerReason
{
    None,
    SizeLimit,
    Memory,
    Failed,
}
