using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using RenderingLibrary.Graphics;
using Shouldly;

namespace Gum.ProjectServices.Tests;

/// <summary>
/// A theme's PasswordBox placeholder uses TextOverflowVerticalMode.TruncateLine so a long placeholder ends in an
/// ellipsis. TruncateLine keeps only the lines whose bitmap-font line height fits the Text's Height, so a
/// placeholder shorter than one line of its font draws nothing on MonoGame, KNI, FNA and raylib (Skia measures
/// lines differently and still drew it).
/// </summary>
public class PasswordBoxPlaceholderTemplateTests
{
    private const string Placeholder = "PlaceholderTextInstance";

    public static IEnumerable<object[]> ThemeNames => new[]
    {
        "Bubblegum", "DarkPro", "Editor", "ForestGlade", "Hazard", "Meadow", "Neon", "Retro95"
    }.Select(name => new object[] { name });

    [Theory]
    [MemberData(nameof(ThemeNames))]
    public void TruncatingPlaceholder_ShouldBeAtLeastOneFontLineTall(string themeName)
    {
        StandardElementsManager.Self.Initialize();
        string themeDir = Path.Combine(FindRepoRoot(), "Tools", "Gum.ProjectServices", "Templates", "FormsThemes", themeName);
        ProjectLoadResult result = new ProjectLoader().Load(Path.Combine(themeDir, "GumProject.gumx"));
        result.Success.ShouldBeTrue();

        ComponentSave passwordBox = result.Project!.Components.Single(c => c.Name == $"{themeName}/PasswordBox");
        StateSave state = passwordBox.DefaultState!;

        object? overflow = state.GetValue($"{Placeholder}.TextOverflowVerticalMode");
        if (overflow == null || Convert.ToInt32(overflow) != (int)TextOverflowVerticalMode.TruncateLine)
        {
            return;
        }

        float placeholderHeight = GetHeight(state, Placeholder);
        int fontSize = Convert.ToInt32(state.GetValue($"{Placeholder}.FontSize"));
        string fontName = Path.GetFileNameWithoutExtension((string)state.GetValue($"{Placeholder}.Font")!);
        int lineHeight = ReadLineHeight(Path.Combine(themeDir, "FontCache"), fontSize, fontName);

        placeholderHeight.ShouldBeGreaterThanOrEqualTo(lineHeight,
            $"{themeName}/PasswordBox's placeholder is {placeholderHeight} tall but its font's line is {lineHeight}, " +
            "so TruncateLine drops the only line and the placeholder never draws");
    }

    // Walks Parent up to the component, supporting only the units these templates use.
    private static float GetHeight(StateSave state, string? instanceName)
    {
        string prefix = instanceName == null ? "" : instanceName + ".";
        float height = Convert.ToSingle(state.GetValue(prefix + "Height"));
        object? unitsValue = state.GetValue(prefix + "HeightUnits");
        DimensionUnitType units = unitsValue == null ? DimensionUnitType.Absolute : (DimensionUnitType)Convert.ToInt32(unitsValue);

        if (units == DimensionUnitType.Absolute)
        {
            return height;
        }
        units.ShouldBe(DimensionUnitType.RelativeToParent, $"unsupported HeightUnits on {prefix}Height");
        string? parent = instanceName == null ? null : state.GetValue(prefix + "Parent") as string;
        instanceName.ShouldNotBeNull("the component itself must have an absolute height");
        return GetHeight(state, parent) + height;
    }

    private static int ReadLineHeight(string fontCacheDir, int fontSize, string fontName)
    {
        Regex plainStyle = new Regex($"^Font{fontSize}{Regex.Escape(fontName)}_ttf_[0-9a-f]+\\.fnt$");
        string fntFile = Directory.GetFiles(fontCacheDir, "*.fnt")
            .Single(file => plainStyle.IsMatch(Path.GetFileName(file)));
        Match match = Regex.Match(File.ReadAllText(fntFile), @"lineHeight=(\d+)");
        match.Success.ShouldBeTrue(fntFile);
        return int.Parse(match.Groups[1].Value);
    }

    private static string FindRepoRoot()
    {
        string current = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(current, "Tools", "Gum.ProjectServices", "Templates")))
        {
            current = Path.GetDirectoryName(current) ?? throw new DirectoryNotFoundException("Repo root not found");
        }
        return current;
    }
}
