using Gum.Bundle;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Localization;
using Gum.ProjectServices;
using RenderingLibrary.Graphics.Fonts;
using Shouldly;

namespace Gum.Cli.Tests;

public class PackCommandTests : BaseTestClass
{
    [Fact]
    public void Pack_default_inclusion_includes_core_fontcache_and_external_files()
    {
        string projectPath = CreateProjectWithSpriteAndFont("DefaultIncl");
        string outputPath = Path.Combine(Path.GetDirectoryName(projectPath)!, "out.gumpkg");

        CliTestHelper result = CliTestHelper.Run("pack", projectPath, "-o", outputPath);

        result.ExitCode.ShouldBe(0);
        Dictionary<string, byte[]> entries = ReadBundleEntries(outputPath);
        entries.Keys.ShouldContain("Components/SpriteHolder.gucx");
        entries.Keys.ShouldContain("Textures/bg.png");
    }

    [Fact]
    public void Pack_includes_project_relative_Font_ttf_without_generated_font_cache()
    {
        string projectPath = CreateProjectWithTextFontFile("FontFile");
        string outputPath = Path.Combine(Path.GetDirectoryName(projectPath)!, "out.gumpkg");
        // A new project ships its default Text font baked; this project has never generated one.
        Directory.Delete(Path.Combine(Path.GetDirectoryName(projectPath)!, "FontCache"), recursive: true);

        CliTestHelper result = CliTestHelper.Run("pack", projectPath, "-o", outputPath);

        result.ExitCode.ShouldBe(0, result.StandardError);
        Dictionary<string, byte[]> entries = ReadBundleEntries(outputPath);
        entries.Keys.ShouldContain("Fonts/LiberationSans.ttf");
        entries.Keys.Any(entry => entry.StartsWith("FontCache/", StringComparison.Ordinal)).ShouldBeFalse();
    }

    // #8399: `gumcli fonts` writes <font>-shadow.fnt for a dropshadow Text and the runtime looks
    // for it by name; a bundle without it loads the Text with no shadow.
    [Theory]
    [InlineData("core,fontcache")]
    [InlineData("core,fontcache,external")]
    public void Pack_includes_the_shadow_fnt_of_a_dropshadow_Text(string include)
    {
        string projectPath = CreateProjectWithDropshadowText("ShadowFont");
        string projectDir = Path.GetDirectoryName(projectPath)!;
        string fntBase = Path.GetFileNameWithoutExtension(BmfcSave.GetFontCacheFileNameFor(
            18, "Arial", outline: 0, useFontSmoothing: true, hasDropshadow: true));
        string pageXml = $"page id=0 file=\"{fntBase}_0.png\"\n";
        WriteLooseFile(projectDir, $"FontCache/{fntBase}.fnt", "info face=\"Arial\" size=18\ncommon lineHeight=18 base=14 pages=1\n" + pageXml);
        WriteLooseFile(projectDir, $"FontCache/{fntBase}-shadow.fnt", "info face=\"Arial\" size=18\ncommon lineHeight=18 base=14 pages=1\n" + pageXml);
        File.WriteAllBytes(Path.Combine(projectDir, "FontCache", fntBase + "_0.png"), Convert.FromBase64String(AlphaRampPngBase64));
        string outputPath = Path.Combine(projectDir, "out.gumpkg");

        CliTestHelper result = CliTestHelper.Run("pack", projectPath, "-o", outputPath, "--include", include);

        result.ExitCode.ShouldBe(0, result.StandardError);
        Dictionary<string, byte[]> entries = ReadBundleEntries(outputPath);
        entries.Keys.ShouldContain($"FontCache/{fntBase}.fnt");
        entries.Keys.ShouldContain($"FontCache/{fntBase}_0.png");
        entries.Keys.ShouldContain($"FontCache/{fntBase}-shadow.fnt");
    }

    [Fact]
    public void Pack_exits_nonzero_when_referenced_file_missing()
    {
        string projectPath = CreateProjectWithMissingTexture("MissingFile");
        string outputPath = Path.Combine(Path.GetDirectoryName(projectPath)!, "out.gumpkg");

        CliTestHelper result = CliTestHelper.Run("pack", projectPath, "-o", outputPath);

        result.ExitCode.ShouldBe(1);
        File.Exists(outputPath).ShouldBeFalse();
    }

    // #8870: the bundle's hook serves only paths under the project folder, so a file outside it is
    // left for the game to load from disk instead of being reported missing.
    [Fact]
    public void Pack_leaves_out_an_existing_file_outside_the_project_folder_and_names_it()
    {
        string projectPath = CreateCleanProject("OutsideFile");
        string projectDir = Path.GetDirectoryName(projectPath)!;
        WriteSpriteHolderComponent(projectDir, sourceFileRelative: "../Outside/dot.png");
        AppendComponentReference(projectPath, "SpriteHolder");
        Directory.CreateDirectory(Path.Combine(TempDirectory, "Outside"));
        File.WriteAllBytes(Path.Combine(TempDirectory, "Outside", "dot.png"), Convert.FromBase64String(AlphaRampPngBase64));
        string outputPath = Path.Combine(projectDir, "out.gumpkg");

        CliTestHelper result = CliTestHelper.Run("pack", projectPath, "-o", outputPath);

        result.ExitCode.ShouldBe(0, result.StandardError);
        result.StandardError.ShouldNotContain("missing:");
        result.StandardError.ShouldContain("not bundled, outside the project folder: ../Outside/dot.png");
        Dictionary<string, byte[]> entries = ReadBundleEntries(outputPath);
        entries.Keys.ShouldContain("Components/SpriteHolder.gucx");
        entries.Keys.ShouldNotContain(key => key.Contains(".."));
    }

    // #8984: a game reads the listed design token files, so pack bundles them, and names one outside the project folder
    // the way it names any other file the hook cannot serve.
    [Theory]
    [InlineData("Tokens/Brand.tokens.json", true)]
    [InlineData("../SharedTokens/Brand.tokens.json", false)]
    public void Pack_bundles_design_token_files_and_names_one_outside_the_project_folder(string tokenPath, bool bundled)
    {
        string projectPath = CreateCleanProject(bundled ? "TokensInside" : "TokensOutside");
        string projectDir = Path.GetDirectoryName(projectPath)!;
        string gumxContent = File.ReadAllText(projectPath).Replace("</GumProjectSave>",
            $"  <DesignTokenFiles><DesignTokenFileReference Alias=\"Brand\" Path=\"{tokenPath}\" /></DesignTokenFiles>\n</GumProjectSave>");
        File.WriteAllText(projectPath, gumxContent);
        WriteLooseFile(projectDir, tokenPath, "{}");
        string outputPath = Path.Combine(projectDir, "out.gumpkg");

        CliTestHelper result = CliTestHelper.Run("pack", projectPath, "-o", outputPath);

        result.ExitCode.ShouldBe(0, result.StandardError);
        Dictionary<string, byte[]> entries = ReadBundleEntries(outputPath);
        if (bundled)
        {
            entries.Keys.ShouldContain(tokenPath);
        }
        else
        {
            result.StandardError.ShouldContain("not bundled, outside the project folder: " + tokenPath);
            entries.Keys.ShouldNotContain(key => key.Contains(".."));
        }
    }

    // The runtime's bundle hook collapses ".." before it looks up an entry, so the entry must use the collapsed path.
    [Fact]
    public void Pack_stores_a_path_with_dot_dot_inside_the_project_folder_under_its_collapsed_path()
    {
        string projectPath = CreateCleanProject("DotDotInside");
        string projectDir = Path.GetDirectoryName(projectPath)!;
        WriteSpriteHolderComponent(projectDir, sourceFileRelative: "Components/../Textures/bg.png");
        AppendComponentReference(projectPath, "SpriteHolder");
        Directory.CreateDirectory(Path.Combine(projectDir, "Textures"));
        File.WriteAllBytes(Path.Combine(projectDir, "Textures", "bg.png"), Convert.FromBase64String(AlphaRampPngBase64));
        string outputPath = Path.Combine(projectDir, "out.gumpkg");

        CliTestHelper result = CliTestHelper.Run("pack", projectPath, "-o", outputPath);

        result.ExitCode.ShouldBe(0, result.StandardError);
        ReadBundleEntries(outputPath).Keys.ShouldContain("Textures/bg.png");
    }

