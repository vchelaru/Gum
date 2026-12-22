using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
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
    // Fonts with no known source: those the last frame drew, each with a text it drew, and those already written.
    private readonly Dictionary<BitmapFont, string> _drawnWithoutSource;
    private readonly ConditionalWeakTable<BitmapFont, object> _writtenWithoutSource;
    private bool _isPending;
    private long? _workStartedAt;
    private long _workEndedAt;

    public CanvasZoomFontLog(TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
        _drawnTextFonts = new Dictionary<BitmapFont, string?>();
        _drawnZoomFonts = new HashSet<(string Name, float Size)>();
        _made = new HashSet<(string Name, float Size)>();
        _drawnWithoutSource = new Dictionary<BitmapFont, string>();
        _writtenWithoutSource = new ConditionalWeakTable<BitmapFont, object>();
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
        ForgetWork();
    }

    public void ZoomChanged()
    {
        _isPending = true;
        ForgetWork();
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

        foreach ((BitmapFont font, string text) in _drawnWithoutSource)
        {
            if (_writtenWithoutSource.TryAdd(font, text))
            {
                ToolLog.Write("zoomfont.nosource", detail: $"{NameOf(font)} has no known source, so it cannot be made larger; it draws \"{text}\"");
            }
        }

        string made = _made.Count == 0 ? "made none"
            : $"made {Describe(_made)} in {_timeProvider.GetElapsedTime(_workStartedAt ?? _workEndedAt, _workEndedAt).TotalMilliseconds:F0} ms";
        (string Name, float Size)[] reused = _drawnZoomFonts.Except(_made).ToArray();
        KeyValuePair<BitmapFont, string?>[] enlarged = _drawnTextFonts.Where(pair => pair.Value != null).ToArray();
        string reasons = string.Join("; ", enlarged.Select(pair => pair.Value == NoSource ? $"{NameOf(pair.Key)} ({NoSource})" : pair.Value));
        ToolLog.Write("zoomfont.zoom", detail: $"{zoom * 100:0.#}%: {made}, reused {(reused.Length == 0 ? "none" : Describe(reused))}, "
            + $"{enlarged.Length} of {_drawnTextFonts.Count} text fonts on screen stay enlarged{(enlarged.Length == 0 ? "" : ": " + reasons)}");
        ForgetWork();
    }

    /// <summary>Drops what the last frame drew.</summary>
    public void ForgetFrame()
    {
        _drawnTextFonts.Clear();
        _drawnWithoutSource.Clear();
        _drawnZoomFonts.Clear();
    }

    public void WorkStarted() => _workStartedAt ??= _timeProvider.GetTimestamp();

    public void Made(BmfcSave source, float size)
    {
        _made.Add((NameOf(source), size));
        WorkEnded();
    }

    public void Failed(BmfcSave source, float size, Exception? exception)
    {
        ToolLog.Write("zoomfont.failed", detail: $"{NameOf(source)} {size:0.#} px: {exception?.ToString() ?? "canceled"}");
        WorkEnded();
    }

    public void SizeLimited(BmfcSave source, float size, float made, long bytes, long room)
    {
        const float megabyte = 1024 * 1024;
        ToolLog.Write("zoomfont.memory", detail: $"{NameOf(source)} {size:0.#} px needs {bytes / megabyte:0.#} MB with {room / megabyte:0.#} MB free, "
            + (made > 0 ? $"using {made:0.#} px instead" : "text keeps its own font"));
        _isPending = true;
    }

    public void DrawnWithoutSource(BitmapFont font, string text)
    {
        _drawnTextFonts.TryAdd(font, NoSource);
        _drawnWithoutSource.TryAdd(font, text);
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

    private void WorkEnded()
    {
        _workEndedAt = _timeProvider.GetTimestamp();
        _isPending = true;
    }

    private void ForgetWork()
    {
        _made.Clear();
        _workStartedAt = null;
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

    /// <summary>Why zoom fonts are off for <paramref name="project"/>, or null when they are on.</summary>
    public static string? WhyOff(GumProjectSave? project) => project switch
    {
        null => "no project is open",
        { UseFontOversampling: false } => "the project setting UseFontOversampling is off",
        { AppliesFontOversampling: false } => $"the font generator is {project.FontGenerator}, not {FontGeneratorType.KernSmith}",
        _ => null,
    };
}

/// <summary>What keeps a zoomed text from a font of its exact size.</summary>
internal enum NotLargerReason
{
    None,
    SizeLimit,
    Memory,
    Failed,
}
