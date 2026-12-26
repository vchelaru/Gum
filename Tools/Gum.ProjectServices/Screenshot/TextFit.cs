using System;
using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.Wireframe;
using RenderingLibrary.Graphics;

namespace Gum.ProjectServices.Screenshot;

/// <summary>
/// A text that does not fit as it is drawn: <see cref="BrokenWord"/>, <see cref="CutOffText"/> or
/// <see cref="SpilledText"/>.
/// </summary>
/// <param name="Instance">The path of the text from the element that was laid out, such as <c>Play.TextInstance</c>.</param>
public abstract record TextProblem(string Instance);

/// <summary>
/// A word that continues on the next line, because it is wider than the text.
/// </summary>
/// <param name="Instance">The path of the text.</param>
/// <param name="Word">The whole word.</param>
/// <param name="Width">The width the text has for a line.</param>
/// <param name="NeededWidth">The width the word needs, in whole pixels.</param>
public record BrokenWord(string Instance, string Word, float Width, float NeededWidth) : TextProblem(Instance);

/// <summary>
/// A text whose end is not drawn, because of its height or its line limit.
/// </summary>
/// <param name="Instance">The path of the text.</param>
/// <param name="MissingText">What is not drawn.</param>
/// <param name="Lines">The number of lines that are drawn.</param>
/// <param name="NeededLines">The number of lines the whole text has at this width.</param>
/// <param name="NeededHeight">The height of those lines, in whole pixels.</param>
/// <param name="NeededWidth">The width that puts the whole text on one line, in whole pixels, or null when it has line breaks.</param>
public record CutOffText(string Instance, string MissingText, int Lines, int NeededLines, float NeededHeight, float? NeededWidth)
    : TextProblem(Instance);

/// <summary>
/// Finds the texts of a laid out element that do not fit, from the lines the text itself wrapped for drawing.
/// </summary>
internal static class TextFit
{
    private const char ZeroWidthSpace = (char)0x200B;

    /// <summary>
    /// The problems of every visible text in <paramref name="element"/>, those inside its component instances included.
    /// </summary>
    public static List<TextProblem> Find(string elementName, GraphicalUiElement element,
        Func<GraphicalUiElement, LayoutRectangle> getBounds)
    {
        List<TextProblem> problems = new List<TextProblem>();
        AddProblems(problems, element, elementName, pathPrefix: "", new TextSpill(elementName, element, getBounds));
        return problems;
    }

    private static void AddProblems(List<TextProblem> problems, GraphicalUiElement element, string path, string pathPrefix, TextSpill spill)
    {
        if (element.AbsoluteVisible && element.RenderableComponent is IFormsText text)
        {
            problems.AddRange(Read(path, text));
            if (spill.Find(path, element, text) is { } spilled)
            {
                problems.Add(spilled);
            }
        }
        foreach (GraphicalUiElement item in element.ContainedElements)
        {
            if (item.Tag is InstanceSave instance)
            {
                AddProblems(problems, item, pathPrefix + instance.Name, pathPrefix + instance.Name + ".", spill);
            }
        }
    }

    private static IEnumerable<TextProblem> Read(string path, IFormsText text)
    {
        List<string> lines = text.WrappedText.ToList();
        (List<string> allLines, float allLinesHeight) = WrapWithoutLimits(text);
        // Skia keeps the markup in RawText. Its lines never have it.
        string source = text.StoredMarkupText != null && text.StoredMarkupText == text.RawText
            ? string.Concat(allLines)
            : (text.RawText ?? "").Replace("\r\n", "\n");

        // Where each line starts in the source, and where the drawn text ends.
        List<int> lineStarts = new List<int>();
        int end = 0;
        foreach (string line in lines)
        {
            // Wrapping at a zero-width space drops it.
            while (end < source.Length && source[end] == ZeroWidthSpace && !line.StartsWith(ZeroWidthSpace))
            {
                end++;
            }
            lineStarts.Add(end);
            // Only an ellipsis is not in the source.
            end += line.AsSpan().CommonPrefixLength(source.AsSpan(end));
        }

        foreach ((int start, string word) in FindBrokenWords(source, lineStarts))
        {
            yield return new BrokenWord(path, word, text.GetLineWrapWidth() ?? 0, Measure(text, word, start));
        }
        string missing = source.Substring(end).Trim();
        if (missing.Length > 0)
        {
            yield return new CutOffText(path, missing, lines.Count, allLines.Count, MathF.Ceiling(allLinesHeight),
                MandatoryLineBreak.Contains(source) ? null : Measure(text, source, 0));
        }
    }

    private static IEnumerable<(int Start, string Word)> FindBrokenWords(string source, List<int> lineStarts)
    {
        UnicodeLineBreaker breaker = new UnicodeLineBreaker(source);
        List<(int, string)> words = new List<(int, string)>();
        int start = 0;
        while (breaker.NextBreak(out LineBreakOpportunity lineBreak))
        {
            // Without the line break it can end with.
            string word = source.Substring(start, lineBreak.PositionMeasure - start).TrimEnd();
            if (lineStarts.Any(lineStart => lineStart > start && lineStart < start + word.Length))
            {
                words.Add((start, word));
            }
            start = lineBreak.PositionWrap;
        }
        return words;
    }

    // The text wraps itself, so this is what it draws in a box that is tall enough.
    private static (List<string> Lines, float Height) WrapWithoutLimits(IFormsText text)
    {
        int? maxLines = text.MaxNumberOfLines;
        TextOverflowVerticalMode mode = text.TextOverflowVerticalMode;
        text.MaxNumberOfLines = null;
        text.TextOverflowVerticalMode = TextOverflowVerticalMode.SpillOver;
        try
        {
            text.UpdatePreRenderDimensions();
            return (text.WrappedText.ToList(), text.WrappedTextHeight);
        }
        finally
        {
            text.MaxNumberOfLines = maxLines;
            text.TextOverflowVerticalMode = mode;
            text.UpdatePreRenderDimensions();
        }
    }

    private static float Measure(IWrappedText text, string value, int start) =>
        MathF.Ceiling(text.MeasureString(value, start) * text.WordWrapFontScale);
}