    [Fact]
    public void Pack_summary_counts_a_file_reached_through_two_spellings_once()
    {
        string projectPath = CreateProjectWithSpriteAndFont("TwoSpellings");
        string projectDir = Path.GetDirectoryName(projectPath)!;
        string holderXml = File.ReadAllText(Path.Combine(projectDir, "Components", "SpriteHolder.gucx"));
        File.WriteAllText(Path.Combine(projectDir, "Components", "OtherHolder.gucx"), holderXml
            .Replace("<Name>SpriteHolder</Name>", "<Name>OtherHolder</Name>")
            .Replace("Textures/bg.png", "Components/../Textures/bg.png"));
        AppendComponentReference(projectPath, "OtherHolder");
        string outputPath = Path.Combine(projectDir, "out.gumpkg");

        CliTestHelper result = CliTestHelper.Run("pack", projectPath, "-o", outputPath);

        result.ExitCode.ShouldBe(0, result.StandardError);
        int CountOf(string label) => int.Parse(System.Text.RegularExpressions.Regex
            .Match(result.StandardOutput, label + @":\s+(\d+)").Groups[1].Value);
        int packed = int.Parse(System.Text.RegularExpressions.Regex
            .Match(result.StandardOutput, @"Packed (\d+) files").Groups[1].Value);
        (CountOf("Core") + CountOf("FontCache") + CountOf("External")).ShouldBe(packed);
        CountOf("External").ShouldBe(1);
    }

    [Fact]
    public void Pack_leaves_out_an_fnt_page_outside_the_project_folder_and_names_it()
    {
        string projectPath = CreateProjectWithSpriteAndFont("OutsidePage");
        string projectDir = Path.GetDirectoryName(projectPath)!;
        WriteLooseFile(projectDir, "Fonts/Custom.fnt",
            "info face=\"Custom\" size=18\ncommon lineHeight=18 base=14 pages=1\npage id=0 file=\"../../OutsidePages/Custom_0.png\"\n");
        string holderPath = Path.Combine(projectDir, "Components", "SpriteHolder.gucx");
        File.WriteAllText(holderPath, File.ReadAllText(holderPath).Replace("Textures/bg.png", "Fonts/Custom.fnt"));
        Directory.CreateDirectory(Path.Combine(TempDirectory, "OutsidePages"));
        File.WriteAllBytes(Path.Combine(TempDirectory, "OutsidePages", "Custom_0.png"), Convert.FromBase64String(AlphaRampPngBase64));
        string outputPath = Path.Combine(projectDir, "out.gumpkg");

        CliTestHelper result = CliTestHelper.Run("pack", projectPath, "-o", outputPath);

        result.ExitCode.ShouldBe(0, result.StandardError);
        result.StandardError.ShouldContain("not bundled, outside the project folder: ../OutsidePages/Custom_0.png (referenced from: Fonts/Custom.fnt)");
        ReadBundleEntries(outputPath).Keys.ShouldContain("Fonts/Custom.fnt");
    }

    [Fact]
    public void Pack_exits_with_2_when_include_is_empty()
    {
        string projectPath = CreateCleanProject("EmptyInclude");
        string outputPath = Path.Combine(Path.GetDirectoryName(projectPath)!, "out.gumpkg");

        CliTestHelper result = CliTestHelper.Run("pack", projectPath, "-o", outputPath, "--include", "");

        result.ExitCode.ShouldBe(2);
        result.StandardError.ShouldContain("--include");
        File.Exists(outputPath).ShouldBeFalse();
    }

    [Fact]
    public void Pack_exits_with_2_when_include_value_is_unknown()
    {
        string projectPath = CreateCleanProject("BogusInclude");
        string outputPath = Path.Combine(Path.GetDirectoryName(projectPath)!, "out.gumpkg");

        CliTestHelper result = CliTestHelper.Run("pack", projectPath, "-o", outputPath, "--include", "bogus");

        result.ExitCode.ShouldBe(2);
        result.StandardError.ShouldContain("Unknown");
        File.Exists(outputPath).ShouldBeFalse();
    }

    [Fact]
    public void Pack_exits_with_2_when_project_file_does_not_exist()
    {
        string projectPath = Path.Combine(TempDirectory, "DoesNotExist", "Missing.gumx");

        CliTestHelper result = CliTestHelper.Run("pack", projectPath);

        result.ExitCode.ShouldBe(2);
    }

    [Fact]
    public void Pack_is_deterministic_across_invocations()
    {
        string projectPath = CreateProjectWithSpriteAndFont("Deterministic");
        string outputA = Path.Combine(Path.GetDirectoryName(projectPath)!, "a.gumpkg");
        string outputB = Path.Combine(Path.GetDirectoryName(projectPath)!, "b.gumpkg");

        CliTestHelper resultA = CliTestHelper.Run("pack", projectPath, "-o", outputA);
        CliTestHelper resultB = CliTestHelper.Run("pack", projectPath, "-o", outputB);

        resultA.ExitCode.ShouldBe(0);
        resultB.ExitCode.ShouldBe(0);
        byte[] bytesA = File.ReadAllBytes(outputA);
        byte[] bytesB = File.ReadAllBytes(outputB);
        bytesA.ShouldBe(bytesB);
    }

    [Fact]
    public void Pack_lists_missing_files_to_stderr()
    {
        string projectPath = CreateProjectWithMissingTexture("MissingStderr");
        string outputPath = Path.Combine(Path.GetDirectoryName(projectPath)!, "out.gumpkg");

        CliTestHelper result = CliTestHelper.Run("pack", projectPath, "-o", outputPath);

        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("Textures/missing.png");
    }

    [Fact]
    public void Pack_output_starts_with_GUMP_magic_and_version_byte()
    {
        string projectPath = CreateCleanProject("MagicByte");
        string outputPath = Path.Combine(Path.GetDirectoryName(projectPath)!, "out.gumpkg");

        CliTestHelper result = CliTestHelper.Run("pack", projectPath, "-o", outputPath);

        result.ExitCode.ShouldBe(0);
        byte[] bytes = File.ReadAllBytes(outputPath);
        bytes.Length.ShouldBeGreaterThanOrEqualTo(5);
        bytes[0].ShouldBe((byte)0x47);
        bytes[1].ShouldBe((byte)0x55);
        bytes[2].ShouldBe((byte)0x4D);
        bytes[3].ShouldBe((byte)0x50);
        bytes[4].ShouldBe(GumBundleFormat.CurrentVersion);
    }

    [Fact]
    public void Pack_summary_output_includes_counts_and_byte_sizes()
    {
        string projectPath = CreateProjectWithSpriteAndFont("Summary");
        string outputPath = Path.Combine(Path.GetDirectoryName(projectPath)!, "out.gumpkg");

        CliTestHelper result = CliTestHelper.Run("pack", projectPath, "-o", outputPath);

        result.ExitCode.ShouldBe(0);
        result.StandardOutput.ShouldContain("Packed");
        result.StandardOutput.ShouldContain("Core:");
        result.StandardOutput.ShouldContain("FontCache:");
        result.StandardOutput.ShouldContain("External:");
        result.StandardOutput.ShouldContain("Uncompressed:");
        result.StandardOutput.ShouldContain("Compressed:");
        result.StandardOutput.ShouldContain("Ratio:");
    }

    [Fact]
    public void Pack_with_core_and_external_excludes_fontcache()
    {
        string projectPath = CreateProjectWithSpriteAndFont("CoreExternal");
        string outputPath = Path.Combine(Path.GetDirectoryName(projectPath)!, "out.gumpkg");

        CliTestHelper result = CliTestHelper.Run("pack", projectPath, "-o", outputPath, "--include", "core,external");

        result.ExitCode.ShouldBe(0);
        Dictionary<string, byte[]> entries = ReadBundleEntries(outputPath);
        entries.Keys.ShouldContain("Components/SpriteHolder.gucx");
        entries.Keys.ShouldContain("Textures/bg.png");
        entries.Keys.Any(k => k.StartsWith("FontCache/")).ShouldBeFalse();
    }

