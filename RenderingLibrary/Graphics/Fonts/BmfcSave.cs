using ToolsUtilities;
using System.IO;
using System;
using System.Collections.Generic;
using System.Text;
using System.Linq;

namespace RenderingLibrary.Graphics.Fonts;

/// <summary>
/// Represents a BMFont configuration file (.bmfc) used for bitmap font generation.
/// Contains font properties (name, size, style) and character range settings.
/// Also provides a static API for customizing the default character ranges
/// used when no Gum project is loaded.
/// </summary>
public class BmfcSave
{
    /// <summary>
    /// The font family name (e.g., "Arial", "Times New Roman").
    /// </summary>
    public string FontName = "Arial";

    /// <summary>
    /// The font size in points. Fractional values are rasterized natively by KernSmith; the legacy
    /// bmfont.exe backend rounds to the nearest whole pixel size (<see cref="GetGdiRoundedFontSize"/>)
    /// since it writes into a Windows GDI LOGFONT, which only accepts whole pixel heights.
    /// </summary>
    public float FontSize = 20;

    /// <summary>
    /// The thickness of the font outline in pixels. Zero means no outline.
    /// </summary>
    public int OutlineThickness = 0;

    /// <summary>
    /// Whether to use font smoothing (anti-aliasing) when rendering the font.
    /// </summary>
    public bool UseSmoothing = true;

    /// <summary>
    /// Whether the font should be rendered in italic style.
    /// </summary>
    public bool IsItalic = false;

    /// <summary>
    /// Whether the font should be rendered in bold style.
    /// </summary>
    public bool IsBold = false;

    /// <summary>
    /// When true, a font file's <see cref="FontCacheFileName"/> carries a hash of <see cref="FontFile"/>,
    /// so same-named files in different folders get separate atlases (#6007). Set from the project's
    /// version (<c>GumProjectSave.UsesPathHashedFontCacheNames</c>): a project below that version keeps
    /// the legacy name because its shipped .fnt files use it.
    /// </summary>
    public bool IncludePathHashInCacheName = false;

    /// <summary>
    /// When true, KernSmith bakes a drop shadow into the font atlas using the dropshadow fields below.
    /// When false, dropshadow fields are ignored and do not affect <see cref="FontCacheFileName"/>.
    /// </summary>
    public bool HasDropshadow = false;

    /// <summary>
    /// Horizontal shadow offset in pixels passed to KernSmith.
    /// </summary>
    public float DropshadowOffsetX = 0f;

    /// <summary>
    /// Vertical shadow offset in pixels passed to KernSmith.
    /// </summary>
    public float DropshadowOffsetY = 0f;

    /// <summary>
    /// Shadow blur radius passed to KernSmith as a single scalar.
    /// </summary>
    public float DropshadowBlur = 0f;

    /// <summary>
    /// Shadow color red channel (0-255). Decomposed into KernSmith RGB at generation time.
    /// </summary>
    public byte DropshadowRed = 0;

    /// <summary>
    /// Shadow color green channel (0-255).
    /// </summary>
    public byte DropshadowGreen = 0;

    /// <summary>
    /// Shadow color blue channel (0-255).
    /// </summary>
    public byte DropshadowBlue = 0;

    /// <summary>
    /// Shadow color alpha channel (0-255). Decomposed into KernSmith <c>ShadowOpacity</c> as alpha/255.
    /// </summary>
    public byte DropshadowAlpha = 0;

    /// <summary>
    /// The .ttf font file path when using a file-based font, or null/empty for system fonts.
    /// </summary>
    public string? FontFile = null;

    /// <summary>
    /// The font file path exactly as a Text names it (<c>Fonts/Icons.ttf</c>), when <see cref="FontFile"/>
    /// has been resolved to an absolute path for the generator. The path hash in
    /// <see cref="FontCacheFileName"/> comes from this one, because the runtime looks the .fnt up by the
    /// path as typed; null means <see cref="FontFile"/> is already that path.
    /// </summary>
    public string? FontFileAsReferenced = null;

    /// <summary>
    /// Horizontal spacing between characters in pixels.
    /// </summary>
    public int SpacingHorizontal = 1;

