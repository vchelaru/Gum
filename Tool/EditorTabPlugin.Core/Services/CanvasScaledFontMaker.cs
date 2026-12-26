using Gum.DataTypes;
using Gum.Diagnostics;
using Gum.ProjectServices.FontGeneration;
using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Fonts;
using System;
using System.Collections.Generic;
using System.IO;

namespace Gum.Plugins.InternalPlugins.EditorTab.Services;

/// <summary>
/// Makes, in memory only, the fonts the canvas needs when its text scale is not 1 (#9431), at the text's size times
/// that scale, as a game does. The project's FontCache gets no file, because no element asks for that size.
/// A project whose fonts bmfont.exe makes gets none, and its text is stretched.
/// </summary>
internal sealed class CanvasScaledFontMaker
{
    private const int MaxPageSize = 4096;

    private readonly ICanvasFontMaker _maker;
    private readonly Func<GumProjectSave?> _getProject;
    private readonly Action<string> _reportError;
    private readonly HashSet<string> _failedFonts;
    private bool? _wasOn;

    public CanvasScaledFontMaker(ICanvasFontMaker maker, Func<GumProjectSave?> getProject, Action<string> reportError)
    {
        _maker = maker;
        _getProject = getProject;
        _reportError = reportError;
        _failedFonts = new HashSet<string>();
    }

    /// <summary>The font, or null when it cannot be made. A failure is reported once.</summary>
    public BitmapFont? Make(BmfcSave font)
    {
        GumProjectSave? project = _getProject();
        bool isOn = project != null && FontGeneratorResolver.Resolve(project.FontGenerator) == FontGeneratorType.KernSmith;
        if (isOn != _wasOn)
        {
            _wasOn = isOn;
            ToolLog.Write(isOn ? "scalefont.on" : "scalefont.off",
                detail: isOn ? null : "the project's fonts are not made with KernSmith, so scaled text is stretched");
        }
        if (!isOn || _failedFonts.Contains(font.FontCacheFileName))
        {
            return null;
        }

        string description = $"{font.FontFile ?? font.FontName} {font.FontSize:0.##} px";
        if (font.FontFile != null && !File.Exists(font.FontFile))
        {
            // Already reported for the text's own font.
            _failedFonts.Add(font.FontCacheFileName);
            ToolLog.Write("scalefont.failed", detail: $"{description}: the font file is missing");
            return null;
        }
        try
        {
            using ICanvasFontUpload upload = _maker.BeginUpload(_maker.Rasterize(font, MaxPageSize).GetAwaiter().GetResult());
            while (!upload.IsDone)
            {
                upload.Copy(long.MaxValue);
            }
            BitmapFont made = upload.Finish();
            ToolLog.Write("scalefont.made", detail: description);
            return made;
        }
        catch (Exception exception)
        {
            _failedFonts.Add(font.FontCacheFileName);
            ToolLog.Write("scalefont.failed", detail: $"{description}: {exception}");
            _reportError($"Could not make {description} for the canvas text scale, so its text is stretched: {exception.Message}");
            return null;
        }
    }

    /// <summary>Lets fonts that failed be tried again, for another project or after a font file changed.</summary>
    public void ForgetFailures() => _failedFonts.Clear();
}