    [Fact]
    public void Pack_with_core_only_excludes_fontcache_and_external()
    {
        string projectPath = CreateProjectWithSpriteAndFont("CoreOnly");
        string outputPath = Path.Combine(Path.GetDirectoryName(projectPath)!, "out.gumpkg");

        CliTestHelper result = CliTestHelper.Run("pack", projectPath, "-o", outputPath, "--include", "core");

        result.ExitCode.ShouldBe(0);
        Dictionary<string, byte[]> entries = ReadBundleEntries(outputPath);
        entries.Keys.ShouldNotContain("Textures/bg.png");
        entries.Keys.ShouldContain("Components/SpriteHolder.gucx");
    }

    [Fact]
    public void Pack_with_external_only_excludes_core_and_fontcache()
    {
        string projectPath = CreateProjectWithSpriteAndFont("ExternalOnly");
        string outputPath = Path.Combine(Path.GetDirectoryName(projectPath)!, "out.gumpkg");

        CliTestHelper result = CliTestHelper.Run("pack", projectPath, "-o", outputPath, "--include", "external");

        result.ExitCode.ShouldBe(0);
        Dictionary<string, byte[]> entries = ReadBundleEntries(outputPath);
        entries.Keys.ShouldContain("Textures/bg.png");
        entries.Keys.ShouldNotContain("Components/SpriteHolder.gucx");
        entries.Keys.Any(k => k.EndsWith(".gumx")).ShouldBeFalse();
    }

    [Fact]
    public void Pack_with_fontcache_only_produces_empty_bundle_when_project_has_no_fonts()
    {
        string projectPath = CreateProjectWithSpriteAndFont("FontCacheOnly");
        string outputPath = Path.Combine(Path.GetDirectoryName(projectPath)!, "out.gumpkg");

        CliTestHelper result = CliTestHelper.Run("pack", projectPath, "-o", outputPath, "--include", "fontcache");

        result.ExitCode.ShouldBe(0);
        Dictionary<string, byte[]> entries = ReadBundleEntries(outputPath);
        entries.Keys.ShouldNotContain("Components/SpriteHolder.gucx");
        entries.Keys.ShouldNotContain("Textures/bg.png");
    }

    [Fact]
    public void Pack_resolves_JSON_extensions_for_JSON_format_project()
    {
        // Regression guard for #4345: gumcli new -> convert-to-json -> pack must not report every
        // referenced screen/component/standard/behavior as missing because of a hardcoded XML extension.
        // "empty" template (not the default "forms" one): forms pulls in SourcePath-linked
        // behaviors that are only staged via `gumcli stage-forms-behaviors`, which is an
        // unrelated, pre-existing gap - not part of this JSON-extension regression.
        string projectDir = Path.Combine(TempDirectory, "JsonProject");
        string projectPath = Path.Combine(projectDir, "JsonProject.gumx");
        CliTestHelper.Run("new", projectPath, "--template", "empty").ExitCode.ShouldBe(0);
        // Without the XML originals, as in a JSON-only project: the old, broken extension resolution
        // would find the XML sibling and pass.
        string gumjPath = ProjectFiles.ConvertToJsonOnly(projectPath);
        string outputPath = Path.Combine(projectDir, "out.gumpkg");

        CliTestHelper result = CliTestHelper.Run("pack", gumjPath, "-o", outputPath, "--include", "core");

        result.StandardError.ShouldNotContain("missing:");
        result.ExitCode.ShouldBe(0);
        Dictionary<string, byte[]> entries = ReadBundleEntries(outputPath);
        entries.Keys.ShouldContain("JsonProject.gumj");
        entries.Keys.Any(k => k.EndsWith(".gutj")).ShouldBeTrue();
    }

    [Fact]
    public void Pack_of_JSON_project_with_core_keeps_every_element_and_behavior_file_byte_for_byte()
    {
        string projectDir = Path.Combine(TempDirectory, "Nested");
        string projectPath = Path.Combine(projectDir, "Nested.gumx");
        CliTestHelper.Run("new", projectPath, "--template", "empty").ExitCode.ShouldBe(0);
        string gumjPath = ProjectFiles.ConvertToJsonOnly(projectPath);
        GumProjectSave project = new ProjectLoader().Load(gumjPath).Project!;
        ComponentSave card = new ComponentSave { Name = "Cards/Card", BaseType = "Container" };
        card.States.Add(new StateSave { Name = "Default", ParentContainer = card });
        card.Instances.Add(new InstanceSave { Name = "Inner", BaseType = "Container", ParentContainer = card });
        card.Instances.Add(new InstanceSave { Name = "Label", BaseType = "Text", ParentContainer = card });
        card.DefaultState.SetValue("Label.Parent", "Inner", "string");
        card.DefaultState.SetValue("Inner.Label.Text", "Hi", "string");
        card.DefaultState.SetValue("Inner.MyPluginValue", 3, "int");
        project.Components.Add(card);
        project.ComponentReferences.Add(new ElementReference { Name = card.Name, ElementType = ElementType.Component });
        ScreenSave main = new ScreenSave { Name = "Menus/Main" };
        main.States.Add(new StateSave { Name = "Default", ParentContainer = main });
        main.Instances.Add(new InstanceSave { Name = "Card", BaseType = card.Name, ParentContainer = main });
        main.Instances.Add(new InstanceSave { Name = "Picture", BaseType = "Sprite", ParentContainer = main });
        main.DefaultState.SetValue("Card.Inner.Label.Text", "Override", "string");
        main.DefaultState.SetValue("Picture.SourceFile", "../Outside/a.png", "string");
        project.Screens.Add(main);
        project.ScreenReferences.Add(new ElementReference { Name = main.Name, ElementType = ElementType.Screen });
        project.BehaviorReferences.Add(new BehaviorReference { Name = "Toggle" });
        project.Save(gumjPath, saveElements: true);
        string behaviorPath = Path.Combine(projectDir, "Behaviors", "Toggle.behj");
        Directory.CreateDirectory(Path.GetDirectoryName(behaviorPath)!);
        new BehaviorSave { Name = "Toggle" }.Save(behaviorPath, useCompactFormat: true);
        string[] files = Directory.GetFiles(projectDir, "*.*j", SearchOption.AllDirectories);
        foreach (string file in files)
        {
            // Not how Gum writes it, so a pack that saves the file again instead of copying it shows.
            File.AppendAllText(file, " \n");
        }
        string outputPath = Path.Combine(TempDirectory, "out", "Nested.gumpkg");

        CliTestHelper result = CliTestHelper.Run("pack", gumjPath, "--include", "core", "-o", outputPath);

        result.ExitCode.ShouldBe(0, result.StandardError);
        result.StandardError.ShouldNotContain("missing:");
        result.StandardError.ShouldNotContain("not bundled");
        Dictionary<string, byte[]> entries = ReadBundleEntries(outputPath);
        entries.Keys.ShouldBe(files.Select(file => Path.GetRelativePath(projectDir, file).Replace('\\', '/')), ignoreOrder: true);
        entries.Keys.ShouldContain("Components/Cards/Card.gucj");
        entries.Keys.ShouldContain("Screens/Menus/Main.gusj");
        entries.Keys.ShouldContain("Behaviors/Toggle.behj");
        foreach (KeyValuePair<string, byte[]> entry in entries)
        {
            entry.Value.ShouldBe(File.ReadAllBytes(Path.Combine(projectDir, entry.Key)), entry.Key);
        }
    }

    // A bundle looks its keys up case-sensitively on every OS, so the spelling has to match the file's.
    [Theory]
    [InlineData("Menus/Options/Panel", true)]
    [InlineData("menus/options/panel", false)]
    public void Pack_on_any_OS_keys_subfolder_elements_with_forward_slashes_and_their_disk_case(string referenceName, bool isBundled)
    {
        string projectDir = Path.Combine(TempDirectory, "Cased");
        string gumjPath = Path.Combine(projectDir, "Cased.gumj");
        Directory.CreateDirectory(projectDir);
        GumProjectSave project = new GumProjectSave();
        project.ComponentReferences.Add(new ElementReference { Name = referenceName, ElementType = ElementType.Component });
        project.Save(gumjPath, saveElements: false);
        ComponentSave panel = new ComponentSave { Name = "Menus/Options/Panel", BaseType = "Container" };
        panel.States.Add(new StateSave { Name = "Default", ParentContainer = panel });
        string panelPath = Path.Combine(projectDir, "Components", "Menus", "Options", "Panel.gucj");
        Directory.CreateDirectory(Path.GetDirectoryName(panelPath)!);
        panel.Save(panelPath);
        string outputPath = Path.Combine(TempDirectory, "Cased.gumpkg");

        CliTestHelper result = CliTestHelper.Run("pack", gumjPath, "--include", "core", "-o", outputPath);

        result.ExitCode.ShouldBe(isBundled ? 0 : 1, result.StandardError);
        if (isBundled)
        {
            ReadBundleEntries(outputPath).Keys.ShouldBe(new[] { "Cased.gumj", "Components/Menus/Options/Panel.gucj" }, ignoreOrder: true);
        }
        else
        {
            result.StandardError.ShouldContain("missing: Components/menus/options/panel.gucj");
            File.Exists(outputPath).ShouldBeFalse();
        }
    }