    /// <summary>
    /// Vertical spacing between characters in pixels.
    /// </summary>
    public int SpacingVertical = 1;

    /// <summary>
    /// The default character ranges included in generated fonts.
    /// Covers ASCII printable characters (32-126) and Latin-1 Supplement (160-255).
    /// </summary>
    public const string DefaultRanges = "32-126,160-255";

    /// <summary>
    /// The character ranges to include in this font configuration.
    /// Uses a comma-separated format of individual codepoints or "start-end" ranges
    /// (e.g., "32-126,160-255,9472-9580").
    /// </summary>
    /// <remarks>
    /// On the property-driven <c>TextRuntime</c> path, the runtime sets this field itself,
    /// from <c>GumProjectSave.FontRanges</c> when a project is loaded, or from
    /// <see cref="GetEffectiveDefaultRanges"/> otherwise. Game code does not set this field
    /// directly on that path. To add characters or codepoint ranges to the default set, call
    /// <see cref="AddFontRange"/> or <see cref="AddCharacters"/> once at startup.
    /// </remarks>
    public string Ranges = GetEffectiveDefaultRanges();

    /// <summary>
    /// True when <see cref="Ranges"/> came from this font's own entry in the project's
    /// <c>FontRangeEntries</c> rather than the project-wide range. Lets font generation tell a
    /// cached font file that recorded no ranges apart: an entry for this font is newer than any
    /// such file, so the file can't have been baked with it.
    /// </summary>
    public bool RangesAreFontSpecific;

    /// <summary>
    /// The width of the output font texture in pixels.
    /// </summary>
    public int OutputWidth = 512;

    /// <summary>
    /// The height of the output font texture in pixels.
    /// </summary>
    public int OutputHeight = 256;

    private static readonly List<string> _additionalRanges = new List<string>();

    /// <summary>
    /// Appends additional character ranges to the effective default font ranges.
    /// These are combined with <see cref="DefaultRanges"/> when no Gum project
    /// provides explicit ranges. Ranges use comma-separated format of individual
    /// codepoints or "start-end" pairs (e.g., "9472-9580" or "9472-9580,9600-9631").
    /// </summary>
    /// <param name="range">A comma-separated string of codepoint ranges to add.</param>
    public static void AddFontRange(string range)
    {
        _additionalRanges.Add(range);
    }

    /// <summary>
    /// Appends individual characters to the effective default font ranges by
    /// converting each character to its Unicode codepoint. This is a convenience
    /// method for adding specific characters without manually looking up codepoints.
    /// </summary>
    /// <param name="characters">A string whose characters will each be added as individual codepoints.</param>
    public static void AddCharacters(string characters)
    {
        foreach(var c in characters)
        {
            _additionalRanges.Add(((int)c).ToString());
        }
    }

    /// <summary>
    /// Returns the effective default font ranges, combining <see cref="DefaultRanges"/>
    /// with any additional ranges registered via <see cref="AddFontRange"/> or
    /// <see cref="AddCharacters"/>. The result is a merged, deduplicated range string.
    /// This is used as the fallback when no Gum project provides explicit font ranges.
    /// </summary>
    /// <returns>A comma-separated range string covering all default and additional characters.</returns>
    public static string GetEffectiveDefaultRanges()
    {
        if(_additionalRanges.Count == 0)
        {
            return DefaultRanges;
        }

        var combined = DefaultRanges + "," + string.Join(",", _additionalRanges);
        var allChars = ParseCharRanges(combined);
        var blocks = ConvertToRanges(allChars);

        var builder = new StringBuilder();
        for(int i = 0; i < blocks.Count; i++)
        {
            if(i > 0)
            {
                builder.Append(',');
            }

            var block = blocks[i];
            if(block.start == block.end)
            {
                builder.Append(block.start);
            }
            else
            {
                builder.Append(block.start).Append('-').Append(block.end);
            }
        }
        return builder.ToString();
    }

    /// <summary>
    /// Clears all additional font ranges previously added via
    /// <see cref="AddFontRange"/> or <see cref="AddCharacters"/>.
    /// </summary>
    public static void ClearAdditionalRanges()
    {
        _additionalRanges.Clear();
    }

