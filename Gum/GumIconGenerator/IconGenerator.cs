using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;

namespace GumIconGenerator;

/// <summary>
/// Builds <c>Gum/Themes/GumIcons.xaml</c> (one <c>PathGeometry</c> per icon, plus a <c>.Secondary</c>
/// one for a two-tone icon) and <c>Gum/Themes/GumIconKind.g.cs</c> from every SVG in
/// <c>Gum/Content/Svg</c> (key: the file name) and <c>Gum/Content/Svg/Lucide</c> (key: the Lucide
/// name in PascalCase, "clipboard-paste" becoming "ClipboardPaste").
/// </summary>
public static class IconGenerator
{
    /// <summary>Writes both files. The only argument, optional, is the <c>Gum</c> folder.</summary>
    public static int Main(string[] args)
    {
        string gumDirectory = args.Length > 0 ? Path.GetFullPath(args[0]) : FindGumDirectory();
        GeneratedIcons generated = Generate(gumDirectory);
        File.WriteAllText(XamlPath(gumDirectory), generated.Xaml, new UTF8Encoding(false));
        File.WriteAllText(EnumPath(gumDirectory), generated.Enum, new UTF8Encoding(false));
        Console.WriteLine($"Wrote {generated.Count} icon(s) to {XamlPath(gumDirectory)}");
        return 0;
    }

    /// <summary>The generated geometry file under <paramref name="gumDirectory"/>.</summary>
    public static string XamlPath(string gumDirectory) => Path.Combine(gumDirectory, "Themes", "GumIcons.xaml");

    /// <summary>The generated enum file under <paramref name="gumDirectory"/>.</summary>
    public static string EnumPath(string gumDirectory) => Path.Combine(gumDirectory, "Themes", "GumIconKind.g.cs");

    /// <summary>The contents of both generated files for the SVGs under <paramref name="gumDirectory"/>.</summary>
    public static GeneratedIcons Generate(string gumDirectory)
    {
        string svgDirectory = Path.Combine(gumDirectory, "Content", "Svg");
        List<(string Name, string Path)> sources = Directory.GetFiles(svgDirectory, "*.svg")
            .Select(path => (Path.GetFileNameWithoutExtension(path), path))
            .Concat(Directory.GetFiles(Path.Combine(svgDirectory, "Lucide"), "*.svg")
                .Select(path => (ToIconName(Path.GetFileNameWithoutExtension(path)), path)))
            .OrderBy(source => source.Item1, StringComparer.InvariantCulture)
            .ToList();

        StringBuilder xaml = new StringBuilder();
        xaml.Append("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n");
        xaml.Append("<!--Auto-generated icon geometries. Keys are filenames. Two-tone: add .Secondary.-->\n");
        xaml.Append("<!--This file is created by Gum/GumIconGenerator; do not edit it.-->\n");
        xaml.Append("<ResourceDictionary xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\">\n");
        List<(string, string, string)> items = new List<(string, string, string)>();
        foreach ((string name, string path) in sources)
        {
            IconGeometry icon = SvgIconConverter.Convert(File.ReadAllText(path));
            string key = GumIconKindWriter.MakeKey(name);
            AppendGeometry(xaml, key, icon.Primary ?? new IconFigures("", false));
            if (icon.Secondary != null)
            {
                AppendGeometry(xaml, key + ".Secondary", icon.Secondary);
            }
            items.Add((name, key, GumIconKindWriter.ToEnumToken(name, items)));
        }
        xaml.Append("</ResourceDictionary>\n");

        return new GeneratedIcons(xaml.ToString(), GumIconKindWriter.BuildEnumAndMap("Gum.Themes", "GumIconKind", items), items.Count);
    }

    /// <summary>The GumIcon key for a Lucide file name: "clipboard-paste" becomes "ClipboardPaste".</summary>
    public static string ToIconName(string lucideName) =>
        string.Concat(Regex.Split(lucideName, "[^A-Za-z0-9]+").Where(part => part.Length > 0)
            .Select(part => char.ToUpperInvariant(part[0]) + part.Substring(1)));

    private static void AppendGeometry(StringBuilder xaml, string key, IconFigures figures) =>
        xaml.Append($"  <PathGeometry FillRule=\"{(figures.IsEvenOdd ? "EvenOdd" : "Nonzero")}\" Figures=\"{SecurityElement.Escape(figures.Figures)}\" x:Key=\"{key}\" />\n");

    /// <summary>The repo's <c>Gum</c> folder, found above the working directory or the built executable.</summary>
    public static string FindGumDirectory()
    {
        foreach (string start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            for (DirectoryInfo? directory = new DirectoryInfo(start); directory != null; directory = directory.Parent)
            {
                if (Directory.Exists(Path.Combine(directory.FullName, "Gum", "Content", "Svg")))
                {
                    return Path.Combine(directory.FullName, "Gum");
                }
            }
        }
        throw new DirectoryNotFoundException("Found no Gum/Content/Svg above the working directory; pass the Gum folder as the argument.");
    }
}

/// <summary>The text of both generated files and how many icons they hold.</summary>
public sealed record GeneratedIcons(string Xaml, string Enum, int Count);