    [Fact]
    public void Pack_of_JSON_format_project_loads_back_through_GumBundleLoader_Resolve()
    {
        // Regression guard for #4350: gumcli pack succeeding (and gumcli check passing) is not
        // proof the resulting .gumpkg can actually be loaded - GumBundleLoader.Resolve used to
        // hardcode ".gumx" for the bundle's internal project entry, so a bundle packed from a
        // JSON-format (.gumj) project failed to load with a FileNotFoundException even though
        // packing it reported success.
        string projectDir = Path.Combine(TempDirectory, "JsonLoadProject");
        string projectPath = Path.Combine(projectDir, "JsonLoadProject.gumx");
        CliTestHelper.Run("new", projectPath, "--template", "empty").ExitCode.ShouldBe(0);
        string gumjPath = ProjectFiles.ConvertToJsonOnly(projectPath);
        // GumBundleLoader.Resolve derives the internal project entry's base name from the
        // .gumpkg's own base name, so the two must match - use the project's name, not "out".
        string outputPath = Path.Combine(projectDir, "JsonLoadProject.gumpkg");

        CliTestHelper.Run("pack", gumjPath, "-o", outputPath, "--include", "core").ExitCode.ShouldBe(0);

        ProjectResolution resolution = GumBundleLoader.Resolve(outputPath);

        resolution.UsedBundle.ShouldBeTrue();
        resolution.ResolvedGumxPath.ShouldBe(Path.Combine(projectDir, "JsonLoadProject.gumj"));

        GumProjectSave? loaded = GumProjectSave.Load(resolution.ResolvedGumxPath, out GumLoadResult loadResult);

        loadResult.ErrorMessage.ShouldBeNullOrEmpty();
        loadResult.MissingFiles.ShouldBeEmpty();
        loaded.ShouldNotBeNull();
    }

    [Fact]
    public void Pack_bundles_csv_localization_so_the_bundle_loads_it_without_loose_files()
    {
        string projectPath = CreateCleanProject("CsvLocalization");
        string projectDir = Path.GetDirectoryName(projectPath)!;
        WriteLooseFile(projectDir, "Localization/Strings.csv", "ID,English,Spanish\nT_Hello,Hello,Hola\n");
        SetLocalizationFiles(projectPath, "Localization/Strings.csv");
        string bundlePath = Path.Combine(projectDir, "CsvLocalization.gumpkg");

        CliTestHelper.Run("pack", projectPath, "-o", bundlePath).ExitCode.ShouldBe(0);
        Directory.Delete(Path.Combine(projectDir, "Localization"), recursive: true);
        LocalizationService localization = LoadBundleLocalization(bundlePath, out List<string> warnings);

        warnings.ShouldBeEmpty();
        localization.CurrentLanguage = 2;
        localization.Translate("T_Hello").ShouldBe("Hola");
    }

    [Fact]
    public void Pack_bundles_resx_localization_and_satellites_so_the_bundle_loads_them_without_loose_files()
    {
        string projectPath = CreateCleanProject("ResxLocalization");
        string projectDir = Path.GetDirectoryName(projectPath)!;
        WriteLooseFile(projectDir, "Localization/Strings.resx", ResxWith("T_Hello", "Hello"));
        WriteLooseFile(projectDir, "Localization/Strings.es.resx", ResxWith("T_Hello", "Hola"));
        SetLocalizationFiles(projectPath, "Localization/Strings.resx");
        string bundlePath = Path.Combine(projectDir, "ResxLocalization.gumpkg");

        CliTestHelper.Run("pack", projectPath, "-o", bundlePath).ExitCode.ShouldBe(0);
        Directory.Delete(Path.Combine(projectDir, "Localization"), recursive: true);
        LocalizationService localization = LoadBundleLocalization(bundlePath, out List<string> warnings);

        warnings.ShouldBeEmpty();
        localization.Languages.ShouldBe(new[] { "Default", "es" });
        localization.CurrentLanguage = 2;
        localization.Translate("T_Hello").ShouldBe("Hola");
    }

    // 3x2 straight RGBA texels: (10,20,30,0) (200,100,50,1) (255,100,3,127) / (255,255,255,128) (255,200,1,254) (9,8,7,255).
    private const string AlphaRampPngBase64 =
        "iVBORw0KGgoAAAANSUhEUgAAAAMAAAACCAYAAACddGYaAAAAI0lEQVR4nGPgEpFjOJFixPg/hbme4f///w3/TzD+4+Rg/w8AeQgK2zFeG9AAAAAASUVORK5CYII=";

    [Fact]
    public void Pack_stores_png_as_raw_straight_pixels_with_edge_bleed_baked()
    {
        string projectPath = CreateProjectWithSpriteAndFont("RawPng");
        string outputPath = Path.Combine(Path.GetDirectoryName(projectPath)!, "out.gumpkg");

        CliTestHelper result = CliTestHelper.Run("pack", projectPath, "-o", outputPath);

        result.ExitCode.ShouldBe(0, result.StandardError);
        byte[] entry = ReadBundleEntries(outputPath)["Textures/bg.png"];
        GumRawTexture.IsRawTexture(entry).ShouldBeTrue();
        GumRawTextureHeader header = GumRawTexture.ReadHeader(entry);
        header.Width.ShouldBe(3);
        header.Height.ShouldBe(2);
        header.PixelFormat.ShouldBe(GumRawTexturePixelFormat.Rgba8);
        header.IsPremultiplied.ShouldBeFalse();
        // The transparent texel takes the average of its three visible neighbors; the rest stay straight.
        entry.AsSpan(GumRawTexture.HeaderLength).ToArray().ShouldBe(new byte[]
        {
            236, 185, 102, 0,  200, 100, 50, 1,  255, 100, 3, 127,
            255, 255, 255, 128,  255, 200, 1, 254,  9, 8, 7, 255,
        });
    }

    [Fact]
    public void Pack_with_premultiplied_alpha_stores_png_as_raw_premultiplied_pixels()
    {
        string projectPath = CreateProjectWithSpriteAndFont("RawPngPremultiplied");
        string outputPath = Path.Combine(Path.GetDirectoryName(projectPath)!, "out.gumpkg");

        CliTestHelper result = CliTestHelper.Run("pack", projectPath, "-o", outputPath, "--premultiplied-alpha");

        result.ExitCode.ShouldBe(0, result.StandardError);
        byte[] entry = ReadBundleEntries(outputPath)["Textures/bg.png"];
        GumRawTextureHeader header = GumRawTexture.ReadHeader(entry);
        header.Width.ShouldBe(3);
        header.Height.ShouldBe(2);
        header.IsPremultiplied.ShouldBeTrue();
        // Each color channel is multiplied by alpha (rounded to nearest); the transparent texel is all zero.
        entry.AsSpan(GumRawTexture.HeaderLength).ToArray().ShouldBe(new byte[]
        {
            0, 0, 0, 0,  1, 0, 0, 1,  127, 50, 1, 127,
            128, 128, 128, 128,  254, 199, 1, 254,  9, 8, 7, 255,
        });
    }

    [Fact]
    public void Pack_stores_jpeg_bytes_unchanged()
    {
        string projectPath = CreateCleanProject("Jpeg");
        string projectDir = Path.GetDirectoryName(projectPath)!;
        WriteSpriteHolderComponent(projectDir, sourceFileRelative: "Textures/photo.jpg");
        Directory.CreateDirectory(Path.Combine(projectDir, "Textures"));
        byte[] jpeg = { 0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 0xFF, 0xD9 };
        File.WriteAllBytes(Path.Combine(projectDir, "Textures", "photo.jpg"), jpeg);
        AppendComponentReference(projectPath, "SpriteHolder");
        string outputPath = Path.Combine(projectDir, "out.gumpkg");

        CliTestHelper result = CliTestHelper.Run("pack", projectPath, "-o", outputPath);

        result.ExitCode.ShouldBe(0, result.StandardError);
        ReadBundleEntries(outputPath)["Textures/photo.jpg"].ShouldBe(jpeg);
    }

