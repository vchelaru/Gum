#pragma warning disable xUnit1031 // The helpers create projects synchronously; nothing here can deadlock (no synchronization context).
using Gum.ProjectServices.CodeGeneration;
using Shouldly;

namespace Gum.ProjectServices.Tests;

/// <summary>The theme chosen for a new project, on every platform.</summary>
public class NewProjectThemeTests : NewProjectServiceTestBase
{
    [Fact]
    public async Task Execute_EveryTheme_OnARotatingPlatform_LoadsWithEveryFontItUsesAndTheCodeProjectAroundIt()
    {
        string[] themes = ThemeNames(ThemesRoot);
        themes.Length.ShouldBeGreaterThanOrEqualTo(8);

        // A theme's files do not depend on the platform, so each theme takes the next platform in turn: every theme and
        // every platform is covered without the cost of the cross product (each creation copies the theme's fonts).
        string[] allThemes = themes.Append("Standard").ToArray();
        List<string> missingFonts = new();
        for (int i = 0; i < allThemes.Length; i++)
        {
            string theme = allThemes[i];
            (string name, HostPlatform platform) = Platforms.ElementAt(i % Platforms.Count());
            string folderName = $"{theme}_{name}";
            string label = $"theme={theme} platform={name}";
            NewProjectResult result = await Run(Request(name, folderName, theme: theme, channel: WorkingChannel(name)));

            result.Files.Success.ShouldBeTrue(label + " " + result.Files.ErrorMessage);
            string gumProjectFile = Path.Combine(Game(folderName), NewProjectLayout.GetGumProjectFile(platform, useXmlFormat: false));
            string gumFolder = Path.GetDirectoryName(gumProjectFile)!;
            File.Exists(gumProjectFile).ShouldBeTrue(label);
            Gum.DataTypes.GumProjectSave project = Gum.DataTypes.GumProjectSave.Load(gumProjectFile);
            project.Screens.Count.ShouldBe(1, label);
            project.Components.Count.ShouldBeGreaterThan(10, label);
            missingFonts.AddRange(MissingCachedFonts.Find(gumProjectFile).Select(fileName => $"{label}: {fileName}"));

            if (theme != "Standard")
            {
                string[] expectedFonts = Directory.GetFiles(Path.Combine(ThemesRoot, theme, "FontCache")).Select(Path.GetFileName).Order().ToArray()!;
                string[] actualFonts = Directory.GetFiles(Path.Combine(gumFolder, "FontCache")).Select(Path.GetFileName).Order().ToArray()!;
                actualFonts.ShouldBe(expectedFonts, label);
                Directory.GetFiles(Path.Combine(gumFolder, "Fonts")).Length.ShouldBe(
                    Directory.GetFiles(Path.Combine(ThemesRoot, theme, "Fonts")).Length, label);
            }

            string csproj = File.ReadAllText(Path.Combine(Game(folderName), folderName + ".csproj"));
            // The web SDK serves and publishes wwwroot by itself; every other project copies its content to the output.
            bool copiesContent = platform != HostPlatform.KniWeb;
            csproj.Contains(@"Content\**\*.*").ShouldBe(copiesContent, label);
            csproj.Contains("CopyToOutputDirectory").ShouldBe(copiesContent, label);
            Directory.Delete(Game(folderName), recursive: true);
        }

        missingFonts.ShouldBeEmpty();
    }

    // The empty template's Standards also name a font, and `new` without --platform writes the same Gum project.
    [Theory]
    [InlineData(null)]
    [InlineData("raylib")]
    public async Task Execute_EmptyTemplate_ShipsEveryFontItsContentUsesInFontCache(string? platform)
    {
        NewProjectResult result = await Run(Request(platform, template: "empty"));

        result.Files.Success.ShouldBeTrue(result.Files.ErrorMessage);
        MissingCachedFonts.Find(result.Files.GumProjectPath!).ShouldBeEmpty();
    }

    [Fact]
    public async Task Execute_ThemeStandard_WritesTheSameFilesAsNoTheme()
    {
        NewProjectResult plain = await Run(Request("monogame", "Plain"));
        NewProjectResult standard = await Run(Request("monogame", "Std", theme: "Standard"));

        plain.Files.Success.ShouldBeTrue(plain.Files.ErrorMessage);
        standard.Files.Success.ShouldBeTrue(standard.Files.ErrorMessage);
        RelativeFiles(Game("Std")).Select(file => file.Replace("Std", "Plain")).Order().ShouldBe(RelativeFiles(Game("Plain")).Order());
    }

    [Fact]
    public async Task Execute_ThemeNameInAnotherCase_WritesTheThemesFonts()
    {
        NewProjectResult result = await Run(Request("raylib", theme: "bUbBlEgUm"));

        result.Files.Success.ShouldBeTrue(result.Files.ErrorMessage);
        string cache = Path.Combine(Game(), "Content", "GumProject", "FontCache");
        Directory.GetFiles(cache).Select(Path.GetFileName).Order()
            .ShouldBe(Directory.GetFiles(Path.Combine(ThemesRoot, "Bubblegum", "FontCache")).Select(Path.GetFileName).Order());
    }
}
