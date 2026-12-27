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
/// TextOverflowVerticalMode.TruncateLine keeps only the lines that fully fit the Text's Height, on every backend.
/// A template Text shorter than one line of its font therefore draws nothing (the Meadow and Hazard PasswordBox
/// placeholders were 20 tall with 23 and 24 pixel lines). Checks every Text instance in each component's default state.
/// </summary>
public class TruncateLineTextHeightTemplateTests
{
    public static IEnumerable<object[]> TemplateFolders => new[]
    {
        "FormsTemplate",
        "FormsThemes/Base", "FormsThemes/Bubblegum", "FormsThemes/DarkPro", "FormsThemes/Editor", "FormsThemes/ForestGlade",
        "FormsThemes/Hazard", "FormsThemes/Meadow", "FormsThemes/Neon", "FormsThemes/Retro95"
    }.Select(name => new object[] { name });

    [Theory]
    [MemberData(nameof(TemplateFolders))]
    public void TruncateLineText_ShouldBeAtLeastOneFontLineTall(string templateFolder)
    {
        StandardElementsManager.Self.Initialize();
        string templateDir = Path.Combine(FindRepoRoot(), "Tools", "Gum.ProjectServices", "Templates",
            templateFolder.Replace('/', Path.DirectorySeparatorChar));
        ProjectLoadResult result = new ProjectLoader().Load(Path.Combine(templateDir, "GumProject.gumx"));
        result.Success.ShouldBeTrue();
        GumProjectSave project = result.Project!;
        StateSave textDefaults = project.StandardElements.Single(e => e.Name == "Text").DefaultState!;
        string fontCacheDir = Path.Combine(templateDir, "FontCache");

        List<string> tooShort = new List<string>();
        int checkedCount = 0;
        foreach (ComponentSave component in project.Components)
        {
            StateSave state = component.DefaultState!;
            foreach (InstanceSave instance in component.Instances.Where(i => i.BaseType == "Text"))
            {
                object? overflow = GetTextValue(state, textDefaults, instance.Name, "TextOverflowVerticalMode");
                if (overflow == null || Convert.ToInt32(overflow) != (int)TextOverflowVerticalMode.TruncateLine)
                {
                    continue;
                }
                checkedCount++;

                float height = GetHeight(state, instance.Name);
                int lineHeight = ReadLineHeight(fontCacheDir,
                    Convert.ToInt32(GetTextValue(state, textDefaults, instance.Name, "FontSize")),
                    (string)GetTextValue(state, textDefaults, instance.Name, "Font")!,
                    GetTextValue(state, textDefaults, instance.Name, "IsItalic") as bool? == true,
                    GetTextValue(state, textDefaults, instance.Name, "IsBold") as bool? == true);
                if (height < lineHeight)
                {
                    tooShort.Add($"{component.Name}.{instance.Name}: {height} tall, font line {lineHeight}");
                }
            }
        }

        checkedCount.ShouldBeGreaterThan(0, "every template has at least a DialogBox TruncateLine Text to check");
        tooShort.ShouldBeEmpty("TruncateLine drops a line that does not fully fit, so these Texts draw nothing");
    }

    private static object? GetTextValue(StateSave state, StateSave textDefaults, string instanceName, string variable) =>
        state.GetValue($"{instanceName}.{variable}") ?? textDefaults.GetValue(variable);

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
        instanceName.ShouldNotBeNull("the component itself must have an absolute height");
        string? parent = state.GetValue(prefix + "Parent") as string;
        return GetHeight(state, parent) + height;
    }

    private static int ReadLineHeight(string fontCacheDir, int fontSize, string font, bool isItalic, bool isBold)
    {
        string fontName = Path.GetFileNameWithoutExtension(font);
        string styleSuffix = (isItalic ? "_Italic" : "") + (isBold ? "_Bold" : "");
        Regex fileName = new Regex($"^Font{fontSize}{Regex.Escape(fontName)}_ttf_[0-9a-f]+{styleSuffix}\\.fnt$");
        string fntFile = Directory.GetFiles(fontCacheDir, "*.fnt")
            .Single(file => fileName.IsMatch(Path.GetFileName(file)));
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