    [Fact]
    public void Pack_exits_1_and_names_the_file_when_a_png_cannot_be_decoded()
    {
        string projectPath = CreateCleanProject("BadPng");
        string projectDir = Path.GetDirectoryName(projectPath)!;
        WriteSpriteHolderComponent(projectDir, sourceFileRelative: "Textures/bad.png");
        Directory.CreateDirectory(Path.Combine(projectDir, "Textures"));
        File.WriteAllBytes(Path.Combine(projectDir, "Textures", "bad.png"), new byte[] { 0x89, 0x50, 0x4E, 0x47 });
        AppendComponentReference(projectPath, "SpriteHolder");
        string outputPath = Path.Combine(projectDir, "out.gumpkg");

        CliTestHelper result = CliTestHelper.Run("pack", projectPath, "-o", outputPath);

        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("Textures/bad.png");
        File.Exists(outputPath).ShouldBeFalse();
    }

    [Fact]
    public void Pack_with_shake_bundles_only_reachable_elements_and_records_the_trimmed_ones()
    {
        string projectPath = CreateShakeProject("Shake");
        string projectDir = Path.GetDirectoryName(projectPath)!;
        string rootsPath = Path.Combine(projectDir, "roots.txt");
        File.WriteAllText(rootsPath, "# created from code\nFromRootsFile\n");
        string bundlePath = Path.Combine(projectDir, "Shake.gumpkg");

        CliTestHelper result = CliTestHelper.Run("pack", projectPath, "-o", bundlePath,
            "--shake", "--roots", rootsPath, "--keep", "FromKeep");

        result.ExitCode.ShouldBe(0, result.StandardError);
        result.StandardOutput.ShouldContain("Kept 4 of 5 Screens and Components; trimmed 1: SpriteHolder");
        Dictionary<string, byte[]> entries = ReadBundleEntries(bundlePath);
        entries.Keys.ShouldContain("Screens/Game.gusx");
        entries.Keys.ShouldContain("Components/Kept.gucx");
        entries.Keys.ShouldContain("Components/FromRootsFile.gucx");
        entries.Keys.ShouldContain("Components/FromKeep.gucx");
        entries.Keys.ShouldNotContain("Components/SpriteHolder.gucx");
        entries.Keys.ShouldNotContain("Textures/bg.png");
        ProjectResolution resolution = GumBundleLoader.Resolve(bundlePath);
        GumProjectSave? loaded = GumProjectSave.Load(resolution.ResolvedGumxPath, out GumLoadResult loadResult);
        loadResult.ErrorMessage.ShouldBeNullOrEmpty();
        loaded!.TrimmedElements.ShouldBe(new[] { "SpriteHolder" });
        loaded.Components.Select(component => component.Name)
            .ShouldBe(new[] { "FromKeep", "FromRootsFile", "Kept" }, ignoreOrder: true);
    }

    [Fact]
    public void Pack_with_shake_keeps_the_roots_recorded_in_a_game_assembly()
    {
        // This test assembly carries [assembly: GumElementRoot("FromAssembly")] (TestAssemblyInitialize.cs),
        // the attribute the Gum.Analyzers generator writes into a game assembly.
        string projectPath = CreateShakeProject("ShakeAssembly", "FromAssembly");
        string bundlePath = Path.Combine(Path.GetDirectoryName(projectPath)!, "out.gumpkg");

        CliTestHelper result = CliTestHelper.Run("pack", projectPath, "-o", bundlePath,
            "--shake", "--keep", "FromKeep,FromRootsFile", "--roots-assembly", typeof(PackCommandTests).Assembly.Location);

        result.ExitCode.ShouldBe(0, result.StandardError);
        Dictionary<string, byte[]> entries = ReadBundleEntries(bundlePath);
        entries.Keys.ShouldContain("Components/FromAssembly.gucx");
        entries.Keys.ShouldNotContain("Components/SpriteHolder.gucx");
    }

    [Fact]
    public void Pack_reads_GumElementRoot_attributes_from_a_compiled_assembly_and_ignores_lookalikes()
    {
        string projectPath = CreateShakeProject("ShakeCompiled", "CompiledRoot", "Decoy");
        string projectDir = Path.GetDirectoryName(projectPath)!;
        const string source = """
            [assembly: Gum.DataTypes.GumElementRoot("CompiledRoot")]
            [assembly: Other.GumElementRoot("Decoy")]
            [assembly: System.Reflection.AssemblyDescription("Decoy")]
            namespace Other
            {
                [System.AttributeUsage(System.AttributeTargets.Assembly)]
                public sealed class GumElementRootAttribute : System.Attribute { public GumElementRootAttribute(string name) { } }
            }
            """;
        string assemblyPath = Path.Combine(projectDir, "Game.dll");
        using FileStream assemblyStream = File.Create(assemblyPath);
        Microsoft.CodeAnalysis.Emit.EmitResult emit = Microsoft.CodeAnalysis.CSharp.CSharpCompilation.Create(
                "Game",
                new[] { Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(source) },
                new[]
                {
                    Microsoft.CodeAnalysis.MetadataReference.CreateFromFile(typeof(object).Assembly.Location),
                    Microsoft.CodeAnalysis.MetadataReference.CreateFromFile(Path.Combine(Path.GetDirectoryName(typeof(object).Assembly.Location)!, "System.Runtime.dll")),
                    Microsoft.CodeAnalysis.MetadataReference.CreateFromFile(typeof(GumElementRootAttribute).Assembly.Location),
                },
                new Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions(Microsoft.CodeAnalysis.OutputKind.DynamicallyLinkedLibrary))
            .Emit(assemblyStream);
        emit.Success.ShouldBeTrue(string.Join(Environment.NewLine, emit.Diagnostics));
        assemblyStream.Dispose();
        string bundlePath = Path.Combine(projectDir, "out.gumpkg");

        CliTestHelper result = CliTestHelper.Run("pack", projectPath, "-o", bundlePath,
            "--shake", "--keep", "FromKeep,FromRootsFile", "--roots-assembly", assemblyPath);

        result.ExitCode.ShouldBe(0, result.StandardError);
        Dictionary<string, byte[]> entries = ReadBundleEntries(bundlePath);
        entries.Keys.ShouldContain("Components/CompiledRoot.gucx");
        entries.Keys.ShouldNotContain("Components/Decoy.gucx");
    }

    [Theory]
    [InlineData("--keep", "Kept")]
    [InlineData("--roots", "roots.txt")]
    [InlineData("--roots-assembly", "Game.dll")]
    public void Pack_without_shake_exits_with_2_when_a_root_option_is_given(string option, string value)
    {
        string projectPath = CreateShakeProject("RootsWithoutShake" + option.Replace("-", ""));
        string outputPath = Path.Combine(Path.GetDirectoryName(projectPath)!, "out.gumpkg");

        CliTestHelper result = CliTestHelper.Run("pack", projectPath, "-o", outputPath, option, value);

        result.ExitCode.ShouldBe(2);
        result.StandardError.ShouldContain("only apply with --shake");
        File.Exists(outputPath).ShouldBeFalse();
    }

    [Fact]
    public void Pack_with_shake_exits_with_2_when_a_root_names_no_element()
    {
        string projectPath = CreateShakeProject("ShakeMisspelled");
        string outputPath = Path.Combine(Path.GetDirectoryName(projectPath)!, "out.gumpkg");

        CliTestHelper result = CliTestHelper.Run("pack", projectPath, "-o", outputPath, "--shake", "--keep", "Kep");

        result.ExitCode.ShouldBe(2);
        result.StandardError.ShouldContain("\"Kep\"");
        File.Exists(outputPath).ShouldBeFalse();
    }