    private static readonly string[] fontFileExtensions = { ".ttf", ".otf", ".ttc", ".woff" };

    /// <summary>
    /// The extensions (lowercase, with the leading dot) <see cref="IsFontFilePath"/> accepts. The
    /// tool's file pickers, drag-drop and import read this list so that every font format behaves like .ttf.
    /// </summary>
    public static IReadOnlyList<string> FontFileExtensions => fontFileExtensions;

    /// <summary>
    /// Returns whether the given font value represents a rasterizable font file path
    /// (.ttf, .otf, .ttc or .woff) rather than a system font family name.
    /// </summary>
    /// <remarks>
    /// This is a pure suffix check, not a path-shape check -- a bare filename with no directory
    /// (e.g. "MyFont.ttf") counts as a file path just as much as "fonts/MyFont.ttf" does. There is
    /// no slash/path-separator detection involved. A pre-baked ".fnt" is deliberately not a match.
    /// The tool, KernSmith and SkiaGum read all four formats; SkiaGum unwraps .woff itself (WoffConverter).
    /// </remarks>
    /// <param name="fontValue">The font value to check (e.g., "Arial" or "fonts/MyFont.ttf").</param>
    /// <returns>True if the value ends with a supported font extension (case-insensitive); false if null, empty, or anything else.</returns>
    public static bool IsFontFilePath(string? fontValue)
    {
        if(string.IsNullOrEmpty(fontValue))
        {
            return false;
        }

        foreach (string extension in fontFileExtensions)
        {
            if (fontValue.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Resolves the effective .ttf source path a text renderer should load/bake from, given a
    /// TextRuntime's UseCustomFont/CustomFontFile/Font values -- or null if none applies (a plain
    /// system family name, or CustomFontFile is a non-.ttf format like the XNA-like/raylib .fnt
    /// baked atlas, which not every backend can produce/load).
    /// <para>
    /// This is the single, backend-agnostic "which of these two properties is a font file" decision
    /// (#3670/#3703) -- every backend's font-loading path (XNA-like/raylib bake, Skia SKTypeface
    /// load) should call this instead of reimplementing the extension check, so they can't drift
    /// out of sync on what counts as a font-file path.
    /// </para>
    /// </summary>
    public static string? ResolveTtfSourcePath(bool useCustomFont, string? customFontFile, string? font)
    {
        if (useCustomFont)
        {
            return IsFontFilePath(customFontFile) ? customFontFile : null;
        }

        return IsFontFilePath(font) ? font : null;
    }

    /// <inheritdoc/>
    public override string ToString()
    {
        return $"{FontName} {FontSize}";
    }

    /// <summary>
    /// The zoom this font is made for, or null for a font the game keeps. An in-memory font creator packs the fonts of
    /// one zoom together, apart from the fonts the game keeps, so their texture can be freed with them (#9559).
    /// </summary>
    internal float? OversampleZoom { get; set; }

    /// <summary>A copy that can be edited without changing this one; every member is a value or a string.</summary>
    public BmfcSave Clone() => (BmfcSave)MemberwiseClone();

    /// <summary>
    /// The same font at <paramref name="fontSize"/>, for drawing this one zoomed: the outline and the shadow's
    /// blur grow with the size, so drawn back at this size it looks like this font. An outline never rounds away.
    /// </summary>
    internal BmfcSave AtSize(float fontSize)
    {
        float ratio = fontSize / FontSize;
        BmfcSave scaled = Clone();
        scaled.FontSize = fontSize;
        scaled.OutlineThickness = OutlineThickness == 0 ? 0 : System.Math.Max(1, (int)System.MathF.Round(OutlineThickness * ratio));
        scaled.DropshadowBlur = DropshadowBlur * ratio;
        return scaled;
    }

    /// <summary>
    /// Saves this configuration as a .bmfc file by substituting values into
    /// the BmfcTemplate.bmfc template file.
    /// </summary>
    /// <param name="fileName">The output file path for the generated .bmfc file.</param>
    public void Save(string fileName)
    {
        // The template ships next to the tool executable. AppContext.BaseDirectory is that folder
        // (with a trailing separator), and unlike Assembly.Location it is not empty in a
        // single-file publish.
        Save(fileName, AppContext.BaseDirectory + "Content/BmfcTemplate.bmfc");
    }

    /// <summary>
    /// Saves this configuration as a .bmfc file using the template at the given path.
    /// </summary>
    /// <param name="fileName">The output file path for the generated .bmfc file.</param>
    /// <param name="bmfcTemplateFullPath">The BmfcTemplate.bmfc file to substitute values into.</param>
    public void Save(string fileName, string bmfcTemplateFullPath)
    {
        if(!System.IO.File.Exists(bmfcTemplateFullPath))
        {
            throw new FileNotFoundException(bmfcTemplateFullPath);
        }

        string template = FileManager.FromFileText(bmfcTemplateFullPath);

        template = template.Replace("FontNameVariable", FontName);

        template = template.Replace("FontFileVariable", FontFile ?? "");
        template = template.Replace("FontSizeVariable", GetGdiRoundedFontSize(FontSize).ToString());
        template = template.Replace("OutlineThicknessVariable", OutlineThickness.ToString());
        template = template.Replace("{UseSmoothing}", UseSmoothing ? "1" : "0");
        template = template.Replace("{IsItalic}", IsItalic ? "1" : "0");
        template = template.Replace("{IsBold}", IsBold ? "1" : "0");

        template = template.Replace("{SpacingHorizontal}", SpacingHorizontal.ToString());
        template = template.Replace("{SpacingVertical}", SpacingVertical.ToString());
        template = template.Replace("{OutputWidth}", OutputWidth.ToString());
        template = template.Replace("{OutputHeight}", OutputHeight.ToString());



        //alphaChnl=alphaChnlValue
        //redChnl=redChnlValue
        //greenChnl=greenChnlValue
        //blueChnl=blueChnlValue
        if (OutlineThickness == 0)
        {
            template = template.Replace("alphaChnlValue", "0");
            template = template.Replace("redChnlValue", "4");
            template = template.Replace("greenChnlValue", "4");
            template = template.Replace("blueChnlValue", "4");
        }
        else
        {
            template = template.Replace("alphaChnlValue", "1");
            template = template.Replace("redChnlValue", "0");
            template = template.Replace("greenChnlValue", "0");
            template = template.Replace("blueChnlValue", "0");
        }

        var newRange = Ranges;

        var isValidRange = GetIfIsValidRange(newRange);

        if(!isValidRange)
        {
            newRange = GetEffectiveDefaultRanges();
        }

        else
        {
            newRange = EnsureRangesContainSpace(newRange);
        }

        var charsReplacement = GenerateSplitRangesString(newRange);
        template = template.Replace("chars=32-126,160-255", charsReplacement);

        FileManager.SaveText(template, fileName);
    }

    /// <summary>
    /// Rounds a fractional font size to the nearest whole pixel size for the GDI-backed bmfont.exe
    /// backend, which cannot rasterize fractional point sizes.
    /// </summary>
    public static int GetGdiRoundedFontSize(float fontSize)
    {
        return (int)System.Math.Round(fontSize, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// Generates a bmfc-compatible character range string with line wrapping.
    /// Splits ranges across multiple "chars=" lines to stay within bmfont format limits.
    /// </summary>
    /// <param name="ranges">A comma-separated range string (e.g., "32-126,160-255").</param>
    /// <param name="maxBlocksPerLine">Maximum number of range blocks per "chars=" line.</param>
    /// <returns>A bmfc-formatted string with one or more "chars=" lines.</returns>
    private static string GenerateSplitRangesString(string ranges, int maxBlocksPerLine = 10)
    {
        var allChars = ParseCharRanges(ranges);
        var blocks = ConvertToRanges(allChars);

        var builder = new StringBuilder();
        for(int i = 0; i < blocks.Count; i++)
        {
            if(i % maxBlocksPerLine == 0)
            {
                if(i > 0)
                {
                    builder.Append(Environment.NewLine);
                }
                builder.Append("chars=");
            }
            else
            {
                builder.Append(',');
            }

            var block = blocks[i];
            if(block.start == block.end)
            {
                builder.Append(block.start);
            }
            else
            {
                builder.Append(block.start).Append('-').Append(block.end);
            }
        }
        return builder.ToString();
    }

    /// <summary>
    /// Parses a comma-separated range string into a list of individual character codepoints.
    /// Supports both individual values ("65") and ranges ("32-126").
    /// </summary>
    /// <param name="charsStr">A comma-separated string of codepoints or ranges.</param>
    /// <returns>A list of all individual codepoints covered by the ranges.</returns>
    public static List<int> ParseCharRanges(string charsStr)
    {
        var allChars = new List<int>();
        var ranges = charsStr.Split(',', StringSplitOptions.RemoveEmptyEntries);
        foreach(var part in ranges)
        {
            if(part.Contains('-'))
            {
                var split = part.Split('-');
                if(int.TryParse(split[0], out int start) && int.TryParse(split[1], out int end))
                {
                    for(int i = start; i <= end; i++)
                    {
                        allChars.Add(i);
                    }
                }
            }
            else if(int.TryParse(part, out int value))
            {
                allChars.Add(value);
            }
        }
        return allChars;
    }

    /// <summary>
    /// Converts a sorted list of individual codepoints into a list of contiguous ranges.
    /// Adjacent codepoints are merged into a single (start, end) tuple.
    /// </summary>
    /// <param name="codes">A list of codepoints to consolidate into ranges.</param>
    /// <returns>A list of (start, end) tuples representing contiguous ranges.</returns>
    static List<(int start, int end)> ConvertToRanges(List<int> codes)
    {
        var ranges = new List<(int start, int end)>();
        if(codes.Count == 0)
        {
            return ranges;
        }

        codes.Sort();
        int start = codes[0];
        int prev = codes[0];
        for(int i = 1; i < codes.Count; i++)
        {
            int codepoint = codes[i];
            if(codepoint == prev + 1)
            {
                prev = codepoint;
            }
            else
            {
                ranges.Add((start, prev));
                start = prev = codepoint;
            }
        }
        ranges.Add((start, prev));
        return ranges;
    }

    /// <summary>
    /// Ensures the given range string includes the space character (codepoint 32).
    /// If the space character is not present, it is prepended to the range.
    /// BMFont requires the space character to be present for proper rendering.
    /// </summary>
    /// <param name="ranges">The range string to check.</param>
    /// <returns>The range string, with the space character added if it was missing.</returns>
    public static string EnsureRangesContainSpace(string ranges)
    {
        const int spaceChar = (int)' ';

        if (string.IsNullOrEmpty(ranges))
        {
            return spaceChar.ToString();
        }

        bool containsSpace = ranges.Split(',').Any(part =>
        {
            if (part.Contains('-'))
            {
                var split = part.Split('-');
                if (int.TryParse(split[0], out var start) && int.TryParse(split[1], out var end))
                {
                    return spaceChar >= start && spaceChar <= end;
                }
            }
            else if (int.TryParse(part, out var value))
            {
                return value == spaceChar;
            }
            return false;
        });

        if (!containsSpace)
        {
            ranges = spaceChar + "," + ranges;
        }

        return ranges;
    }

    /// <summary>
    /// Validates whether a range string is well-formed. A valid range contains
    /// comma-separated entries that are either individual integers or "start-end"
    /// pairs where start is less than end. Spaces are not allowed.
    /// </summary>
    /// <param name="newRange">The range string to validate.</param>
    /// <returns>True if the range is valid; false otherwise.</returns>
    public static bool GetIfIsValidRange(string? newRange)
    {
        try
        {
            if (newRange == null)
            {
                return false;
            }
            if(newRange.Contains(" "))
            {
                return false; // no spaces allowed, bmfontgenerator doesn't like it
            }
            var individualRanges = newRange.Split(',');

            if(individualRanges.Length == 0)
            {
                return false;
            }
            foreach(var individualRange in individualRanges)
            {
                if(individualRange.Contains("-"))
                {
                    var splitNumbers = individualRange.Split('-');

                    if(splitNumbers.Length != 2)
                    {
                        return false;
                    }
                    else
                    {
                        var firstParsed = int.TryParse(splitNumbers[0], out int result1);
                        var secondParsed = int.TryParse(splitNumbers[1], out int result2);

                        if(result1 >= result2)
                        {
                            return false;
                        }
                    }
                }
                else
                {
                    // this should be a regular number:
                    var didParseCorrectly = int.TryParse(individualRange, out int parseResult);

                    if(!didParseCorrectly)
                    {
                        return false;
                    }
                }
            }

            return true;

        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Attempts to fix a malformed range string by removing spaces.
    /// </summary>
    /// <param name="oldRange">The potentially malformed range string.</param>
    /// <returns>The range string with spaces removed, or an empty string if the input was null or empty.</returns>
    public static string TryFixRange(string oldRange)
    {
        string newRange = string.Empty;
        if(!string.IsNullOrEmpty(oldRange))
        {
            newRange = oldRange.Replace(" ", string.Empty);
        }
        return newRange;
    }

    /// <summary>
    /// Generates a character range string from the unique characters found in a text file.
    /// Reads the file, collects all unique codepoints, and produces a compact range string.
    /// </summary>
    /// <remarks>
    /// This reads every character in the file. A file holding text for more than one language,
    /// such as a shared localization file, returns the union of every language's characters, not
    /// just one. Pass a file containing only the characters you want covered for a tighter range.
    /// </remarks>
    /// <param name="fileName">The path to the text file to analyze.</param>
    /// <returns>A comma-separated range string covering all characters found in the file.</returns>
    public static string GenerateRangesFromFile(string fileName)
    {
        var text = System.IO.File.ReadAllText(fileName);
        var uniqueValues = new System.Collections.Generic.HashSet<int>();
        foreach (var c in text)
        {
            uniqueValues.Add((int)c);
        }

        var ordered = uniqueValues.OrderBy(item => item).ToList();
        var builder = new System.Text.StringBuilder();

        void AppendRange(int start, int end)
        {
            if(builder.Length > 0)
            {
                builder.Append(',');
            }
            if(start == end)
            {
                builder.Append(start);
            }
            else
            {
                builder.Append(start).Append('-').Append(end);
            }
        }

        int currentStart = -1;
        int previous = -1;
        foreach(var val in ordered)
        {
            if(currentStart == -1)
            {
                currentStart = previous = val;
            }
            else if(val == previous + 1)
            {
                previous = val;
            }
            else
            {
                AppendRange(currentStart, previous);
                currentStart = previous = val;
            }
        }

        if(currentStart != -1)
        {
            AppendRange(currentStart, previous);
        }

        return builder.ToString();
    }

    /// <summary>
    /// Gets the font cache file name for this configuration, based on all
    /// font properties that affect rendering (size, name, outline, smoothing, style).
    /// </summary>
    public string FontCacheFileName
    {
        get
        {
            return GetFontCacheFileNameFor(
                FontSize,
                FontName,
                OutlineThickness,
                UseSmoothing,
                IsItalic,
                IsBold,
                FontFileAsReferenced ?? FontFile,
                HasDropshadow,
                DropshadowOffsetX,
                DropshadowOffsetY,
                DropshadowBlur,
                DropshadowRed,
                DropshadowGreen,
                DropshadowBlue,
                DropshadowAlpha,
                IncludePathHashInCacheName);
        }

    }

    /// <summary>
    /// Generates a deterministic font cache file name based on font properties.
    /// The file name encodes all properties that affect rendering so that
    /// different font configurations produce different cache files.
    /// </summary>
    /// <param name="fontSize">The font size in points. A whole-number value produces the same file
    /// name as the equivalent int did before fractional sizes were supported (#4304); a fractional
    /// value produces a distinct name from either neighboring whole number.</param>
    /// <param name="fontName">The font family name.</param>
    /// <param name="outline">The outline thickness.</param>
    /// <param name="useFontSmoothing">Whether font smoothing is enabled.</param>
    /// <param name="isItalic">Whether the font is italic.</param>
    /// <param name="isBold">Whether the font is bold.</param>
    /// <param name="fontFilePath">Optional .ttf file path. When set, the file name (without extension) is used
    /// as the font name and a "_ttf" suffix is appended to prevent collision with same-named system fonts.</param>
    /// <param name="hasDropshadow">Whether the font has a dropshadow. When false, the other dropshadow values are ignored.</param>
    /// <param name="dropshadowOffsetX">The dropshadow's horizontal offset.</param>
    /// <param name="dropshadowOffsetY">The dropshadow's vertical offset.</param>
    /// <param name="dropshadowBlur">The dropshadow's blur radius.</param>
    /// <param name="dropshadowRed">The dropshadow color's red component.</param>
    /// <param name="dropshadowGreen">The dropshadow color's green component.</param>
    /// <param name="dropshadowBlue">The dropshadow color's blue component.</param>
    /// <param name="dropshadowAlpha">The dropshadow color's alpha component.</param>
    /// <param name="includePathHash">Whether a font file's name carries a hash of <paramref name="fontFilePath"/>
    /// (#6007). Ignored for system fonts. Left false for projects below <c>GumxVersions.FontCachePathHash</c>.</param>
    /// <returns>A relative file path under "FontCache/" suitable for caching this font.</returns>
    public static string GetFontCacheFileNameFor(float fontSize, string fontName, int outline, bool useFontSmoothing,
        bool isItalic = false, bool isBold = false, string? fontFilePath = null,
        bool hasDropshadow = false, float dropshadowOffsetX = 0f, float dropshadowOffsetY = 0f,
        float dropshadowBlur = 0f, byte dropshadowRed = 0, byte dropshadowGreen = 0, byte dropshadowBlue = 0,
        byte dropshadowAlpha = 0, bool includePathHash = false)
    {
        string fileName;

        string effectiveFontName;
        bool isFromFile = !string.IsNullOrEmpty(fontFilePath);

        if(isFromFile)
        {
            // A project saved on Windows stores backslashes, which are file-name characters on
            // macOS/Linux, so the stem is taken from the path with the slashes normalized.
            effectiveFontName = Path.GetFileNameWithoutExtension(fontFilePath!.Replace('\\', '/'))!;
        }
        else
        {
            effectiveFontName = fontName;
        }

        // don't allow some characters in the file name:
        effectiveFontName = effectiveFontName.Replace(' ', '_');

        fileName = "Font" + FormatCacheKeyFloat(fontSize) + effectiveFontName;

        if(isFromFile)
        {
            fileName += "_ttf";

            if (includePathHash)
            {
                fileName += "_" + GetPathHash(fontFilePath!);
            }
        }
        if (outline != 0)
        {
            fileName += "_o" + outline;
        }

        if(useFontSmoothing == false)
        {
            fileName += "_noSmooth";
        }

        if(isItalic)
        {
            fileName += "_Italic";
        }

        if(isBold)
        {
            fileName += "_Bold";
        }

        if (hasDropshadow)
        {
            // Issue #4001: the shadow is drawn at runtime as a separate silhouette, offset and
            // tinted at draw time, so offset and color no longer affect the baked atlas and are
            // deliberately excluded from the cache key (including them forced needless regeneration
            // on every tweak). Only blur, which shapes the baked silhouette, remains.
            fileName += "_ds" + FormatCacheKeyFloat(dropshadowBlur);
        }

        fileName += ".fnt";

        fileName = System.IO.Path.Combine("FontCache", fileName);

        return fileName;
    }

    /// <summary>
    /// Eight hex digits that identify a font file by the path it was referenced with, so two files
    /// with the same name in different folders get different cache names (#6007). The slash direction
    /// is ignored but case is not, matching how a per-font range entry finds its font. FNV-1a, not
    /// <see cref="string.GetHashCode()"/>, because the tool and the game must compute the same value
    /// and string hashing is randomized per process.
    /// </summary>
    private static string GetPathHash(string fontFilePath)
    {
        string normalized = fontFilePath.Trim().Replace('\\', '/');

        uint hash = 2166136261;
        foreach (byte value in System.Text.Encoding.UTF8.GetBytes(normalized))
        {
            hash ^= value;
            hash = unchecked(hash * 16777619);
        }

        return hash.ToString("x8", System.Globalization.CultureInfo.InvariantCulture);
    }

    private static string FormatCacheKeyFloat(float value)
    {
        return value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
    }


}
