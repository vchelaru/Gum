using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Gum.GueDeriving;
using Gum.Wireframe;
using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Fonts;
using ToolsUtilities;

namespace Gum.Plugins.InternalPlugins.EditorTab.Services;

/// <summary>Says, for the log, which canvas texts a font with no known source draws and what font each asked for.</summary>
internal static class UnsourcedTextFonts
{
    /// <summary>One description for each text in <paramref name="shown"/> or inside one of them that <paramref name="font"/> draws.</summary>
    public static IReadOnlyList<string> Describe(IEnumerable<GraphicalUiElement> shown, BitmapFont font)
    {
        List<string> descriptions = new List<string>();
        HashSet<GraphicalUiElement> visited = new HashSet<GraphicalUiElement>();
        Stack<GraphicalUiElement> left = new Stack<GraphicalUiElement>(shown);
        while (left.TryPop(out GraphicalUiElement? element))
        {
            if (!visited.Add(element))
            {
                continue;
            }
            foreach (GraphicalUiElement child in element.Children)
            {
                left.Push(child);
            }
            if (element is TextRuntime textRuntime && element.RenderableComponent is Text text && text.BitmapFont == font)
            {
                descriptions.Add($"\"{element.Name}\" {Describe(textRuntime, font)}");
            }
        }
        return descriptions;
    }

    private static string Describe(TextRuntime text, BitmapFont font)
    {
        if (font != Text.DefaultBitmapFont)
        {
            return $"uses the ready-made font file {font.FontFile}";
        }

        string? wanted = text.UseCustomFont ? text.CustomFontFile : text.Font;
        if (string.IsNullOrEmpty(wanted))
        {
            return "has no font set and draws the default font";
        }
        if (!text.UseCustomFont && !BmfcSave.IsFontFilePath(wanted))
        {
            return $"wants the font \"{wanted}\" at size {text.FontSize}, which could not be made or is not made yet (see font.output), and draws the default font";
        }

        string file = FileManager.Standardize(wanted, preserveCase: true, makeAbsolute: true);
        string reason = File.Exists(file) ? "which could not be used or is not made yet (see font.output)" : "which does not exist";
        return $"wants the font file {file} at size {text.FontSize}, {reason}, and draws the default font";
    }
}