    [Fact]
    public void Pack_without_shake_keeps_every_element()
    {
        string projectPath = CreateShakeProject("NoShake");
        string outputPath = Path.Combine(Path.GetDirectoryName(projectPath)!, "out.gumpkg");

        CliTestHelper result = CliTestHelper.Run("pack", projectPath, "-o", outputPath);

        result.ExitCode.ShouldBe(0, result.StandardError);
        Dictionary<string, byte[]> entries = ReadBundleEntries(outputPath);
        entries.Keys.ShouldContain("Components/SpriteHolder.gucx");
        entries.Keys.ShouldContain("Textures/bg.png");
        entries["NoShake.gumx"].ShouldBe(File.ReadAllBytes(projectPath));
    }

    [Fact]
    public void Pack_with_skip_debug_only_leaves_out_debug_elements_and_the_files_only_they_use()
    {
        string projectPath = CreateDebugOnlyProject("DebugSkip");
        string bundlePath = Path.Combine(Path.GetDirectoryName(projectPath)!, "out.gumpkg");

        CliTestHelper result = CliTestHelper.Run("pack", projectPath, "-o", bundlePath, "--skip-debug-only");

        result.ExitCode.ShouldBe(0, result.StandardError);
        result.StandardOutput.ShouldContain("trimmed 3: DebugChild, DebugComp, DebugScreen");
        Dictionary<string, byte[]> entries = ReadBundleEntries(bundlePath);
        entries.Keys.ShouldContain("Screens/Game.gusx");
        entries.Keys.ShouldContain("Components/Kept.gucx");
        entries.Keys.ShouldContain("Textures/shared.png");
        entries.Keys.ShouldNotContain("Screens/DebugScreen.gusx");
        entries.Keys.ShouldNotContain("Components/DebugComp.gucx");
        entries.Keys.ShouldNotContain("Components/DebugChild.gucx");
        entries.Keys.ShouldNotContain("Textures/only.png");
    }

    [Fact]
    public void Pack_with_skip_debug_only_and_unreadable_code_settings_names_the_file_and_writes_no_bundle()
    {
        string projectPath = CreateDebugOnlyProject("DebugUnreadable");
        string projectDirectory = Path.GetDirectoryName(projectPath)!;
        File.WriteAllText(Path.Combine(projectDirectory, "Components", "DebugComp.codsj"), "");
        string bundlePath = Path.Combine(projectDirectory, "out.gumpkg");

        CliTestHelper result = CliTestHelper.Run("pack", projectPath, "-o", bundlePath, "--skip-debug-only");

        result.ExitCode.ShouldBe(2);
        result.StandardError.ShouldContain("error: The code settings file");
        result.StandardError.ShouldContain("DebugComp.codsj");
        File.Exists(bundlePath).ShouldBeFalse();
    }

    [Fact]
    public void Pack_without_skip_debug_only_keeps_debug_elements()
    {
        string projectPath = CreateDebugOnlyProject("DebugKept");
        string bundlePath = Path.Combine(Path.GetDirectoryName(projectPath)!, "out.gumpkg");

        CliTestHelper result = CliTestHelper.Run("pack", projectPath, "-o", bundlePath);

        result.ExitCode.ShouldBe(0, result.StandardError);
        Dictionary<string, byte[]> entries = ReadBundleEntries(bundlePath);
        entries.Keys.ShouldContain("Screens/DebugScreen.gusx");
        entries.Keys.ShouldContain("Components/DebugComp.gucx");
        entries.Keys.ShouldContain("Textures/only.png");
    }

    [Fact]
    public void Pack_with_skip_debug_only_exits_with_2_when_a_kept_element_uses_a_debug_element()
    {
        string projectPath = CreateDebugOnlyProject("DebugReferenced");
        string projectDir = Path.GetDirectoryName(projectPath)!;
        WriteElementXml(projectDir, "Screens/Game.gusx", "ScreenSave", "Game", baseType: null,
            instances: new[] { ("KeptInstance", "Kept"), ("DebugInstance", "DebugComp") });
        string bundlePath = Path.Combine(projectDir, "out.gumpkg");

        CliTestHelper result = CliTestHelper.Run("pack", projectPath, "-o", bundlePath, "--skip-debug-only");

        result.ExitCode.ShouldBe(2);
        result.StandardError.ShouldContain("Game");
        result.StandardError.ShouldContain("DebugComp");
        File.Exists(bundlePath).ShouldBeFalse();
    }

    [Fact]
    public void Pack_with_skip_debug_only_and_shake_leaves_out_debug_elements_and_unreached_ones()
    {
        string projectPath = CreateDebugOnlyProject("DebugShake");
        string projectDir = Path.GetDirectoryName(projectPath)!;
        WriteElementXml(projectDir, "Components/Unused.gucx", "ComponentSave", "Unused", "Container");
        AppendComponentReference(projectPath, "Unused");
        string bundlePath = Path.Combine(projectDir, "out.gumpkg");

        CliTestHelper result = CliTestHelper.Run("pack", projectPath, "-o", bundlePath, "--skip-debug-only", "--shake");

        result.ExitCode.ShouldBe(0, result.StandardError);
        Dictionary<string, byte[]> entries = ReadBundleEntries(bundlePath);
        entries.Keys.ShouldContain("Components/Kept.gucx");
        entries.Keys.ShouldNotContain("Components/Unused.gucx");
        entries.Keys.ShouldNotContain("Components/DebugComp.gucx");
    }

    // #8869: sizes no element uses (font oversampling) are named with --font/--size, as in gumcli fonts.
    [Fact]
    public void Pack_with_font_and_size_bundles_font_cache_files_no_element_uses()
    {
        string projectPath = CreateCleanProject("ExtraFontSizes");
        string projectDir = Path.GetDirectoryName(projectPath)!;
        string[] fntBases = new[] { 36, 48 }
            .Select(size => Path.GetFileNameWithoutExtension(BmfcSave.GetFontCacheFileNameFor(
                size, "Arial", outline: 0, useFontSmoothing: true, isBold: true)))
            .ToArray();
        foreach (string fntBase in fntBases)
        {
            WriteLooseFile(projectDir, $"FontCache/{fntBase}.fnt",
                $"info face=\"Arial\" size=36\ncommon lineHeight=36 base=28 pages=1\npage id=0 file=\"{fntBase}_0.png\"\n");
            File.WriteAllBytes(Path.Combine(projectDir, "FontCache", fntBase + "_0.png"), Convert.FromBase64String(AlphaRampPngBase64));
        }
        string outputPath = Path.Combine(projectDir, "out.gumpkg");

        CliTestHelper result = CliTestHelper.Run("pack", projectPath, "-o", outputPath,
            "--font", "Arial", "--size", "36", "48", "--bold");

        result.ExitCode.ShouldBe(0, result.StandardError);
        Dictionary<string, byte[]> entries = ReadBundleEntries(outputPath);
        foreach (string fntBase in fntBases)
        {
            entries.Keys.ShouldContain($"FontCache/{fntBase}.fnt");
            entries.Keys.ShouldContain($"FontCache/{fntBase}_0.png");
        }
    }

    [Fact]
    public void Pack_with_font_exits_1_naming_the_unbuilt_file_and_the_fonts_command()
    {
        string projectPath = CreateCleanProject("ExtraFontMissing");
        string outputPath = Path.Combine(Path.GetDirectoryName(projectPath)!, "out.gumpkg");
        string fntFile = Path.GetFileName(BmfcSave.GetFontCacheFileNameFor(72, "Arial", outline: 0, useFontSmoothing: true));

        CliTestHelper result = CliTestHelper.Run("pack", projectPath, "-o", outputPath, "--font", "Arial", "--size", "72");

        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("FontCache/" + fntFile);
        result.StandardError.ShouldContain("gumcli fonts");
        result.StandardError.ShouldContain("--font Arial --size 72");
        File.Exists(outputPath).ShouldBeFalse();
    }

    [Theory]
    [InlineData("--size", "48")]
    [InlineData("--font", "Arial")]
    [InlineData("--font", "Arial", "--size", "big")]
    [InlineData("--font", "Arial", "--size", "48", "--include", "core")]
    public void Pack_with_invalid_font_options_exits_with_2(params string[] fontArguments)
    {
        string projectPath = CreateCleanProject("ExtraFontInvalid");
        string outputPath = Path.Combine(Path.GetDirectoryName(projectPath)!, "out.gumpkg");

        CliTestHelper result = CliTestHelper.Run(new[] { "pack", projectPath, "-o", outputPath }.Concat(fontArguments).ToArray());

        result.ExitCode.ShouldBe(2, result.StandardError);
        File.Exists(outputPath).ShouldBeFalse();
    }

