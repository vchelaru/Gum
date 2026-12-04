using System;
using System.Collections.Generic;
using System.CommandLine;
using System.CommandLine.Parsing;
using System.Globalization;
using System.Linq;
using Gum.ProjectServices.FontGeneration;

namespace Gum.Cli.Commands;

/// <summary>
/// The <c>--font</c>, <c>--size</c>, <c>--bold</c>, <c>--italic</c> and <c>--outline</c> options that name
/// fonts no element uses, shared by <c>gumcli fonts</c> (which bakes them) and <c>gumcli pack</c> (which bundles them).
/// </summary>
internal sealed class ExtraFontOptions
{
    private readonly Option<string?> _font;
    // --size and --outline are read as text and parsed in TryRead, so a non-number exits 2 like every
    // other bad argument instead of System.CommandLine's parse-error exit 1.
    private readonly Option<string[]> _size;
    private readonly Option<bool> _bold;
    private readonly Option<bool> _italic;
    private readonly Option<string?> _outline;

    /// <param name="verb">What the command does with the fonts, as in "Also {verb} this font".</param>
    public ExtraFontOptions(string verb)
    {
        _font = new Option<string?>(
            "--font",
            $"Also {verb} this font, which no element needs to use: a system font family or a .ttf/.otf path relative to the project. Requires --size.");
        _size = new Option<string[]>(
            "--size",
            $"Font size(s) to {verb} for --font, for example --size 18 24 30. Repeat the option or list several sizes.")
        {
            AllowMultipleArgumentsPerToken = true
        };
        _bold = new Option<bool>("--bold", $"{Capitalize(verb)} the --font sizes bold.");
        _italic = new Option<bool>("--italic", $"{Capitalize(verb)} the --font sizes italic.");
        _outline = new Option<string?>("--outline", "Outline thickness in pixels for the --font sizes. Default is 0.");
    }

    public void AddTo(Command command)
    {
        command.AddOption(_font);
        command.AddOption(_size);
        command.AddOption(_bold);
        command.AddOption(_italic);
        command.AddOption(_outline);
    }

    /// <summary>
    /// Reads the options into one request per distinct size; empty when <c>--font</c> is not given.
    /// </summary>
    /// <returns>The error to print (the command exits 2), or null.</returns>
    public string? TryRead(ParseResult parseResult, out List<ExtraFontRequest> requests)
    {
        requests = new List<ExtraFontRequest>();
        string? font = parseResult.GetValueForOption(_font);
        string[] sizeTexts = parseResult.GetValueForOption(_size) ?? Array.Empty<string>();
        bool isBold = parseResult.GetValueForOption(_bold);
        bool isItalic = parseResult.GetValueForOption(_italic);
        string? outlineText = parseResult.GetValueForOption(_outline);

        List<int> sizes = new List<int>();
        foreach (string sizeText in sizeTexts)
        {
            if (!int.TryParse(sizeText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int size) || size <= 0)
            {
                return $"--size must be a whole number greater than zero, but was '{sizeText}'.";
            }

            sizes.Add(size);
        }

        int outline = 0;
        if (outlineText != null &&
            (!int.TryParse(outlineText, NumberStyles.Integer, CultureInfo.InvariantCulture, out outline) || outline < 0))
        {
            return $"--outline must be a whole number of zero or more, but was '{outlineText}'.";
        }

        if (string.IsNullOrWhiteSpace(font))
        {
            if (sizes.Count > 0 || isBold || isItalic || outline != 0)
            {
                return "--size, --bold, --italic and --outline need --font to say which font to use.";
            }

            return null;
        }

        if (sizes.Count == 0)
        {
            return "--font needs at least one --size.";
        }

        foreach (int size in sizes.Distinct())
        {
            requests.Add(new ExtraFontRequest(font, size, isBold, isItalic, outline));
        }

        return null;
    }

    /// <summary>
    /// The <c>gumcli fonts</c> command line that bakes <paramref name="requests"/>, all of which share one font and style.
    /// </summary>
    public static string ToFontsCommandLine(string projectPath, IReadOnlyList<ExtraFontRequest> requests)
    {
        ExtraFontRequest first = requests[0];
        string line = $"gumcli fonts {Quote(projectPath)} --font {Quote(first.FontName)} --size " +
            string.Join(" ", requests.Select(request => request.FontSize.ToString(CultureInfo.InvariantCulture)));
        if (first.IsBold)
        {
            line += " --bold";
        }
        if (first.IsItalic)
        {
            line += " --italic";
        }
        if (first.OutlineThickness != 0)
        {
            line += " --outline " + first.OutlineThickness.ToString(CultureInfo.InvariantCulture);
        }
        return line;
    }

    private static string Quote(string value) => value.Contains(' ') ? $"\"{value}\"" : value;

    private static string Capitalize(string value) => char.ToUpperInvariant(value[0]) + value.Substring(1);
}