    // Game (a Kept instance) and Kept use Textures/shared.png. DebugScreen is flagged Debug Only and also
    // uses shared.png, DebugComp is flagged and uses Textures/only.png, DebugChild derives from DebugComp
    // and is not flagged itself.
    private string CreateDebugOnlyProject(string name)
    {
        string projectPath = CreateCleanProject(name);
        string projectDir = Path.GetDirectoryName(projectPath)!;
        Directory.CreateDirectory(Path.Combine(projectDir, "Textures"));
        foreach (string texture in new[] { "shared.png", "only.png" })
        {
            File.WriteAllBytes(Path.Combine(projectDir, "Textures", texture), Convert.FromBase64String(AlphaRampPngBase64));
        }

        WriteElementXml(projectDir, "Components/Kept.gucx", "ComponentSave", "Kept", "Container", "Textures/shared.png");
        WriteElementXml(projectDir, "Components/DebugComp.gucx", "ComponentSave", "DebugComp", "Container", "Textures/only.png");
        WriteElementXml(projectDir, "Components/DebugChild.gucx", "ComponentSave", "DebugChild", "DebugComp");
        WriteElementXml(projectDir, "Screens/Game.gusx", "ScreenSave", "Game", baseType: null,
            instances: new[] { ("KeptInstance", "Kept") });
        WriteElementXml(projectDir, "Screens/DebugScreen.gusx", "ScreenSave", "DebugScreen", baseType: null,
            sourceFile: "Textures/shared.png", instances: new[] { ("DebugInstance", "DebugComp") });
        File.WriteAllText(Path.Combine(projectDir, "Components", "DebugComp.codsj"), "{\"DebugOnly\":true}");
        File.WriteAllText(Path.Combine(projectDir, "Screens", "DebugScreen.codsj"), "{\"DebugOnly\":true}");

        foreach (string component in new[] { "Kept", "DebugComp", "DebugChild" })
        {
            AppendComponentReference(projectPath, component);
        }
        File.WriteAllText(projectPath, File.ReadAllText(projectPath).Replace("</GumProjectSave>",
            "  <ScreenReference Name=\"Game\" />\n  <ScreenReference Name=\"DebugScreen\" />\n</GumProjectSave>"));
        return projectPath;
    }

    private static void WriteElementXml(string projectDir, string relativePath, string rootElement, string name,
        string? baseType, string? sourceFile = null, (string Name, string BaseType)[]? instances = null)
    {
        string baseTypeXml = baseType == null ? "" : $"  <BaseType>{baseType}</BaseType>\n";
        string variableXml = sourceFile == null ? "" :
            $"""
                <Variable IsFile="true" Type="string" Name="Sprite.SourceFile" SetsValue="true">
                  <Value xsi:type="xsd:string">{sourceFile}</Value>
                </Variable>
            """;
        string instanceXml = string.Concat((instances ?? Array.Empty<(string, string)>())
            .Select(instance => $"  <Instance Name=\"{instance.Name}\" BaseType=\"{instance.BaseType}\" />\n"));
        string spriteInstance = sourceFile == null ? "" : "  <Instance Name=\"Sprite\" BaseType=\"Sprite\" />\n";
        string xml =
            "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" +
            $"<{rootElement} xmlns:xsd=\"http://www.w3.org/2001/XMLSchema\" xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\">\n" +
            $"  <Name>{name}</Name>\n" + baseTypeXml +
            "  <State>\n    <Name>Default</Name>\n" + variableXml + "\n  </State>\n" +
            spriteInstance + instanceXml +
            $"</{rootElement}>\n";
        string fullPath = Path.Combine(projectDir, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        File.WriteAllText(fullPath, xml);
    }

    // A Game screen holding a Kept instance, two components reachable only as roots (FromRootsFile,
    // FromKeep), and SpriteHolder, which nothing reaches and which references Textures/bg.png.
    private string CreateShakeProject(string name, params string[] extraComponents)
    {
        string projectPath = CreateProjectWithSpriteAndFont(name);
        string projectDir = Path.GetDirectoryName(projectPath)!;
        Directory.CreateDirectory(Path.Combine(projectDir, "Screens"));
        File.WriteAllText(Path.Combine(projectDir, "Screens", "Game.gusx"),
            """
            <?xml version="1.0" encoding="utf-8"?>
            <ScreenSave xmlns:xsd="http://www.w3.org/2001/XMLSchema" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
              <Name>Game</Name>
              <State><Name>Default</Name></State>
              <Instance Name="KeptInstance" BaseType="Kept" />
            </ScreenSave>
            """);
        foreach (string component in new[] { "Kept", "FromRootsFile", "FromKeep" }.Concat(extraComponents))
        {
            File.WriteAllText(Path.Combine(projectDir, "Components", component + ".gucx"),
                $$"""
                <?xml version="1.0" encoding="utf-8"?>
                <ComponentSave xmlns:xsd="http://www.w3.org/2001/XMLSchema" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
                  <Name>{{component}}</Name>
                  <BaseType>Container</BaseType>
                  <State><Name>Default</Name></State>
                </ComponentSave>
                """);
            AppendComponentReference(projectPath, component);
        }
        string gumxContent = File.ReadAllText(projectPath);
        File.WriteAllText(projectPath, gumxContent.Replace("</GumProjectSave>",
            "  <ScreenReference Name=\"Game\" />\n</GumProjectSave>"));
        return projectPath;
    }

    [Fact]
    public void Pack_writes_output_to_default_path_when_no_dash_o()
    {
        string projectPath = CreateCleanProject("DefaultOut");

        CliTestHelper result = CliTestHelper.Run("pack", projectPath);

        result.ExitCode.ShouldBe(0);
        string expectedPath = Path.Combine(
            Path.GetDirectoryName(projectPath)!,
            Path.GetFileNameWithoutExtension(projectPath) + ".gumpkg");
        File.Exists(expectedPath).ShouldBeTrue();
    }

    [Fact]
    public void Pack_writes_output_to_specified_path_when_dash_o()
    {
        string projectPath = CreateCleanProject("SpecifiedOut");
        string outputPath = Path.Combine(TempDirectory, "custom-name.gumpkg");

        CliTestHelper result = CliTestHelper.Run("pack", projectPath, "-o", outputPath);

        result.ExitCode.ShouldBe(0);
        File.Exists(outputPath).ShouldBeTrue();
    }

    [Fact]
    public void Pack_creates_missing_output_folders_for_dash_o()
    {
        string projectPath = CreateCleanProject("MissingOutFolder");
        string outputPath = Path.Combine(TempDirectory, "wwwroot", "Content", "out.gumpkg");

        CliTestHelper result = CliTestHelper.Run("pack", projectPath, "-o", outputPath);

        result.ExitCode.ShouldBe(0, result.StandardError);
        File.Exists(outputPath).ShouldBeTrue();
    }

    /// <summary>
    /// Creates a minimal project on disk (just the .gumx file with no element references)
    /// and returns the .gumx path. Avoids the gumcli "new" template so tests that do not need
    /// standard elements remain focused on their own dependencies.
    /// </summary>
    private string CreateCleanProject(string name)
    {
        string projectDir = Path.Combine(TempDirectory, name);
        Directory.CreateDirectory(projectDir);
        string filePath = Path.Combine(projectDir, name + ".gumx");

        const string gumxContent =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <GumProjectSave xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" xmlns:xsd="http://www.w3.org/2001/XMLSchema">
            </GumProjectSave>
            """;
        File.WriteAllText(filePath, gumxContent);
        return filePath;
    }

    /// <summary>
    /// Creates a project containing a component with a sprite instance pointing at an existing texture file.
    /// </summary>
    private string CreateProjectWithSpriteAndFont(string name)
    {
        string filePath = CreateCleanProject(name);
        string projectDir = Path.GetDirectoryName(filePath)!;

        WriteSpriteHolderComponent(projectDir, sourceFileRelative: "Textures/bg.png");

        string textureDir = Path.Combine(projectDir, "Textures");
        Directory.CreateDirectory(textureDir);
        File.WriteAllBytes(Path.Combine(textureDir, "bg.png"), Convert.FromBase64String(AlphaRampPngBase64));

        AppendComponentReference(filePath, "SpriteHolder");
        return filePath;
    }

    /// <summary>
    /// Creates a project that references a texture file that does not exist on disk.
    /// </summary>
    private string CreateProjectWithMissingTexture(string name)
    {
        string filePath = CreateCleanProject(name);
        string projectDir = Path.GetDirectoryName(filePath)!;

        WriteSpriteHolderComponent(projectDir, sourceFileRelative: "Textures/missing.png");

        AppendComponentReference(filePath, "SpriteHolder");
        return filePath;
    }

    private string CreateProjectWithTextFontFile(string name)
    {
        string projectDir = Path.Combine(TempDirectory, name);
        Directory.CreateDirectory(projectDir);
        string projectPath = Path.Combine(projectDir, name + ".gumx");
        new ProjectCreator().Create(projectPath);

        string screenXml =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <ScreenSave xmlns:xsd="http://www.w3.org/2001/XMLSchema" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
              <Name>TextScreen</Name>
              <State>
                <Name>Default</Name>
                <Variable Type="bool" Name="Label.UseCustomFont" SetsValue="true"><Value xsi:type="xsd:boolean">false</Value></Variable>
                <Variable Type="string" Name="Label.Font" IsFont="true" SetsValue="true"><Value xsi:type="xsd:string">Fonts/LiberationSans.ttf</Value></Variable>
                <Variable Type="int" Name="Label.FontSize" SetsValue="true"><Value xsi:type="xsd:int">18</Value></Variable>
                <Variable Type="int" Name="Label.OutlineThickness" SetsValue="true"><Value xsi:type="xsd:int">0</Value></Variable>
                <Variable Type="bool" Name="Label.UseFontSmoothing" SetsValue="true"><Value xsi:type="xsd:boolean">true</Value></Variable>
                <Variable Type="bool" Name="Label.IsItalic" SetsValue="true"><Value xsi:type="xsd:boolean">false</Value></Variable>
                <Variable Type="bool" Name="Label.IsBold" SetsValue="true"><Value xsi:type="xsd:boolean">false</Value></Variable>
              </State>
              <Instance><Name>Label</Name><BaseType>Text</BaseType><DefinedByBase>false</DefinedByBase></Instance>
            </ScreenSave>
            """;
        File.WriteAllText(Path.Combine(projectDir, "Screens", "TextScreen.gusx"), screenXml);

        string projectXml = File.ReadAllText(projectPath);
        File.WriteAllText(projectPath, projectXml.Replace("</GumProjectSave>",
            "  <ScreenReference Name=\"TextScreen\" />\n</GumProjectSave>"));

        string fontsDirectory = Path.Combine(projectDir, "Fonts");
        Directory.CreateDirectory(fontsDirectory);
        File.WriteAllBytes(Path.Combine(fontsDirectory, "LiberationSans.ttf"), new byte[] { 0x00 });
        return projectPath;
    }

    private string CreateProjectWithDropshadowText(string name)
    {
        string projectDir = Path.Combine(TempDirectory, name);
        Directory.CreateDirectory(projectDir);
        string projectPath = Path.Combine(projectDir, name + ".gumx");
        new ProjectCreator().Create(projectPath);

        string screenXml =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <ScreenSave xmlns:xsd="http://www.w3.org/2001/XMLSchema" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
              <Name>TextScreen</Name>
              <State>
                <Name>Default</Name>
                <Variable Type="bool" Name="Label.UseCustomFont" SetsValue="true"><Value xsi:type="xsd:boolean">false</Value></Variable>
                <Variable Type="string" Name="Label.Font" IsFont="true" SetsValue="true"><Value xsi:type="xsd:string">Arial</Value></Variable>
                <Variable Type="int" Name="Label.FontSize" SetsValue="true"><Value xsi:type="xsd:int">18</Value></Variable>
                <Variable Type="int" Name="Label.OutlineThickness" SetsValue="true"><Value xsi:type="xsd:int">0</Value></Variable>
                <Variable Type="bool" Name="Label.UseFontSmoothing" SetsValue="true"><Value xsi:type="xsd:boolean">true</Value></Variable>
                <Variable Type="bool" Name="Label.IsItalic" SetsValue="true"><Value xsi:type="xsd:boolean">false</Value></Variable>
                <Variable Type="bool" Name="Label.IsBold" SetsValue="true"><Value xsi:type="xsd:boolean">false</Value></Variable>
                <Variable Type="bool" Name="Label.HasDropshadow" SetsValue="true"><Value xsi:type="xsd:boolean">true</Value></Variable>
                <Variable Type="float" Name="Label.DropshadowBlur" SetsValue="true"><Value xsi:type="xsd:float">0</Value></Variable>
              </State>
              <Instance><Name>Label</Name><BaseType>Text</BaseType><DefinedByBase>false</DefinedByBase></Instance>
            </ScreenSave>
            """;
        File.WriteAllText(Path.Combine(projectDir, "Screens", "TextScreen.gusx"), screenXml);

        string projectXml = File.ReadAllText(projectPath);
        File.WriteAllText(projectPath, projectXml.Replace("</GumProjectSave>",
            "  <ScreenReference Name=\"TextScreen\" />\n</GumProjectSave>"));
        return projectPath;
    }

    private static void WriteSpriteHolderComponent(string projectDir, string sourceFileRelative)
    {
        string componentDir = Path.Combine(projectDir, "Components");
        Directory.CreateDirectory(componentDir);

        string componentXml = $$"""
            <?xml version="1.0" encoding="utf-8"?>
            <ComponentSave xmlns:xsd="http://www.w3.org/2001/XMLSchema" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
              <Name>SpriteHolder</Name>
              <BaseType>Container</BaseType>
              <State>
                <Name>Default</Name>
                <Variable IsFile="true" Type="string" Name="Sprite.SourceFile" SetsValue="true">
                  <Value xsi:type="xsd:string">{{sourceFileRelative}}</Value>
                </Variable>
              </State>
              <Instance Name="Sprite" BaseType="Sprite" />
            </ComponentSave>
            """;
        File.WriteAllText(Path.Combine(componentDir, "SpriteHolder.gucx"), componentXml);
    }

    private static void AppendComponentReference(string gumxPath, string componentName)
    {
        string gumxContent = File.ReadAllText(gumxPath);
        string componentRef = $"  <ComponentReference Name=\"{componentName}\" />";
        gumxContent = gumxContent.Replace("</GumProjectSave>", componentRef + "\n</GumProjectSave>");
        File.WriteAllText(gumxPath, gumxContent);
    }

    private static void WriteLooseFile(string projectDir, string relativePath, string content)
    {
        string fullPath = Path.Combine(projectDir, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        File.WriteAllText(fullPath, content);
    }

    private static void SetLocalizationFiles(string gumxPath, string relativePath)
    {
        string gumxContent = File.ReadAllText(gumxPath);
        gumxContent = gumxContent.Replace("</GumProjectSave>",
            $"  <LocalizationFiles><string>{relativePath}</string></LocalizationFiles>\n</GumProjectSave>");
        File.WriteAllText(gumxPath, gumxContent);
    }

    private static string ResxWith(string name, string value) =>
        $"<?xml version=\"1.0\" encoding=\"utf-8\"?><root><data name=\"{name}\"><value>{value}</value></data></root>";

    // Loads the bundle the way GumService does at runtime: resolve the .gumpkg, load the project
    // through the installed bundle hook, then auto-load the project's localization files.
    private static LocalizationService LoadBundleLocalization(string bundlePath, out List<string> warnings)
    {
        ProjectResolution resolution = GumBundleLoader.Resolve(bundlePath);
        GumProjectSave? project = GumProjectSave.Load(resolution.ResolvedGumxPath, out GumLoadResult loadResult);
        loadResult.ErrorMessage.ShouldBeNullOrEmpty();
        project.ShouldNotBeNull();

        LocalizationService localization = new LocalizationService();
        warnings = new List<string>();
        ProjectLocalizationLoader.Load(project!, localization, resolution.FileProvider, warnings);
        return localization;
    }

    private static Dictionary<string, byte[]> ReadBundleEntries(string bundlePath)
    {
        using FileStream stream = File.OpenRead(bundlePath);
        GumBundle bundle = GumBundleReader.Read(stream);
        return new Dictionary<string, byte[]>(bundle.Entries);
    }
}
